/// HTTP integration tests (Agent Testeur): the real Saturn pipeline hosted in memory
/// with WebApplicationFactory/TestServer, on a throw-away SQLite database.
/// A controllable clock lets the booking time token (>= 3 s) pass without sleeping,
/// and an in-memory e-mail sender records the two e-mails of each request.
module ChoukStudio.Tests.HttpTests

open System
open System.Collections.Generic
open System.IO
open System.Net
open System.Net.Http
open System.Text.RegularExpressions
open System.Threading
open System.Threading.Tasks
open Microsoft.AspNetCore.Mvc.Testing
open Microsoft.AspNetCore.TestHost
open Microsoft.AspNetCore.Hosting
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.DependencyInjection
open Expecto
open ChoukStudio.Domain
open ChoukStudio.Data

type FakeClock() =
    member val Offset = TimeSpan.Zero with get, set
    interface IClock with
        member this.UtcNow = DateTimeOffset.UtcNow + this.Offset

type MemoryMail() =
    member val Sent = List<EmailMessage>()
    interface IEmailSender with
        member this.SendAsync(message, _) =
            lock this.Sent (fun () -> this.Sent.Add message)
            Task.CompletedTask

/// Test-only client IP: the rate limiter partitions by IP, and every request of a
/// TestServer comes from nowhere. Requests carrying X-Test-Client-Ip get that IP (rate-limit
/// tests); the others get a fresh random IP, so the other tests never share a bucket.
type TestClientIpFilter() =
    interface IStartupFilter with
        member _.Configure(next: Action<IApplicationBuilder>) =
            Action<IApplicationBuilder>(fun app ->
                app.Use(fun (ctx: HttpContext) (nxt: RequestDelegate) ->
                    let ip =
                        match ctx.Request.Headers.TryGetValue "X-Test-Client-Ip" with
                        | true, v when IPAddress.TryParse(string v) |> fst -> IPAddress.Parse(string v)
                        | _ -> IPAddress(Guid.NewGuid().ToByteArray()[0..3])
                    ctx.Connection.RemoteIpAddress <- ip
                    nxt.Invoke ctx)
                |> ignore
                next.Invoke app)

/// Marker type from the web assembly (its entry point is used by the factory).
type WebMarker = ChoukStudio.Web.Settings.AppSettings

let adminEmail = "admin@chouk.test"
let adminPassword = "Http-Tests-Password-123"

type TestApp() =
    let work = Path.Combine(Path.GetTempPath(), "chouk-http-" + Guid.NewGuid().ToString "N")
    let dbFile = Path.Combine(work, "app.db")
    let clock = FakeClock()
    let mail = MemoryMail()

    do
        Directory.CreateDirectory work |> ignore
        // Read by the host at build time (Settings.load).
        let set (k: string) (v: string) = Environment.SetEnvironmentVariable(k, v)
        set "ASPNETCORE_ENVIRONMENT" "Development"
        set "ConnectionStrings__Main" (sprintf "Data Source=%s;Foreign Keys=True;Pooling=False" dbFile)
        set "Email__DropFolder" (Path.Combine(work, "mail"))
        set "Storage__OriginalsFolder" (Path.Combine(work, "originals"))
        // Uploaded variants also go to the throw-away folder (they used to land in
        // ChoukStudio.Tests/wwwroot/uploads and stay there after every run).
        set "Storage__UploadsFolder" (Path.Combine(work, "uploads"))
        set "DataProtection__KeysFolder" (Path.Combine(work, "keys"))
        set "Database__Provider" "sqlite"
        set "Database__MigrateOnStartup" "true"
        set "DevAdmin__Email" adminEmail
        set "DevAdmin__Password" adminPassword

    /// The web project folder (wwwroot: CSS, JS, fonts), found from the test binaries, so
    /// static files and their fingerprints are tested for real.
    let webRoot =
        let rec up (dir: DirectoryInfo) =
            if isNull dir then failwith "ChoukStudio.Web folder not found"
            elif Directory.Exists(Path.Combine(dir.FullName, "ChoukStudio.Web", "wwwroot")) then Path.Combine(dir.FullName, "ChoukStudio.Web")
            else up dir.Parent
        up (DirectoryInfo AppContext.BaseDirectory)

    // Saturn's host takes the current directory as content root (like "dotnet run" from
    // ChoukStudio.Web, or WORKDIR /app in the container); UseContentRoot is overridden.
    // Every other path of these tests is absolute, so the test process moves there.
    do Directory.SetCurrentDirectory webRoot

    let factory =
        (new WebApplicationFactory<WebMarker>())
            .WithWebHostBuilder(fun b ->
                b.UseEnvironment("Development") |> ignore
                b.ConfigureTestServices(fun (s: IServiceCollection) ->
                    s.AddSingleton<IClock>(clock) |> ignore
                    s.AddSingleton<IEmailSender>(mail) |> ignore
                    s.AddTransient<IStartupFilter, TestClientIpFilter>() |> ignore)
                |> ignore)

    member _.Factory = factory
    member _.Clock = clock
    member _.Mail = mail
    member _.Db = ConnectionFactory { Provider = Sqlite; ConnectionString = sprintf "Data Source=%s;Foreign Keys=True;Pooling=False" dbFile }

    member _.Client(?cookies: bool) : HttpClient =
        factory.CreateClient(WebApplicationFactoryClientOptions(AllowAutoRedirect = false, HandleCookies = defaultArg cookies true))

    interface IDisposable with
        member _.Dispose() =
            factory.Dispose()
            try Directory.Delete(work, true) with _ -> ()

