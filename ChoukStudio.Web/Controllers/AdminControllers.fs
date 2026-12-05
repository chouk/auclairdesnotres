/// Admin area (French only). Routed by Saturn routers in Router.fs; every POST
/// goes through the antiforgery pipeline and ends with a 303 redirect (PRG).
namespace ChoukStudio.Web.Controllers.Admin

open System
open System.IO
open System.Security.Claims
open System.Text
open Microsoft.AspNetCore.Authentication
open Microsoft.AspNetCore.Authentication.Cookies
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.Logging
open Giraffe
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web
open ChoukStudio.Web.Infrastructure
open ChoukStudio.Web.Views
open ChoukStudio.Web.Views.AdminViews
open ChoukStudio.Web.Controllers.Common

module AdminCommon =
    let private flashText (ctx: HttpContext) =
        let n = ctx.TryGetQueryStringValue "n" |> Option.defaultValue "0"
        let e = ctx.TryGetQueryStringValue "e" |> Option.defaultValue "0"

        match ctx.TryGetQueryStringValue "msg" with
        | Some "saved" -> Some "Modifications enregistrées."
        | Some "created" -> Some "Élément créé."
        | Some "deleted" -> Some "Élément supprimé."
        | Some "published" -> Some "Histoire publiée."
        | Some "unpublished" -> Some "Histoire dépubliée."
        | Some "publish_blocked" -> Some "Publication impossible : complétez les éléments indiqués."
        | Some "not_deletable" -> Some "Une histoire déjà publiée ne peut pas être supprimée (son numéro ne doit jamais être réutilisé) : dépubliez-la."
        | Some "uploaded" ->
            Some(
                sprintf "%s image(s) importée(s)%s. Pensez aux textes alternatifs FR et EN." n (if e <> "0" then sprintf ", %s fichier(s) refusé(s) (format non accepté, trop grand ou trop lourd)" e else "")
            )
        | Some "nofile" -> Some "Aucun fichier reçu."
        | Some "toomany" -> Some "20 fichiers au maximum par envoi."
        | Some "upload_failed" -> Some "Le fichier a été refusé (JPEG, PNG ou WebP seulement, 12 000 px et 30 Mo au maximum)."
        | Some "validated" -> Some "Avertissement retiré : les prix sont considérés comme validés."
        | _ -> None

    let adminCtx (ctx: HttpContext) : AdminCtx =
        let field, token = Security.antiforgeryToken ctx

        { CsrfField = field
          CsrfToken = token
          Flash = flashText ctx
          ImageUrl = imageUrl ctx
          Settings = settings ctx }

    let page (node: Giraffe.ViewEngine.HtmlElements.XmlNode) : HttpHandler = htmlView node

    /// Copies an uploaded file to a temporary path, runs the NetVips pipeline, deletes the temp file.
    let importUpload (ctx: HttpContext) (file: IFormFile) (storyId: int64 option) (altFr: string) (altEn: string) =
        task {
            let svc = images ctx

            if file.Length = 0L || file.Length > svc.MaxUploadBytes then
                return Error "too_big"
            else
                let tmp = Path.Combine(Path.GetTempPath(), "chouk-upload-" + Guid.NewGuid().ToString "N")

                try
                    do!
                        task {
                            use stream = File.Create tmp
                            do! file.CopyToAsync(stream, ctx.RequestAborted)
                        }

                    return! svc.ImportAsync(tmp, storyId, altFr, altEn, "", ctx.RequestAborted)
                finally
                    if File.Exists tmp then
                        File.Delete tmp
        }

open AdminCommon

