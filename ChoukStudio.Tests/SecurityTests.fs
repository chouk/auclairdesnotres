/// Regression tests of the correction loops (BUG-01, BUG-02, BUG-03, BUG-08):
/// pure security decisions of the Web layer, without hosting the app.
module ChoukStudio.Tests.SecurityTests

open System
open System.IO
open System.Threading.Tasks
open Microsoft.AspNetCore.Antiforgery
open Microsoft.AspNetCore.Http
open Microsoft.AspNetCore.Http.Features
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.Logging.Abstractions
open Expecto
open ChoukStudio.Web

/// Request body that fails like Kestrel does past MaxRequestBodySize.
type TooLargeBody() =
    inherit Stream()
    override _.CanRead = true
    override _.CanSeek = false
    override _.CanWrite = false
    override _.Length = raise (NotSupportedException())
    override _.Position with get () = 0L and set _ = raise (NotSupportedException())
    override _.Flush() = ()
    override _.Seek(_, _) = raise (NotSupportedException())
    override _.SetLength _ = raise (NotSupportedException())
    override _.Write(_, _, _) = raise (NotSupportedException())
    override _.Read(_: byte[], _: int, _: int) : int = raise (BadHttpRequestException("Request body too large.", 413))
    override _.ReadAsync(_: byte[], _: int, _: int, _: Threading.CancellationToken) : Task<int> =
        raise (BadHttpRequestException("Request body too large.", 413))
    override _.ReadAsync(_: Memory<byte>, _: Threading.CancellationToken) : ValueTask<int> =
        raise (BadHttpRequestException("Request body too large.", 413))

/// Reads a posted body with the real ASP.NET form reader and returns what it throws.
let private formReadError (contentType: string) (body: byte[]) (options: FormOptions) : exn option =
    let ctx = DefaultHttpContext()
    ctx.Request.Method <- "POST"
    ctx.Request.ContentType <- contentType
    ctx.Request.Body <- new MemoryStream(body)
    ctx.Features.Set<IFormFeature>(FormFeature(ctx.Request, options))
    try
        ctx.Request.ReadFormAsync().GetAwaiter().GetResult() |> ignore
        None
    with e -> Some e

let private urlencoded (s: string) = Text.Encoding.ASCII.GetBytes s

let private antiforgeryContext (contentType: string) (body: byte[]) =
    let services = ServiceCollection()
    services.AddLogging().AddAntiforgery() |> ignore
    let provider = services.BuildServiceProvider()
    // A visitor who loaded the form: valid antiforgery cookie, so the form is really read.
    let first = DefaultHttpContext(RequestServices = provider)
    provider.GetRequiredService<IAntiforgery>().GetAndStoreTokens first |> ignore
    let cookie = (string first.Response.Headers.SetCookie).Split(';')[0]
    // Same field limit as Program.fs (the host's HttpContextFactory sets it from FormOptions).
    let ctx = DefaultHttpContext(RequestServices = provider, FormOptions = FormOptions(ValueCountLimit = 200))
    ctx.Request.Method <- "POST"
    ctx.Request.ContentType <- contentType
    ctx.Request.Headers.Cookie <- Microsoft.Extensions.Primitives.StringValues cookie
    ctx.Request.Body <- new MemoryStream(body)
    ctx.Response.Body <- new MemoryStream()
    ctx

let private responseText (ctx: HttpContext) =
    ctx.Response.Body.Position <- 0L
    (new StreamReader(ctx.Response.Body)).ReadToEnd()

