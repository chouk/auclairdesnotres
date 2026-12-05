/// Booking request form (architecture §8.2): CSRF (pipeline), honeypot, encrypted
/// time token, pure server-side validation, PRG with 303, then two e-mails.
/// The request is always stored BEFORE e-mails are sent; an e-mail failure is logged
/// (without personal data) and never loses the request.
module ChoukStudio.Web.Controllers.BookingController

open System
open System.Globalization
open Microsoft.AspNetCore.DataProtection
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.Logging
open Giraffe
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web
open ChoukStudio.Web.I18n
open ChoukStudio.Web.Infrastructure
open ChoukStudio.Web.Views
open ChoukStudio.Web.Controllers.Common

let minFillTime = TimeSpan.FromSeconds 3.0
let maxFillTime = TimeSpan.FromHours 2.0

let private protector (ctx: HttpContext) =
    ctx.GetService<IDataProtectionProvider>().CreateProtector("booking-ts")

let private newTimeToken (ctx: HttpContext) =
    let clock = ctx.GetService<IClock>()
    (protector ctx).Protect(clock.UtcNow.UtcTicks.ToString(CultureInfo.InvariantCulture))

type TokenCheck =
    | Fresh
    | TooFast
    | Expired
    | Invalid

let private checkToken (ctx: HttpContext) (token: string) =
    try
        let ticks = Int64.Parse((protector ctx).Unprotect token, CultureInfo.InvariantCulture)
        let elapsed = (ctx.GetService<IClock>()).UtcNow - DateTimeOffset(ticks, TimeSpan.Zero)

        if elapsed < minFillTime then TooFast
        elif elapsed > maxFillTime then Expired
        else Fresh
    with _ ->
        Invalid

let private pageMeta lang =
    { Layout.pageMeta
          (tr lang "Réserver une séance" "Book a session")
          (tr lang "Formulaire de demande de séance photo famille, couple ou portrait à Montréal. Réponse personnelle sous 48 h, sans engagement." "Request form for a family, couple or portrait photo session in Montréal. Personal reply within 48 hours, no commitment.")
          Routes.Book with
        HideStickyBook = true }

let private renderForm (lang: Lang) (state: BookingViews.FormState) (status: int) : HttpHandler =
    fun next ctx ->
        task {
            let! vctx = viewCtx ctx lang
            return! (setStatusCode status >=> render vctx (pageMeta lang) (BookingViews.form vctx state)) next ctx
        }

let private emptyState (ctx: HttpContext) =
    let field, token = Security.antiforgeryToken ctx

    ({ Values = Map.empty
       Consent = false
       Errors = []
       Expired = false
       CsrfField = field
       CsrfToken = token
       TimeToken = newTimeToken ctx }
    : BookingViews.FormState)

/// GET /reserver?type=famille (S2: the session type is pre-selected).
let form (lang: Lang) : HttpHandler =
    fun next ctx ->
        let state = emptyState ctx

        let preselected =
            match ctx.TryGetQueryStringValue "type" with
            | Some v ->
                match parseTypeQuery lang (v.Trim().ToLowerInvariant()) with
                | Some c -> Map.ofList [ "sessionType", SessionCategory.code c ]
                | None -> Map.empty
            | None -> Map.empty

        renderForm lang { state with Values = preselected } 200 next ctx

let private fields =
    [ "fullName"; "email"; "phone"; "sessionType"; "peopleCount"; "preferredPeriod"; "preferredMoment"; "locationType"; "locationDetail"; "budgetRange"; "source"; "message" ]

let private thanksPath lang = Routes.path lang Routes.BookThanks

/// Sends one e-mail; a failure is logged without personal data and never loses the request.
let private sendSafely (mail: IEmailSender) (logger: ILogger) (id: int64) (kind: string) (message: EmailMessage) =
    task {
        try
            do! mail.SendAsync(message, Threading.CancellationToken.None)
        with ex ->
            logger.LogError("Booking request {Id}: {Kind} e-mail failed ({Error})", id, kind, ex.GetType().Name)
    }

/// Pure: posted form -> (values shown back, consent, raw form for validation).
let private parsePosted (posted: IFormCollection) =
    let values = fields |> List.map (fun f -> f, formValue posted f) |> Map.ofList
    let consent = formBool posted "consent"

    let raw: BookingForm =
        { FullName = values["fullName"]
          Email = values["email"]
          Phone = values["phone"]
          SessionType = values["sessionType"]
          PeopleCount = values["peopleCount"]
          PreferredPeriod = values["preferredPeriod"]
          PreferredMoment = values["preferredMoment"]
          LocationType = values["locationType"]
          LocationDetail = values["locationDetail"]
          BudgetRange = values["budgetRange"]
          Source = values["source"]
          Message = values["message"]
          Consent = consent }

    values, consent, raw

/// Stores the request (always first), sends both e-mails, then PRG: 303 to the thank-you page.
let private store (lang: Lang) (request: ValidBookingRequest) : HttpHandler =
    fun next ctx ->
        task {
            let logger = ctx.GetLogger("Booking")
            let settings = settings ctx
            let clock = ctx.GetService<IClock>()
            let mail = ctx.GetService<IEmailSender>()
            let! id = BookingRequests.insert (db ctx) ctx.RequestAborted clock.UtcNow settings.Privacy.PolicyVersion request
            logger.LogInformation("Booking request {Id} stored", id)
            do! sendSafely mail logger id "notification" (Emails.photographerNotice settings.SiteBaseUrl settings.Email.NotifyTo id request)
            do! sendSafely mail logger id "acknowledgement" (Emails.clientAcknowledgement settings.SiteBaseUrl request)
            return! seeOther (thanksPath lang) next ctx
        }

let private decide lang token (state: BookingViews.FormState) validation : HttpHandler =
    match token, validation with
    | Expired, _ -> renderForm lang { state with Expired = true } 200
    | _, Error errors -> renderForm lang { state with Errors = errors } 422
    | _, Ok request -> store lang request

/// POST /reserver (antiforgery already validated by the router pipeline).
let submit (lang: Lang) : HttpHandler =
    fun next ctx ->
        task {
            let logger = ctx.GetLogger("Booking")
            let! posted = readForm ctx

            // Bots: honeypot filled, or token missing / tampered / too fast.
            // They see the thank-you page and nothing is stored (silent).
            let honeypot = formValue posted "website" <> ""
            let token = checkToken ctx (formValue posted "ts")

            let isSpam = honeypot || token = TooFast || token = Invalid

            if isSpam then
                logger.LogInformation("Booking form: spam discarded")
                return! seeOther (thanksPath lang) next ctx
            else
                let values, consent, raw = parsePosted posted
                let state = { emptyState ctx with Values = values; Consent = consent }

                return! decide lang token state (Booking.validate lang raw) next ctx
        }

let thanks (lang: Lang) : HttpHandler =
    fun next ctx ->
        task {
            let! vctx = viewCtx ctx lang

            let pm =
                { Layout.pageMeta (tr lang "Merci pour votre demande" "Thank you for your request") (Content.thanksTitle lang) Routes.BookThanks with
                    NoIndex = true
                    HideStickyBook = true }

            return! render vctx pm (BookingViews.thanks vctx) next ctx
        }