module AuthController =
    let private genericError = "Courriel ou mot de passe incorrect, ou compte temporairement verrouillé."

    let loginForm: HttpHandler =
        fun next ctx ->
            if ctx.User.Identity.IsAuthenticated then
                redirectTo false "/admin/demandes" next ctx
            else
                page (login (adminCtx ctx) "" None) next ctx

    let loginSubmit: HttpHandler =
        fun next ctx ->
            task {
                let! form = readForm ctx
                let email = formValue form "email"
                let password = match form.TryGetValue "password" with | true, v -> string v | _ -> ""
                let clock = ctx.GetService<IClock>()
                let now = clock.UtcNow
                let logger = ctx.GetLogger("AdminAuth")
                let! user = AdminUsers.findByEmail (db ctx) ctx.RequestAborted email

                let fail () =
                    (setStatusCode 401 >=> page (login (adminCtx ctx) email (Some genericError))) next ctx

                match user with
                | None ->
                    // Same work as a real check, to not reveal whether the account exists.
                    AdminAuth.verify (AdminAuth.hash "decoy-password-value") password |> ignore
                    return! fail ()
                | Some u when u.LockoutUntil |> Option.exists (fun l -> l > now) ->
                    logger.LogWarning("Admin login refused: account locked")
                    return! fail ()
                | Some u ->
                    match AdminAuth.verify u.PasswordHash password with
                    | Error() ->
                        let failures = u.FailedLoginCount + 1

                        let lockout, count =
                            if failures >= AdminAuth.maxFailures then Some(now.Add AdminAuth.lockoutDuration), 0 else None, failures

                        let! _ = AdminUsers.recordFailure (db ctx) ctx.RequestAborted u.Id count lockout
                        logger.LogWarning("Admin login failed")
                        return! fail ()
                    | Ok newHash ->
                        let! _ = AdminUsers.recordSuccess (db ctx) ctx.RequestAborted u.Id now newHash
                        let identity = ClaimsIdentity([ Claim(ClaimTypes.Name, u.Email); Claim(ClaimTypes.Role, "admin") ], CookieAuthenticationDefaults.AuthenticationScheme)
                        do! ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, ClaimsPrincipal identity)
                        return! seeOther "/admin/demandes" next ctx
            }

    let logout: HttpHandler =
        fun next ctx ->
            task {
                do! ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme)
                return! seeOther "/admin/connexion" next ctx
            }

module RequestsController =
    let index: HttpHandler =
        fun next ctx ->
            task {
                let filter = ctx.TryGetQueryStringValue "statut" |> Option.bind RequestStatus.tryParse
                let! rows = BookingRequests.list (db ctx) ctx.RequestAborted filter
                let! unanswered = BookingRequests.countUnansweredOlderThan (db ctx) ctx.RequestAborted (ctx.GetService<IClock>()).UtcNow 48
                return! page (requestsList (adminCtx ctx) rows filter unanswered) next ctx
            }

    let show (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! BookingRequests.get (db ctx) ctx.RequestAborted id with
                | Some r -> return! page (requestDetail (adminCtx ctx) r) next ctx
                | None -> return! (setStatusCode 404 >=> text "Demande introuvable") next ctx
            }

    let update (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                let! form = readForm ctx
                let status = formValue form "status" |> RequestStatus.tryParse |> Option.defaultValue New
                let notes = formValue form "notes"
                let! _ = BookingRequests.updateStatusAndNotes (db ctx) ctx.RequestAborted id status notes (ctx.GetService<IClock>()).UtcNow
                return! seeOther (sprintf "/admin/demandes/%d?msg=saved" id) next ctx
            }

    let delete (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                let! form = readForm ctx

                if formValue form "confirm" = "yes" then
                    let! _ = BookingRequests.delete (db ctx) ctx.RequestAborted id
                    ctx.GetLogger("Admin").LogInformation("Booking request {Id} permanently deleted", id)
                    return! seeOther "/admin/demandes?msg=deleted" next ctx
                else
                    return! seeOther (sprintf "/admin/demandes/%d" id) next ctx
            }

    /// CSV export (S4). UTF-8 with BOM for Excel; cells starting with = + - @ are
    /// prefixed with ' to prevent formula injection.
    let export: HttpHandler =
        fun next ctx ->
            task {
                let! rows = BookingRequests.list (db ctx) ctx.RequestAborted None

                let cell (value: string) =
                    let v = if isNull value then "" else value
                    let v = if v.Length > 0 && "=+-@\t\r".Contains v[0] then "'" + v else v
                    "\"" + v.Replace("\"", "\"\"") + "\""

                let sb = StringBuilder()
                let header = [ "id"; "recue_le"; "nom"; "courriel"; "telephone"; "type"; "personnes"; "periode"; "moment"; "lieu"; "precision_lieu"; "budget"; "source"; "message"; "langue"; "statut"; "notes"; "consentement"; "version_politique"; "anonymisee_le" ]
                sb.AppendLine(String.Join(";", header)) |> ignore
                let o = Option.defaultValue ""

                for r in rows do
                    let values =
                        [ string r.Id; I18n.localDateTime r.ReceivedAt; r.FullName; r.Email; o r.Phone; r.SessionType; o r.PeopleCount
                          r.PreferredPeriod; o r.PreferredMoment; o r.LocationType; o r.LocationDetail; o r.BudgetRange; o r.Source
                          r.Message; r.Lang; r.Status; r.InternalNotes; I18n.localDateTime r.ConsentAt; r.ConsentPolicyVersion
                          r.AnonymizedAt |> Option.map I18n.localDateTime |> o ]

                    sb.AppendLine(String.Join(";", values |> List.map cell)) |> ignore

                let bytes = Array.append (Encoding.UTF8.GetPreamble()) (Encoding.UTF8.GetBytes(sb.ToString()))
                ctx.SetContentType "text/csv; charset=utf-8"
                ctx.SetHttpHeader("Content-Disposition", sprintf "attachment; filename=\"demandes-%s.csv\"" (DateTime.UtcNow.ToString "yyyy-MM-dd"))
                return! ctx.WriteBytesAsync bytes
            }