/// Shared by every HTTP test. Expecto (and the dotnet test adapter) gives no "after all"
/// hook, so the host and its temporary folder are released when the test process exits;
/// before this, each run left a /tmp/chouk-http-* folder behind.
let private app: Lazy<TestApp> =
    lazy
        (let a = new TestApp()
         AppDomain.CurrentDomain.ProcessExit.Add(fun _ -> (a :> IDisposable).Dispose())
         a)

let private hidden (name: string) (html: string) =
    let m = Regex.Match(html, sprintf "name=\"%s\"[^>]*value=\"([^\"]*)\"" (Regex.Escape name))
    if m.Success then WebUtility.HtmlDecode m.Groups[1].Value else failwithf "hidden field %s not found" name

let private getText (c: HttpClient) (url: string) : Task<HttpResponseMessage * string> =
    task {
        let! (r: HttpResponseMessage) = c.GetAsync url
        let! (body: string) = r.Content.ReadAsStringAsync()
        return r, body
    }

let private post (c: HttpClient) (url: string) (fields: (string * string) list) : Task<HttpResponseMessage> =
    c.PostAsync(url, new FormUrlEncodedContent(fields |> List.map KeyValuePair))

let private bookingFields name email message =
    [ "website", ""
      "fullName", name
      "email", email
      "sessionType", "couple"
      "preferredPeriod", "Printemps 2027"
      "preferredMoment", "weekend"
      "message", message
      "consent", "true" ]

/// GET the form, move the clock past the 3 s minimum, POST it.
let private submitBooking (a: TestApp) (c: HttpClient) (path: string) (fields: (string * string) list) =
    task {
        let! (pair: HttpResponseMessage * string) = getText c path
        let _, html = pair
        let csrf = hidden "__csrf" html
        let ts = hidden "ts" html
        a.Clock.Offset <- a.Clock.Offset + TimeSpan.FromSeconds 5.0
        return! post c path ([ "__csrf", csrf; "ts", ts ] @ fields)
    }

let private login (a: TestApp) =
    task {
        let c: HttpClient = a.Client()
        let! (pair: HttpResponseMessage * string) = getText c "/admin/connexion"
        let _, html = pair
        let! (r: HttpResponseMessage) = post c "/admin/connexion" [ "__csrf", hidden "__csrf" html; "email", adminEmail; "password", adminPassword ]
        Expect.equal r.StatusCode HttpStatusCode.SeeOther "login succeeds"
        return c
    }

let private unbrotli (bytes: byte[]) =
    use input = new MemoryStream(bytes)
    use br = new IO.Compression.BrotliStream(input, IO.Compression.CompressionMode.Decompress)
    use reader = new StreamReader(br)
    reader.ReadToEnd()

let private publicPages =
    [ "/"; "/seances"; "/seances/famille"; "/seances/couple"; "/seances/portrait-artistique"; "/experience"; "/tarifs"
      "/a-propos"; "/faq"; "/reserver"; "/reserver/merci"; "/confidentialite"; "/mentions-legales"
      "/en"; "/en/sessions"; "/en/sessions/family"; "/en/sessions/couple"; "/en/sessions/artistic-portrait"; "/en/experience"
      "/en/pricing"; "/en/about"; "/en/faq"; "/en/book"; "/en/privacy"; "/en/legal-notice" ]