[<Tests>]
let tests =
    testList "Security (correction loops)" [
        test "booking bucket is the same for every URL variant (BUG-01)" {
            for p in [ "/reserver"; "/reserver/"; "/RESERVER"; "/Reserver//"; "//reserver"; "/en/book"; "/en/book/"; "/EN/BOOK"; "/en//book/" ] do
                Expect.equal (Security.rateLimitBucket "POST" p) (Some "booking") p
        }

        test "admin login bucket for every spelling; GETs and other pages are not limited (BUG-01)" {
            for p in [ "/admin/connexion"; "/admin/connexion/"; "/Admin/Connexion"; "//admin//connexion//" ] do
                Expect.equal (Security.rateLimitBucket "POST" p) (Some "admin-login") p
            Expect.isNone (Security.rateLimitBucket "GET" "/reserver/") "GET form not limited"
            Expect.isNone (Security.rateLimitBucket "POST" "/reserver/merci") "thank-you page is another page"
            Expect.isNone (Security.rateLimitBucket "POST" "/admin/demandes/1") "admin actions"
            Expect.isNone (Security.rateLimitBucket "POST" "/tarifs") "other page"
        }

        test "normalizePath" {
            Expect.equal (Security.normalizePath "/Admin//Connexion/") "/admin/connexion" "normalized"
            Expect.equal (Security.normalizePath "") "/" "empty"
            Expect.equal (Security.normalizePath "///") "/" "root"
        }

        test "oversized body is a client error even when wrapped (BUG-02)" {
            let tooLarge = BadHttpRequestException("Request body too large.", 413)
            Expect.equal (Security.clientErrorStatus tooLarge) (Some 413) "direct"
            Expect.equal (Security.clientErrorStatus (AntiforgeryValidationException("x", tooLarge))) (Some 413) "wrapped by antiforgery"
            Expect.equal (Security.clientErrorStatus (AggregateException(tooLarge))) (Some 413) "aggregate"
            Expect.isNone (Security.clientErrorStatus (InvalidOperationException "bug")) "real errors stay 500"
        }

        testTask "antiforgery check answers 413 when the body is too large, not 500 (BUG-02)" {
            let services = ServiceCollection()
            services.AddLogging().AddAntiforgery() |> ignore
            let ctx = DefaultHttpContext(RequestServices = services.BuildServiceProvider())
            ctx.Request.Method <- "POST"
            ctx.Request.ContentType <- "multipart/form-data; boundary=----x"
            ctx.Request.Body <- new TooLargeBody()
            ctx.Response.Body <- new MemoryStream()
            let mutable reached = false
            let next: Giraffe.Core.HttpFunc = fun c -> reached <- true; Task.FromResult(Some c)
            let! _ = Security.requireAntiforgery next ctx
            Expect.equal ctx.Response.StatusCode 413 "413"
            Expect.isFalse reached "handler not run"
        }

        test "upload body limit only after authentication (BUG-03)" {
            let big = 600L * 1024L * 1024L
            Expect.equal (Security.requestBodyLimit big true "POST" "/admin/histoires/1/images") (Some big) "admin upload"
            Expect.equal (Security.requestBodyLimit big true "POST" "/admin/temoignages/2/photo") (Some big) "testimonial photo"
            Expect.equal (Security.requestBodyLimit big true "POST" "/admin/images-du-site") (Some big) "site images"
            Expect.equal (Security.requestBodyLimit big false "POST" "/admin/histoires/1/images") (Some Security.anonymousAdminBodyLimit) "anonymous upload capped at 1 MB"
            Expect.equal (Security.requestBodyLimit big false "POST" "/admin/connexion") (Some Security.anonymousAdminBodyLimit) "login capped"
            Expect.isNone (Security.requestBodyLimit big true "POST" "/admin/tarifs") "non-upload admin POST: default"
            Expect.isNone (Security.requestBodyLimit big false "POST" "/reserver") "public form: default"
            Expect.isNone (Security.requestBodyLimit big false "GET" "/admin/histoires") "GET"
        }

        test "form over FormOptions limits is a client error: 400, or 413 when too long (BUG-08)" {
            let ue = "application/x-www-form-urlencoded"
            let cases =
                [ "key > 2048", ue, urlencoded (String('a', 3000) + "=1"), FormOptions(), 400
                  "> 200 fields", ue, urlencoded (String.Join("&", [ for i in 1..250 -> sprintf "f%d=1" i ])), FormOptions(ValueCountLimit = 200), 400
                  "value > 4 MB", ue, urlencoded ("a=" + String('b', 5 * 1024 * 1024)), FormOptions(), 413
                  "multipart > 200 fields",
                  "multipart/form-data; boundary=XyZ",
                  urlencoded (String.Join("", [ for i in 1..250 -> sprintf "--XyZ\r\nContent-Disposition: form-data; name=\"f%d\"\r\n\r\n1\r\n" i ]) + "--XyZ--\r\n"),
                  FormOptions(ValueCountLimit = 200),
                  400
                  "multipart body over its limit",
                  "multipart/form-data; boundary=XyZ",
                  urlencoded ("--XyZ\r\nContent-Disposition: form-data; name=\"a\"\r\n\r\n" + String('b', 4096) + "\r\n--XyZ--\r\n"),
                  FormOptions(MultipartBodyLengthLimit = 1024L),
                  413
                  "multipart without boundary", "multipart/form-data", urlencoded "x", FormOptions(), 400 ]

            for name, contentType, body, options, expected in cases do
                match formReadError contentType body options with
                | None -> failtestf "%s: the form reader should have refused the form" name
                | Some e ->
                    Expect.equal (Security.clientErrorStatus e) (Some expected) (sprintf "%s (%s: %s)" name (e.GetType().Name) e.Message)
                    Expect.equal (Security.clientErrorStatus (AntiforgeryValidationException("x", e))) (Some expected) (name + ", wrapped by antiforgery")
        }

        test "InvalidDataException raised outside the form readers stays a server error (BUG-08)" {
            Expect.isNone (Security.clientErrorStatus (InvalidDataException "corrupt file on disk")) "no source"
            let fromApp = try raise (InvalidDataException "bug") with e -> e
            Expect.isNone (Security.clientErrorStatus fromApp) "thrown by application code"
        }

        testTask "antiforgery check answers 400/413 for a form over the limits, without running the handler (BUG-08)" {
            for body, expected in [ urlencoded (String('a', 3000) + "=1"), 400
                                    urlencoded (String.Join("&", [ for i in 1..250 -> sprintf "f%d=1" i ])), 400
                                    urlencoded ("a=" + String('b', 5 * 1024 * 1024)), 413 ] do
                let ctx = antiforgeryContext "application/x-www-form-urlencoded" body
                let mutable reached = false
                let next: Giraffe.Core.HttpFunc = fun c -> reached <- true; Task.FromResult(Some c)
                let! _ = Security.requireAntiforgery next ctx
                Expect.equal ctx.Response.StatusCode expected "status"
                Expect.isFalse reached "handler not run"
                Expect.isFalse ((responseText ctx).Contains "antiforgery") ("no internal message: " + responseText ctx)
        }

        testTask "error handler: generic bilingual page, never the exception message (BUG-08)" {
            let ctx = DefaultHttpContext()
            ctx.Response.Body <- new MemoryStream()
            let boom = InvalidOperationException("Secret detail: connection string Password=hunter2")
            let next: Giraffe.Core.HttpFunc = fun c -> Task.FromResult(Some c)
            let! _ = Security.errorHandler boom NullLogger.Instance next ctx
            let html = responseText ctx
            Expect.equal ctx.Response.StatusCode 500 "500"
            Expect.stringContains html "Un problème est survenu" "French text"
            Expect.stringContains html "Something went wrong" "English text"
            for leak in [ "Secret"; "hunter2"; "InvalidOperationException"; "   at " ] do
                Expect.isFalse (html.Contains leak) ("no leak: " + leak)
            Expect.isTrue (ctx.Response.Headers.ContainsKey "Content-Security-Policy") "security headers kept"
        }

        testTask "error handler: client errors keep their 400/413 status (BUG-08)" {
            let tooMany = (formReadError "application/x-www-form-urlencoded" (urlencoded (String('a', 3000) + "=1")) (FormOptions())).Value
            let ctx = DefaultHttpContext()
            ctx.Response.Body <- new MemoryStream()
            let next: Giraffe.Core.HttpFunc = fun c -> Task.FromResult(Some c)
            let! _ = Security.errorHandler (AntiforgeryValidationException("Unable to read the antiforgery request token from the posted form.", tooMany)) NullLogger.Instance next ctx
            Expect.equal ctx.Response.StatusCode 400 "400"
            Expect.equal (responseText ctx) "Bad request" "short text only"
        }
    ]