module StoriesController =
    let private editPath (id: int64) = sprintf "/admin/histoires/%d/modifier" id

    let index: HttpHandler =
        fun next ctx ->
            task {
                let! rows = Stories.listAll (db ctx) ctx.RequestAborted
                return! page (storiesList (adminCtx ctx) rows) next ctx
            }

    let addForm: HttpHandler =
        fun next ctx -> page (storyForm (adminCtx ctx) None None [] None []) next ctx

    /// Reads and checks the story form; slugs are generated from titles when empty.
    let private readInput (ctx: HttpContext) (exceptId: int64) =
        task {
            let! form = readForm ctx
            let get = formValue form
            let titleFr, titleEn = get "titleFr", get "titleEn"
            let slugFr = Slug.fromText (if get "slugFr" = "" then titleFr else get "slugFr")
            let slugEn = Slug.fromText (if get "slugEn" = "" then titleEn else get "slugEn")
            let code = get "category"
            let! frTaken = Stories.slugExists (db ctx) ctx.RequestAborted Fr slugFr exceptId
            let! enTaken = Stories.slugExists (db ctx) ctx.RequestAborted En slugEn exceptId

            let errors =
                [ if titleFr = "" || titleEn = "" then "Les titres FR et EN sont obligatoires."
                  if SessionCategory.tryParseCode code |> Option.isNone then "Catégorie invalide."
                  if slugFr = "" || slugEn = "" then "Impossible de générer l’adresse : saisissez un titre ou une adresse (lettres et chiffres)."
                  if frTaken then sprintf "L’adresse FR « %s » est déjà utilisée." slugFr
                  if enTaken then sprintf "L’adresse EN « %s » est déjà utilisée." slugEn
                  if titleFr.Length > 200 || titleEn.Length > 200 then "Titre trop long (200 caractères maximum)." ]

            let input: StoryInput =
                { CategoryCode = code
                  SlugFr = slugFr
                  SlugEn = slugEn
                  TitleFr = titleFr
                  TitleEn = titleEn
                  BodyFr = get "bodyFr"
                  BodyEn = get "bodyEn"
                  Location = get "location"
                  SessionDate = formDate form "sessionDate"
                  ClientConsentOn = formDate form "consentOn"
                  MetaTitleFr = formOption form "metaTitleFr"
                  MetaTitleEn = formOption form "metaTitleEn"
                  MetaDescriptionFr = formOption form "metaDescriptionFr"
                  MetaDescriptionEn = formOption form "metaDescriptionEn" }

            return input, errors
        }

    /// Unsaved values shown back in the form when validation fails.
    let private asRow (id: int64) (input: StoryInput) (existing: StoryRow option) : StoryRow =
        { Id = id
          Numero = existing |> Option.bind (fun s -> s.Numero)
          CategoryId = 0L
          CategoryCode = input.CategoryCode
          SlugFr = input.SlugFr
          SlugEn = input.SlugEn
          TitleFr = input.TitleFr
          TitleEn = input.TitleEn
          BodyFr = input.BodyFr
          BodyEn = input.BodyEn
          Location = input.Location
          SessionDate = input.SessionDate
          ClientConsentOn = input.ClientConsentOn
          IsPublished = existing |> Option.exists (fun s -> s.IsPublished)
          PublishedAt = None
          IsFeatured = existing |> Option.exists (fun s -> s.IsFeatured)
          SortOrder = 0
          CoverImageId = existing |> Option.bind (fun s -> s.CoverImageId)
          MetaTitleFr = input.MetaTitleFr
          MetaTitleEn = input.MetaTitleEn
          MetaDescriptionFr = input.MetaDescriptionFr
          MetaDescriptionEn = input.MetaDescriptionEn }

    let create: HttpHandler =
        fun next ctx ->
            task {
                let! input, errors = readInput ctx 0L

                if errors.IsEmpty then
                    let! id = Stories.create (db ctx) ctx.RequestAborted input
                    return! seeOther (editPath id + "?msg=created") next ctx
                else
                    // Draft values shown back; the form still posts to /ajouter.
                    return! (setStatusCode 422 >=> page (storyForm (adminCtx ctx) None (Some(asRow 0L input None)) [] None errors)) next ctx
            }

    let edit (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Stories.get (db ctx) ctx.RequestAborted id with
                | None -> return! (setStatusCode 404 >=> text "Histoire introuvable") next ctx
                | Some s ->
                    let! imgs = Images.forStory (db ctx) ctx.RequestAborted id
                    let check = Story.canPublish (StoryRow.toDomain imgs s)
                    return! page (storyForm (adminCtx ctx) (Some s) None imgs (Some check) []) next ctx
            }

    let update (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Stories.get (db ctx) ctx.RequestAborted id with
                | None -> return! (setStatusCode 404 >=> text "Histoire introuvable") next ctx
                | Some existing ->
                    let! input, errors = readInput ctx id

                    if errors.IsEmpty then
                        let! _ = Stories.update (db ctx) ctx.RequestAborted id input
                        return! seeOther (editPath id + "?msg=saved") next ctx
                    else
                        let! imgs = Images.forStory (db ctx) ctx.RequestAborted id
                        return! (setStatusCode 422 >=> page (storyForm (adminCtx ctx) (Some existing) (Some(asRow id input (Some existing))) imgs None errors)) next ctx
            }

    let publish (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Stories.get (db ctx) ctx.RequestAborted id with
                | None -> return! (setStatusCode 404 >=> text "Histoire introuvable") next ctx
                | Some s ->
                    let! imgs = Images.forStory (db ctx) ctx.RequestAborted id

                    match Story.canPublish (StoryRow.toDomain imgs s) with
                    | Ok() ->
                        do! Stories.publish (db ctx) ctx.RequestAborted id
                        return! seeOther (editPath id + "?msg=published") next ctx
                    | Error _ -> return! seeOther (editPath id + "?msg=publish_blocked") next ctx
            }

    let unpublish (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                let! _ = Stories.unpublish (db ctx) ctx.RequestAborted id
                return! seeOther (editPath id + "?msg=unpublished") next ctx
            }

    let toggleFeatured (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Stories.get (db ctx) ctx.RequestAborted id with
                | Some s when s.IsPublished ->
                    let! _ = Stories.setFeatured (db ctx) ctx.RequestAborted id (not s.IsFeatured)
                    return! seeOther (editPath id + "?msg=saved") next ctx
                | _ -> return! seeOther (editPath id) next ctx
            }

    let delete (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Stories.get (db ctx) ctx.RequestAborted id with
                | Some s when s.Numero.IsNone ->
                    let! imgs = Images.forStory (db ctx) ctx.RequestAborted id
                    let svc = images ctx

                    for i in imgs do
                        do! svc.DeleteAsync(i, ctx.RequestAborted)

                    let! _ = Stories.deleteIfNeverPublished (db ctx) ctx.RequestAborted id
                    return! seeOther "/admin/histoires?msg=deleted" next ctx
                | Some _ -> return! seeOther (editPath id + "?msg=not_deletable") next ctx
                | None -> return! seeOther "/admin/histoires" next ctx
            }

    let move (direction: int) (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                do! Stories.move (db ctx) ctx.RequestAborted id direction
                return! seeOther "/admin/histoires" next ctx
            }

    let setCover (storyId: int64, imageId: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Images.get (db ctx) ctx.RequestAborted imageId with
                | Some i when i.StoryId = Some storyId ->
                    let! _ = Stories.setCover (db ctx) ctx.RequestAborted storyId (Some imageId)
                    return! seeOther (editPath storyId + "?msg=saved") next ctx
                | _ -> return! seeOther (editPath storyId) next ctx
            }

    /// Saves the alt texts and B&W flag of every image of the story in one submit.
    /// Fields are suffixed with the image id (altFr-12, altEn-12, bw-12); only images
    /// that belong to this story and whose fields were posted are updated.
    let saveImageTexts (storyId: int64) : HttpHandler =
        fun next ctx ->
            task {
                let! form = readForm ctx
                let! imgs = Images.forStory (db ctx) ctx.RequestAborted storyId
                let clip (s: string) = if s.Length > 300 then s.Substring(0, 300) else s

                for img in imgs do
                    let key name = sprintf "%s-%d" name img.Id
                    if form.ContainsKey(key "altFr") || form.ContainsKey(key "altEn") then
                        let! _ =
                            Images.updateText (db ctx) ctx.RequestAborted img.Id
                                (clip (formValue form (key "altFr"))) (clip (formValue form (key "altEn"))) (formBool form (key "bw"))
                        ()

                return! seeOther (editPath storyId + "?msg=saved") next ctx
            }

    /// Multipart upload (architecture §7.2): 20 files max, each checked by bytes.
    let upload (storyId: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Stories.get (db ctx) ctx.RequestAborted storyId with
                | None -> return! (setStatusCode 404 >=> text "Histoire introuvable") next ctx
                | Some story ->
                    let! form = readForm ctx
                    let files = form.Files |> Seq.filter (fun f -> f.Name = "files") |> List.ofSeq

                    if files.IsEmpty then
                        return! seeOther (editPath storyId + "?msg=nofile") next ctx
                    elif files.Length > 20 then
                        return! seeOther (editPath storyId + "?msg=toomany") next ctx
                    else
                        let mutable ok = 0
                        let mutable failed = 0
                        let mutable firstId = None

                        for f in files do
                            match! importUpload ctx f (Some storyId) "" "" with
                            | Ok id ->
                                ok <- ok + 1
                                if firstId.IsNone then firstId <- Some id
                            | Error _ -> failed <- failed + 1

                        if story.CoverImageId.IsNone && firstId.IsSome then
                            let! _ = Stories.setCover (db ctx) ctx.RequestAborted storyId firstId
                            ()

                        return! seeOther (sprintf "%s?msg=uploaded&n=%d&e=%d" (editPath storyId) ok failed) next ctx
            }