[<Tests>]
let tests =
    testSequenced
    <| testList "HTTP (TestServer + SQLite)" [
        testTask "every public page answers 200 with the right lang attribute" {
            let c: HttpClient = app.Force().Client()

            for p in publicPages do
                let! (pair: HttpResponseMessage * string) = getText c p
                let r, body = pair
                Expect.equal r.StatusCode HttpStatusCode.OK p
                let expected = if p.StartsWith "/en" then "lang=\"en-CA\"" else "lang=\"fr-CA\""
                Expect.stringContains body expected (p + " lang")
                Expect.equal (Regex.Matches(body, "<h1[ >]").Count) 1 (p + " single h1")
        }

        testTask "every page carries hreflang alternates and a language switch to the twin page" {
            let c: HttpClient = app.Force().Client()
            let! (pair: HttpResponseMessage * string) = getText c "/tarifs"
            let _, fr = pair
            Expect.stringContains fr "hreflang=\"en-CA\"" "alternate en"
            Expect.stringContains fr "href=\"/en/pricing\"" "switch keeps the page"
            let! (pair: HttpResponseMessage * string) = getText c "/en/pricing"
            let _, en = pair
            Expect.stringContains en "href=\"/tarifs\"" "switch back keeps the page"
        }

        testTask "journal is disabled and unknown URLs get a styled 404 in the right language" {
            let c: HttpClient = app.Force().Client()
            for p, marker in [ "/journal", "fr-CA"; "/en/journal", "en-CA"; "/seances/mariage", "fr-CA"; "/en/nope", "en-CA" ] do
                let! (pair: HttpResponseMessage * string) = getText c p
                let r, body = pair
                Expect.equal r.StatusCode HttpStatusCode.NotFound p
                Expect.stringContains body marker (p + " language")
        }

        testTask "sitemap and robots" {
            let c: HttpClient = app.Force().Client()
            let! (pair: HttpResponseMessage * string) = getText c "/sitemap.xml"
            let r, sm = pair
            Expect.equal r.StatusCode HttpStatusCode.OK "sitemap"
            Expect.stringContains sm "xhtml:link" "alternates"
            let! (pair: HttpResponseMessage * string) = getText c "/robots.txt"
            let _, robots = pair
            Expect.stringContains robots "Disallow: /admin" "admin hidden"
        }

        testTask "security headers (CSP self only, no framing, nosniff)" {
            let c: HttpClient = app.Force().Client()
            let! (r: HttpResponseMessage) = c.GetAsync "/"
            let csp = String.Join(" ", r.Headers.GetValues "Content-Security-Policy")
            Expect.stringContains csp "default-src 'self'" "CSP"
            Expect.stringContains csp "frame-ancestors 'none'" "no framing"
            Expect.equal (Seq.head (r.Headers.GetValues "X-Content-Type-Options")) "nosniff" "nosniff"
        }

        testTask "admin pages require authentication" {
            let c: HttpClient = app.Force().Client()
            for p in [ "/admin"; "/admin/demandes"; "/admin/demandes/1"; "/admin/demandes/export.csv"; "/admin/histoires"; "/admin/histoires/ajouter"
                       "/admin/temoignages"; "/admin/tarifs"; "/admin/images-du-site" ] do
                let! (r: HttpResponseMessage) = c.GetAsync p
                Expect.equal r.StatusCode HttpStatusCode.Redirect p
                Expect.stringContains (string r.Headers.Location) "/admin/connexion" (p + " -> login")
        }

        testTask "anonymous unsafe admin requests are rejected" {
            let c: HttpClient = app.Force().Client()
            for p in [ "/admin/histoires/1/supprimer"; "/admin/demandes/1"; "/admin/tarifs"; "/admin/histoires/1/images" ] do
                let! (r: HttpResponseMessage) = post c p [ "confirm", "yes" ]
                Expect.isFalse r.IsSuccessStatusCode p
                Expect.notEqual r.StatusCode HttpStatusCode.SeeOther (p + " must not be processed")
        }

        testTask "booking POST without antiforgery token is refused (400)" {
            let c: HttpClient = app.Force().Client()
            let! (r: HttpResponseMessage) = post c "/reserver" (bookingFields "Sans Jeton" "x@example.com" "msg")
            Expect.equal r.StatusCode HttpStatusCode.BadRequest "CSRF"
        }

        testTask "valid FR booking: stored with consent proof, PRG 303, two e-mails (FR)" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            let before = a.Mail.Sent.Count
            let! (r: HttpResponseMessage) = submitBooking a c "/reserver" (bookingFields "Maude O'Brien'); DROP TABLE booking_request;--" "maude@example.com" "Bonjour")
            Expect.equal r.StatusCode HttpStatusCode.SeeOther "303"
            Expect.equal (string r.Headers.Location) "/reserver/merci" "thank-you page"
            let! (rows: BookingRequestRow list) = BookingRequests.list a.Db CancellationToken.None None
            let row = rows |> List.find (fun x -> x.Email = "maude@example.com")
            Expect.stringContains row.FullName "DROP TABLE" "SQL payload stored as plain data"
            Expect.equal row.Lang "fr" "language remembered"
            Expect.equal (a.Mail.Sent.Count - before) 2 "notification + acknowledgement"
            let ack = a.Mail.Sent |> Seq.find (fun m -> m.To = [ "maude@example.com" ])
            Expect.stringContains (ack.Subject + ack.TextBody) "demande" "acknowledgement in French"
        }

        testTask "valid EN booking: acknowledgement in English" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            let! (r: HttpResponseMessage) = submitBooking a c "/en/book" (bookingFields "Karim Test" "karim@example.com" "Hello")
            Expect.equal (string r.Headers.Location) "/en/book/thank-you" "EN thank-you"
            let ack = a.Mail.Sent |> Seq.find (fun m -> m.To = [ "karim@example.com" ])
            Expect.stringContains (ack.Subject + ack.TextBody) "request" "acknowledgement in English"
        }

        testTask "invalid booking: 422, errors linked to fields, values kept, nothing stored" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            let! (before: BookingRequestRow list) = BookingRequests.list a.Db CancellationToken.None None
            let fields = bookingFields "" "not-an-email" "" |> List.filter (fun (k, _) -> k <> "consent")
            let! (r: HttpResponseMessage) = submitBooking a c "/reserver" (fields @ [ "locationDetail", "Parc La Fontaine" ])
            let! (body: string) = r.Content.ReadAsStringAsync()
            Expect.equal (int r.StatusCode) 422 "422"
            Expect.stringContains body "aria-invalid=\"true\"" "aria-invalid"
            Expect.stringContains body "Parc La Fontaine" "value kept"
            let! (after: BookingRequestRow list) = BookingRequests.list a.Db CancellationToken.None None
            Expect.equal after.Length before.Length "nothing stored"
        }

        testTask "honeypot and too-fast submissions are silently discarded" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            let! (before: BookingRequestRow list) = BookingRequests.list a.Db CancellationToken.None None
            let! (pair: HttpResponseMessage * string) = getText c "/en/book"
            let _, html = pair
            // Too fast: no clock move.
            let! (r1: HttpResponseMessage) = post c "/en/book" ([ "__csrf", hidden "__csrf" html; "ts", hidden "ts" html ] @ bookingFields "Bot" "bot@example.com" "spam")
            Expect.equal r1.StatusCode HttpStatusCode.SeeOther "silent 303"
            let! (r2: HttpResponseMessage) = submitBooking a c "/en/book" (("website", "http://spam") :: (bookingFields "Bot2" "bot2@example.com" "spam" |> List.tail))
            Expect.equal r2.StatusCode HttpStatusCode.SeeOther "silent 303"
            let! (after: BookingRequestRow list) = BookingRequests.list a.Db CancellationToken.None None
            Expect.equal after.Length before.Length "nothing stored"
        }

        testTask "pre-selected session type from ?type=famille (S2)" {
            let c: HttpClient = app.Force().Client()
            let! (pair: HttpResponseMessage * string) = getText c "/reserver?type=famille"
            let _, html = pair
            Expect.isTrue (Regex.IsMatch(html, "value=\"family\"[^>]*checked|checked[^>]*value=\"family\"")) "family checked"
        }

        testTask "admin: wrong password 401, login, list, status + note, CSV, CSRF enforced" {
            let a = app.Force()
            let c0: HttpClient = a.Client()
            let! (pair: HttpResponseMessage * string) = getText c0 "/admin/connexion"
            let _, html = pair
            let! (bad: HttpResponseMessage) = post c0 "/admin/connexion" [ "__csrf", hidden "__csrf" html; "email", adminEmail; "password", "wrong" ]
            Expect.equal bad.StatusCode HttpStatusCode.Unauthorized "401"
            let! (c: HttpClient) = login a
            let! (pair: HttpResponseMessage * string) = getText c "/admin/demandes"
            let r, list = pair
            Expect.equal r.StatusCode HttpStatusCode.OK "list"
            Expect.stringContains list "Maude" "request listed"
            let! (rows: BookingRequestRow list) = BookingRequests.list a.Db CancellationToken.None None
            let id = (rows |> List.find (fun x -> x.Email = "maude@example.com")).Id
            let! (pair: HttpResponseMessage * string) = getText c (sprintf "/admin/demandes/%d" id)
            let _, detail = pair
            Expect.isFalse (detail.Contains "<script>") "escaped"
            let! (upd: HttpResponseMessage) = post c (sprintf "/admin/demandes/%d" id) [ "__csrf", hidden "__csrf" detail; "status", "confirmed"; "notes", "Appel prévu" ]
            Expect.equal upd.StatusCode HttpStatusCode.SeeOther "update 303"
            let! (row: BookingRequestRow option) = BookingRequests.get a.Db CancellationToken.None id
            Expect.equal (Option.get row).Status "confirmed" "status"
            Expect.equal (Option.get row).InternalNotes "Appel prévu" "notes"
            let! (noCsrf: HttpResponseMessage) = post c (sprintf "/admin/demandes/%d" id) [ "status", "declined" ]
            Expect.equal noCsrf.StatusCode HttpStatusCode.BadRequest "CSRF on admin POST"
            let! (pair: HttpResponseMessage * string) = getText c "/admin/demandes/export.csv"
            let csv, csvBody = pair
            Expect.equal csv.StatusCode HttpStatusCode.OK "csv"
            Expect.stringContains csvBody "maude@example.com" "csv content"
        }

        testTask "admin: status filter with SQL payload is harmless" {
            let! (c: HttpClient) = login (app.Force())
            let! (r: HttpResponseMessage) = c.GetAsync "/admin/demandes?statut=new'%20OR%20'1'='1"
            Expect.equal r.StatusCode HttpStatusCode.OK "200"
        }

        testTask "admin: create story, upload image, publication blocked then allowed, visible in both languages" {
            let a = app.Force()
            let! (c: HttpClient) = login a
            let! (pair: HttpResponseMessage * string) = getText c "/admin/histoires/ajouter"
            let _, addHtml = pair
            let! (created: HttpResponseMessage) =
                post c "/admin/histoires/ajouter" [
                    "__csrf", hidden "__csrf" addHtml
                    "category", "family"; "titleFr", "Pique-nique au mont Royal"; "titleEn", "Picnic on Mount Royal"
                    "slugFr", ""; "slugEn", ""; "bodyFr", "Une après-midi au soleil."; "bodyEn", "A sunny afternoon."
                    "location", "Mont Royal"; "sessionDate", "2026-07-12"; "consentOn", "2026-07-20"
                    "metaTitleFr", ""; "metaTitleEn", ""; "metaDescriptionFr", ""; "metaDescriptionEn", "" ]
            Expect.equal created.StatusCode HttpStatusCode.SeeOther "created"
            let editUrl = (string created.Headers.Location).Split('?')[0]
            let id = Regex.Match(editUrl, @"/(\d+)/").Groups[1].Value
            // Upload one generated JPEG.
            let! (pair: HttpResponseMessage * string) = getText c editUrl
            let _, editHtml = pair
            let bytes = ChoukStudio.Web.Infrastructure.ImageProcessing.placeholderJpeg 1400 1000 [| 120.0; 90.0; 60.0 |] "T"
            let content = new MultipartFormDataContent()
            content.Add(new StringContent(hidden "__csrf" editHtml), "__csrf")
            let filePart = new ByteArrayContent(bytes)
            filePart.Headers.ContentType <- Headers.MediaTypeHeaderValue "image/jpeg"
            content.Add(filePart, "files", "../../evil name.jpg")
            let! (up: HttpResponseMessage) = c.PostAsync(sprintf "/admin/histoires/%s/images" id, content)
            Expect.stringContains (string up.Headers.Location) "n=1&e=0" "uploaded"
            // Publication blocked while alt texts are missing.
            let! (pair: HttpResponseMessage * string) = getText c editUrl
            let _, editHtml2 = pair
            let! (blocked: HttpResponseMessage) = post c (sprintf "/admin/histoires/%s/publier" id) [ "__csrf", hidden "__csrf" editHtml2 ]
            Expect.stringContains (string blocked.Headers.Location) "publish_blocked" "blocked"
            let! (pair: HttpResponseMessage * string) = getText c "/seances/famille/pique-nique-au-mont-royal"
            let r, _ = pair
            Expect.equal r.StatusCode HttpStatusCode.NotFound "draft not public"
            // Alt texts FR/EN, then publication succeeds and the story is public in both languages.
            // One "save all texts" form for every image of the story (fields suffixed with the image id).
            let imageId = Regex.Match(editHtml2, @"name=""altFr-(\d+)""").Groups[1].Value
            Expect.isNotEmpty imageId "image text fields"
            Expect.stringContains editHtml2 (sprintf @"action=""/admin/histoires/%s/images/textes""" id) "save-all form"
            let! (alt: HttpResponseMessage) =
                post c (sprintf "/admin/histoires/%s/images/textes" id)
                    [ "__csrf", hidden "__csrf" editHtml2
                      "altFr-" + imageId, "Famille sur une couverture"
                      "altEn-" + imageId, "Family on a blanket" ]
            Expect.equal alt.StatusCode HttpStatusCode.SeeOther "alt saved"
            let! (pub: HttpResponseMessage) = post c (sprintf "/admin/histoires/%s/publier" id) [ "__csrf", hidden "__csrf" editHtml2 ]
            Expect.stringContains (string pub.Headers.Location) "published" "published"
            let! (pair: HttpResponseMessage * string) = getText c "/seances/famille/pique-nique-au-mont-royal"
            let fr, frBody = pair
            Expect.equal fr.StatusCode HttpStatusCode.OK "public FR"
            Expect.stringContains frBody "Famille sur une couverture" "FR alt"
            let! (pair: HttpResponseMessage * string) = getText c "/en/sessions/family/picnic-on-mount-royal"
            let en, enBody = pair
            Expect.equal en.StatusCode HttpStatusCode.OK "public EN"
            Expect.stringContains enBody "Family on a blanket" "EN alt"
            Expect.isFalse (frBody.Contains "evil name") "uploaded file name never used"
            // Optimisation: AVIF source first, and the first story image (LCP) is neither lazy nor faded.
            Expect.stringContains frBody "<source type=\"image/avif\"" "AVIF source offered"
            let firstImg = Regex.Match(frBody, @"<div class=""mosaic"">.*?<img ([^>]+)>", RegexOptions.Singleline).Groups[1].Value
            Expect.stringContains firstImg "fetchpriority=\"high\"" "LCP image has fetchpriority=high"
            Expect.isFalse (firstImg.Contains "loading=\"lazy\"") "LCP image is not lazy"
        }

        testTask "rate limit on the booking form also covers the trailing-slash URL (BUG-01)" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            c.DefaultRequestHeaders.Add("X-Test-Client-Ip", "203.0.113.1")
            let codes = ResizeArray()
            for _ in 1..7 do
                let! (r: HttpResponseMessage) = post c "/reserver/" [ "x", "y" ]
                codes.Add(int r.StatusCode)
            Expect.contains codes 429 "POST /reserver/ should be rate limited like /reserver"
        }

        testTask "booking rate limit is shared by every URL variant: FR/EN, case, slashes (BUG-01)" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            c.DefaultRequestHeaders.Add("X-Test-Client-Ip", "203.0.113.2")
            let variants = [ "/reserver"; "/RESERVER"; "/en/book/"; "/En/Book"; "/reserver/" ]
            let codes = ResizeArray()
            for v in variants do
                let! (r: HttpResponseMessage) = post c v [ "x", "y" ]
                codes.Add(int r.StatusCode)
            Expect.isFalse (codes.Contains 429) (sprintf "5 first POSTs pass the limiter: %A" (List.ofSeq codes))
            // The 6th request, whatever its spelling, is over the shared budget of 5.
            let! (sixth: HttpResponseMessage) = post c "/en/book" [ "x", "y" ]
            Expect.equal (int sixth.StatusCode) 429 "6th POST across variants is limited"
            // Another client IP keeps its own budget.
            let other: HttpClient = a.Client()
            other.DefaultRequestHeaders.Add("X-Test-Client-Ip", "203.0.113.3")
            let! (r: HttpResponseMessage) = post other "/reserver/" [ "x", "y" ]
            Expect.notEqual (int r.StatusCode) 429 "other IP not limited"
        }

        testTask "admin login rate limit also covers the trailing-slash URL (BUG-01)" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            c.DefaultRequestHeaders.Add("X-Test-Client-Ip", "203.0.113.4")
            let codes = ResizeArray()
            for v in [ "/admin/connexion/"; "/admin/connexion"; "/Admin/Connexion/"; "/admin/connexion/"; "/admin/connexion"; "/admin/connexion/" ] do
                let! (r: HttpResponseMessage) = post c v [ "x", "y" ]
                codes.Add(int r.StatusCode)
            Expect.equal codes[5] 429 (sprintf "6th login POST limited: %A" (List.ofSeq codes))
        }

        testTask "anonymous upload POST is refused before reading a large body (BUG-03)" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            let content = new MultipartFormDataContent()
            content.Add(new ByteArrayContent(Array.zeroCreate<byte> (2 * 1024 * 1024)), "files", "big.jpg")
            let! (r: HttpResponseMessage) = c.PostAsync("/admin/histoires/1/images", content)
            Expect.equal r.StatusCode HttpStatusCode.RequestEntityTooLarge "2 MB anonymous upload -> 413 without reading it"
        }

        // Revalidation, boucle 1 (Testeur) : échec volontaire tant que BUG-08 n'est pas corrigé.
        testTask "form over FormOptions limits (key > 2048, > 200 fields) is a client error, not 500 (BUG-08)" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            c.DefaultRequestHeaders.Add("X-Test-Client-Ip", "203.0.113.8")
            let cases =
                [ "/reserver", [ String('a', 3000), "1" ]
                  "/en/book", [ for i in 1..250 -> sprintf "f%d" i, "1" ]
                  "/admin/connexion", [ String('a', 3000), "1" ] ]
            let codes = ResizeArray()
            for url, fields in cases do
                let! (r: HttpResponseMessage) = post c url fields
                codes.Add((url, int r.StatusCode))
            Expect.all codes (fun (_, s) -> s >= 400 && s < 500) (sprintf "4xx expected, got %A" (List.ofSeq codes))
        }

        // Boucle de correction 2 : toutes les limites, routes publiques et admin connecté, sans message interne.
        testTask "every FormOptions limit gives 400/413 without internal message, public and admin routes (BUG-08)" {
            let a = app.Force()
            let! (admin: HttpClient) = login a
            let anon: HttpClient = a.Client()
            let longKey = [ String('a', 3000), "1" ]
            let manyFields = [ for i in 1..250 -> sprintf "f%d" i, "1" ]
            let bigValue = [ "a", String('b', 5 * 1024 * 1024) ]
            let cases =
                [ anon, "/reserver/", longKey, 400
                  anon, "/en/book", manyFields, 400
                  anon, "/reserver", bigValue, 413
                  anon, "/admin/connexion", manyFields, 400
                  admin, "/admin/tarifs", longKey, 400
                  admin, "/admin/histoires/ajouter", manyFields, 400
                  admin, "/admin/demandes/1", bigValue, 413 ]
            for c, url, fields, expected in cases do
                let! (r: HttpResponseMessage) = post c url fields
                let! (body: string) = r.Content.ReadAsStringAsync()
                Expect.equal (int r.StatusCode) expected (sprintf "%s (%d fields)" url fields.Length)
                Expect.isFalse (body.Contains "antiforgery" || body.Contains "limit") (url + ": no internal message: " + body)
        }


        // Runs after the story publication test above: /seances and /seances/famille have a card.
        testTask "story cards: link name is the visible text, h2 before the h3 cards (BUG-05, BUG-06)" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            for url in [ "/seances"; "/seances/famille"; "/en/sessions/family" ] do
                let! (pair: HttpResponseMessage * string) = getText c url
                let _, html = pair
                Expect.stringContains html "story-card__link" (url + ": has a card")
                Expect.isFalse (Regex.IsMatch(html, @"class=""story-card__link""[^>]*aria-labelledby")) (url + ": no aria-labelledby on cards")
                let main = html.Substring(html.IndexOf "<main")
                let h2, h3 = main.IndexOf "<h2", main.IndexOf "<h3"
                Expect.isTrue (h3 > 0 && h2 >= 0 && h2 < h3) (sprintf "%s: an h2 precedes the first h3 (h2 at %d, h3 at %d)" url h2 h3)
        }

        testTask "pricing page: h2 before the h3 price columns (BUG-06)" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            for url in [ "/tarifs"; "/en/pricing" ] do
                let! (pair: HttpResponseMessage * string) = getText c url
                let _, html = pair
                let main = html.Substring(html.IndexOf "<main")
                let h3 = main.IndexOf "<h3"
                if h3 >= 0 then
                    let h2 = main.IndexOf "<h2"
                    Expect.isTrue (h2 >= 0 && h2 < h3) (url + ": h2 before h3")
        }

        testTask "language navs have distinct names; sticky book link sits in a landmark (BUG-07)" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            for url in [ "/"; "/en"; "/tarifs"; "/en/sessions" ] do
                let! (pair: HttpResponseMessage * string) = getText c url
                let _, html = pair
                let labels =
                    Regex.Matches(html, @"<nav class=""lang-switch[^""]*"" aria-label=""([^""]+)""")
                    |> Seq.map (fun m -> m.Groups[1].Value)
                    |> List.ofSeq
                Expect.equal labels.Length 3 (url + ": header, menu, footer")
                Expect.equal (List.distinct labels).Length 3 (sprintf "%s: distinct names %A" url labels)
                Expect.isTrue (Regex.IsMatch(html, @"<aside class=""sticky-book-region"" aria-label=""[^""]+""><a class=""sticky-book""")) (url + ": sticky link in a labelled aside")
        }

        // Optimisation (06): before, CSS/JS/SVG were never compressed and nothing was over HTTPS.
        testTask "HTML and static assets are compressed (brotli, gzip), HTTP and HTTPS; fingerprinted assets are immutable" {
            let a = app.Force()
            let get (baseUrl: string) (url: string) (encoding: string) =
                task {
                    let c: HttpClient = a.Client()
                    c.BaseAddress <- Uri baseUrl
                    use req = new HttpRequestMessage(HttpMethod.Get, url)
                    req.Headers.TryAddWithoutValidation("Accept-Encoding", encoding) |> ignore
                    let! (r: HttpResponseMessage) = c.SendAsync req
                    let! (bytes: byte[]) = r.Content.ReadAsByteArrayAsync()
                    return r, bytes
                }
            let! (home: HttpResponseMessage * byte[]) = get "http://localhost" "/" "identity"
            let html = Text.Encoding.UTF8.GetString(snd home)
            let css = Regex.Match(html, @"/css/site\.css\?v=[0-9a-f]+").Value
            let logo = Regex.Match(html, @"/img/logo-monogram-encre\.svg\?v=[0-9a-f]+").Value
            Expect.isNotEmpty css "fingerprinted CSS"
            Expect.isNotEmpty logo "fingerprinted logo"
            for baseUrl in [ "http://localhost"; "https://localhost" ] do
                for url in [ "/"; css; logo ] do
                    let! (pair: HttpResponseMessage * byte[]) = get baseUrl url "gzip, br"
                    let r, bytes = pair
                    Expect.equal r.StatusCode HttpStatusCode.OK (baseUrl + url)
                    Expect.sequenceEqual (r.Content.Headers.ContentEncoding |> List.ofSeq) [ "br" ] (sprintf "%s%s brotli" baseUrl url)
                    if url <> "/" then
                        Expect.stringContains (string r.Headers.CacheControl) "immutable" (url + " immutable")
                        let text = unbrotli bytes
                        Expect.isLessThan bytes.Length text.Length (url + " really compressed")
                let! (gz: HttpResponseMessage * byte[]) = get baseUrl css "gzip"
                Expect.sequenceEqual ((fst gz).Content.Headers.ContentEncoding |> List.ofSeq) [ "gzip" ] (baseUrl + " gzip fallback")
            let! (plain: HttpResponseMessage * byte[]) = get "http://localhost" css "identity"
            Expect.isEmpty ((fst plain).Content.Headers.ContentEncoding |> List.ofSeq) "no encoding when not accepted"
        }

        testTask "every nav has its own name, hidden menu included (BUG-09)" {
            let a = app.Force()
            let c: HttpClient = a.Client()
            for url in [ "/"; "/en"; "/reserver"; "/en/faq" ] do
                let! (pair: HttpResponseMessage * string) = getText c url
                let _, html = pair
                let labels =
                    Regex.Matches(html, @"<nav [^>]*aria-label=""([^""]+)""")
                    |> Seq.map (fun m -> m.Groups[1].Value)
                    |> List.ofSeq
                Expect.isGreaterThanOrEqual labels.Length 5 (sprintf "%s: menu, footer and 3 language navs %A" url labels)
                Expect.equal (List.distinct labels).Length labels.Length (sprintf "%s: distinct names %A" url labels)
                Expect.equal (Regex.Matches(html, @"<nav ").Count) labels.Length (url + ": every nav is named")
        }
    ]