module ImagesController =
    let private back (image: ImageRow) =
        match image.StoryId with
        | Some sid -> sprintf "/admin/histoires/%d/modifier" sid
        | None -> "/admin/images-du-site"

    let update (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Images.get (db ctx) ctx.RequestAborted id with
                | None -> return! seeOther "/admin/histoires" next ctx
                | Some image ->
                    let! form = readForm ctx
                    let clip (s: string) = if s.Length > 300 then s.Substring(0, 300) else s
                    let! _ = Images.updateText (db ctx) ctx.RequestAborted id (clip (formValue form "altFr")) (clip (formValue form "altEn")) (formBool form "bw")
                    return! seeOther (back image + "?msg=saved") next ctx
            }

    let move (direction: int) (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Images.get (db ctx) ctx.RequestAborted id with
                | None -> return! seeOther "/admin/histoires" next ctx
                | Some image ->
                    do! Images.move (db ctx) ctx.RequestAborted id direction
                    return! seeOther (back image) next ctx
            }

    let delete (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Images.get (db ctx) ctx.RequestAborted id with
                | None -> return! seeOther "/admin/histoires" next ctx
                | Some image ->
                    do! (images ctx).DeleteAsync(image, ctx.RequestAborted)
                    return! seeOther (back image + "?msg=deleted") next ctx
            }

module TestimonialsController =
    let index: HttpHandler =
        fun next ctx ->
            task {
                let! rows = Testimonials.listAll (db ctx) ctx.RequestAborted
                return! page (testimonialsList (adminCtx ctx) rows) next ctx
            }

    let addForm: HttpHandler =
        fun next ctx -> page (testimonialForm (adminCtx ctx) None None []) next ctx

    let private readInput (ctx: HttpContext) =
        task {
            let! form = readForm ctx
            let get = formValue form

            let input: TestimonialInput =
                { AuthorName = get "author"
                  CategoryCode = formOption form "category" |> Option.filter (fun c -> (SessionCategory.tryParseCode c).IsSome)
                  QuoteFr = get "quoteFr"
                  QuoteEn = get "quoteEn"
                  ClientConsentOn = formDate form "consentOn"
                  IsPublished = formBool form "published"
                  SortOrder = formInt form "sortOrder" |> Option.defaultValue 0 }

            let errors =
                [ if input.AuthorName = "" then "Le nom affiché est obligatoire."
                  if input.QuoteFr = "" || input.QuoteEn = "" then "La citation FR et EN est obligatoire."
                  if input.IsPublished && input.ClientConsentOn.IsNone then "Indiquez la date de l’autorisation écrite avant de publier." ]

            return input, errors
        }

    let create: HttpHandler =
        fun next ctx ->
            task {
                let! input, errors = readInput ctx

                if errors.IsEmpty then
                    let! id = Testimonials.create (db ctx) ctx.RequestAborted input
                    return! seeOther (sprintf "/admin/temoignages/%d/modifier?msg=created" id) next ctx
                else
                    return! (setStatusCode 422 >=> page (testimonialForm (adminCtx ctx) None None errors)) next ctx
            }

    let edit (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Testimonials.get (db ctx) ctx.RequestAborted id with
                | None -> return! (setStatusCode 404 >=> text "Témoignage introuvable") next ctx
                | Some t ->
                    let! photo =
                        match t.PhotoImageId with
                        | Some pid -> Images.get (db ctx) ctx.RequestAborted pid
                        | None -> System.Threading.Tasks.Task.FromResult None

                    return! page (testimonialForm (adminCtx ctx) (Some t) photo []) next ctx
            }

    let update (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                let! input, errors = readInput ctx

                if errors.IsEmpty then
                    let! _ = Testimonials.update (db ctx) ctx.RequestAborted id input
                    return! seeOther (sprintf "/admin/temoignages/%d/modifier?msg=saved" id) next ctx
                else
                    let! t = Testimonials.get (db ctx) ctx.RequestAborted id
                    return! (setStatusCode 422 >=> page (testimonialForm (adminCtx ctx) t None errors)) next ctx
            }

    let private deletePhoto (ctx: HttpContext) (photoId: int64 option) =
        task {
            match photoId with
            | Some pid ->
                match! Images.get (db ctx) ctx.RequestAborted pid with
                | Some img -> do! (images ctx).DeleteAsync(img, ctx.RequestAborted)
                | None -> ()
            | None -> ()
        }

    let uploadPhoto (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Testimonials.get (db ctx) ctx.RequestAborted id with
                | None -> return! seeOther "/admin/temoignages" next ctx
                | Some t ->
                    let! form = readForm ctx

                    match form.Files.GetFile "file" with
                    | null -> return! seeOther (sprintf "/admin/temoignages/%d/modifier?msg=nofile" id) next ctx
                    | file ->
                        match! importUpload ctx file None (formValue form "altFr") (formValue form "altEn") with
                        | Ok imageId ->
                            do! deletePhoto ctx t.PhotoImageId
                            let! _ = Testimonials.setPhoto (db ctx) ctx.RequestAborted id (Some imageId)
                            return! seeOther (sprintf "/admin/temoignages/%d/modifier?msg=uploaded&n=1" id) next ctx
                        | Error _ -> return! seeOther (sprintf "/admin/temoignages/%d/modifier?msg=upload_failed" id) next ctx
            }

    let delete (id: int64) : HttpHandler =
        fun next ctx ->
            task {
                match! Testimonials.get (db ctx) ctx.RequestAborted id with
                | Some t ->
                    let! _ = Testimonials.setPhoto (db ctx) ctx.RequestAborted id None
                    do! deletePhoto ctx t.PhotoImageId
                    let! _ = Testimonials.delete (db ctx) ctx.RequestAborted id
                    ()
                | None -> ()

                return! seeOther "/admin/temoignages?msg=deleted" next ctx
            }

module PricesController =
    let index: HttpHandler =
        fun next ctx ->
            task {
                let! rows = Prices.listAll (db ctx) ctx.RequestAborted
                let! all = SiteSettings.getAll (db ctx) ctx.RequestAborted
                let provisional = all |> Map.tryFind SiteSettings.pricesProvisional = Some "true"
                return! page (prices (adminCtx ctx) rows provisional) next ctx
            }

    let save: HttpHandler =
        fun next ctx ->
            task {
                let! form = readForm ctx
                let code = formValue form "category"

                match SessionCategory.tryParseCode code, formInt form "price" with
                | Some _, Some dollars when dollars >= 0 && dollars < 100000 ->
                    let input: PriceInput =
                        { CategoryCode = code
                          PriceFromCents = dollars * 100
                          DurationMinutes = formInt form "duration"
                          ImageCount = formInt form "images"
                          DeliveryDays = formInt form "days"
                          InclusionsFr = formValue form "inclusionsFr"
                          InclusionsEn = formValue form "inclusionsEn"
                          IsActive = formBool form "active" }

                    let! _ = Prices.upsert (db ctx) ctx.RequestAborted input
                    return! seeOther "/admin/tarifs?msg=saved" next ctx
                | _ -> return! seeOther "/admin/tarifs" next ctx
            }

    let validate: HttpHandler =
        fun next ctx ->
            task {
                let! _ = SiteSettings.set (db ctx) ctx.RequestAborted SiteSettings.pricesProvisional "false"
                return! seeOther "/admin/tarifs?msg=validated" next ctx
            }

module SiteImagesController =
    let private validSlot (slot: string) =
        siteImageSlots |> List.exists (fun (k, _, _) -> k = slot)

    let private currentImages (ctx: HttpContext) =
        task {
            let! all = SiteSettings.getAll (db ctx) ctx.RequestAborted
            let mutable result = Map.empty

            for (key, _, _) in siteImageSlots do
                match SiteSettings.tryInt64 key all with
                | Some id ->
                    match! Images.get (db ctx) ctx.RequestAborted id with
                    | Some img -> result <- result.Add(key, img)
                    | None -> ()
                | None -> ()

            return result
        }

    let index: HttpHandler =
        fun next ctx ->
            task {
                let! current = currentImages ctx
                return! page (siteImages (adminCtx ctx) current) next ctx
            }

    let private removeSlot (ctx: HttpContext) (slot: string) =
        task {
            let! current = currentImages ctx

            match current |> Map.tryFind slot with
            | Some img ->
                let! _ = SiteSettings.remove (db ctx) ctx.RequestAborted slot
                do! (images ctx).DeleteAsync(img, ctx.RequestAborted)
            | None -> ()
        }

    let upload: HttpHandler =
        fun next ctx ->
            task {
                let! form = readForm ctx
                let slot = formValue form "slot"

                match validSlot slot, form.Files.GetFile "file" with
                | true, file when not (isNull file) ->
                    match! importUpload ctx file None (formValue form "altFr") (formValue form "altEn") with
                    | Ok id ->
                        do! removeSlot ctx slot
                        let! _ = SiteSettings.set (db ctx) ctx.RequestAborted slot (string id)
                        return! seeOther "/admin/images-du-site?msg=uploaded&n=1" next ctx
                    | Error _ -> return! seeOther "/admin/images-du-site?msg=upload_failed" next ctx
                | _ -> return! seeOther "/admin/images-du-site?msg=nofile" next ctx
            }

    let remove: HttpHandler =
        fun next ctx ->
            task {
                match ctx.TryGetQueryStringValue "slot" with
                | Some slot when validSlot slot -> do! removeSlot ctx slot
                | _ -> ()

                return! seeOther "/admin/images-du-site?msg=deleted" next ctx
            }
