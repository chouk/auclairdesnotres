module ChoukStudio.Web.Security

open System
open System.IO
open System.Runtime.ExceptionServices
open System.Threading.RateLimiting
open System.Threading.Tasks
open Microsoft.AspNetCore.Antiforgery
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Http
open Microsoft.AspNetCore.RateLimiting
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.Logging
open Microsoft.Extensions.Primitives
open Giraffe

/// Strict headers on every response. No third-party origin is allowed:
/// fonts, scripts (htmx) and images are all self-hosted (Loi 25 + performance).
let applySecurityHeaders (ctx: HttpContext) =
    let h = ctx.Response.Headers
    h["X-Content-Type-Options"] <- StringValues "nosniff"
    h["Referrer-Policy"] <- StringValues "strict-origin-when-cross-origin"
    h["X-Frame-Options"] <- StringValues "DENY"
    h["Permissions-Policy"] <- StringValues "camera=(), microphone=(), geolocation=(), interest-cohort=()"

    h["Content-Security-Policy"] <-
        StringValues(
            "default-src 'self'; img-src 'self' data:; style-src 'self'; script-src 'self'; "
        + "font-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'self'; object-src 'none'"
        )

    if ctx.Request.Path.StartsWithSegments(PathString "/admin") then
        h["X-Robots-Tag"] <- StringValues "noindex, nofollow"
        h["Cache-Control"] <- StringValues "no-store"

/// Middleware form of `applySecurityHeaders`.
let securityHeaders (ctx: HttpContext) (next: RequestDelegate) : Task =
    applySecurityHeaders ctx
    next.Invoke ctx

/// Canonical form of a request path for security decisions: lower case,
/// repeated slashes collapsed, trailing slash removed ("/Admin//Connexion/" -> "/admin/connexion").
let normalizePath (path: string) =
    if String.IsNullOrEmpty path then
        "/"
    else
        let segments = path.ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries)
        "/" + String.Join("/", segments)

/// Rate-limit bucket of a POST, tied to the handler rather than to the raw path (BUG-01):
/// every URL variant that reaches the booking handler (FR or EN, any case, trailing or
/// doubled slash) shares the "booking" bucket, since the dispatcher uses the same
/// `Routes.parse`; the admin login is matched on its normalized path.
let rateLimitBucket (method: string) (path: string) : string option =
    if not (HttpMethods.IsPost method) then
        None
    else
        match Routes.parse path with
        | Some(_, Routes.Book) -> Some "booking"
        | _ when normalizePath path = "/admin/connexion" -> Some "admin-login"
        | _ -> None

/// Requests allowed per bucket and client IP in each window.
let rateLimitPermits = 5
let rateLimitWindow = TimeSpan.FromMinutes 10.0

/// Global limiter: works without endpoint routing (Giraffe/Saturn pipeline).
/// The IP is used in memory only, never stored.
let addRateLimiting (services: IServiceCollection) =
    services.AddRateLimiter(fun options ->
        options.RejectionStatusCode <- StatusCodes.Status429TooManyRequests

        options.GlobalLimiter <-
            PartitionedRateLimiter.Create<HttpContext, string>(fun ctx ->
                match rateLimitBucket ctx.Request.Method ctx.Request.Path.Value with
                | Some bucket ->
                    let ip =
                        match ctx.Connection.RemoteIpAddress with
                        | null -> "unknown"
                        | a -> a.ToString()

                    RateLimitPartition.GetFixedWindowLimiter(
                        bucket + "|" + ip,
                        fun _ ->
                            FixedWindowRateLimiterOptions(
                                PermitLimit = rateLimitPermits,
                                Window = rateLimitWindow,
                                QueueLimit = 0,
                                AutoReplenishment = true
                            )
                    )
                | None -> RateLimitPartition.GetNoLimiter "open"))
    |> ignore

/// Anti-CSRF: hidden field for every <form method="post">.
let antiforgeryToken (ctx: HttpContext) =
    let af = ctx.GetService<IAntiforgery>()
    let tokens = af.GetAndStoreTokens ctx
    tokens.FormFieldName, tokens.RequestToken

/// Body limit of anonymous POSTs under /admin (only the login form is legitimate there).
let anonymousAdminBodyLimit = 1024L * 1024L

let private isUploadPath (path: string) =
    path.EndsWith("/images", StringComparison.Ordinal)
    || path.EndsWith("/photo", StringComparison.Ordinal)
    || path.EndsWith("/images-du-site", StringComparison.Ordinal)

/// Max request body for a request, decided after authentication (BUG-03):
/// - authenticated POST to an upload route: the large upload limit;
/// - anonymous POST under /admin: 1 MB, so nobody can push hundreds of MB before being refused;
/// - otherwise None (server default, 30 MB).
let requestBodyLimit (uploadLimit: int64) (isAuthenticated: bool) (method: string) (path: string) : int64 option =
    let path = if isNull path then "" else path
    let isAdminPost =
        HttpMethods.IsPost method
        && (path.Equals("/admin", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/admin/", StringComparison.OrdinalIgnoreCase))

    match isAdminPost, isAuthenticated with
    | true, true when isUploadPath path -> Some uploadLimit
    | true, false -> Some anonymousAdminBodyLimit
    | _ -> None

/// Middleware applying `requestBodyLimit`; must run after UseAuthentication.
let bodyLimits (uploadLimit: int64) (ctx: HttpContext) (next: RequestDelegate) : Task =
    let isAuthenticated =
        not (isNull ctx.User) && not (isNull ctx.User.Identity) && ctx.User.Identity.IsAuthenticated

    match requestBodyLimit uploadLimit isAuthenticated ctx.Request.Method ctx.Request.Path.Value with
    | Some limit ->
        match ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() with
        | null -> ()
        | feature when not feature.IsReadOnly -> feature.MaxRequestBodySize <- Nullable limit
        | _ -> ()

        // Announced size already too large: answer at once, without reading the body.
        if ctx.Request.ContentLength.HasValue && ctx.Request.ContentLength.Value > limit then
            ctx.Response.StatusCode <- StatusCodes.Status413PayloadTooLarge
            Task.CompletedTask
        else
            next.Invoke ctx
    | None -> next.Invoke ctx

/// Assemblies whose form readers raise InvalidDataException when a posted form breaks
/// the FormOptions limits (FormReader, MultipartReader: WebUtilities; FormFeature: Http).
let private formReaderSources =
    set [ "Microsoft.AspNetCore.WebUtilities"; "Microsoft.AspNetCore.Http" ]

/// Status for a form that breaks a FormOptions limit (BUG-08): a value or a multipart
/// body that is too long is 413; any other limit (key length, field count, malformed
/// multipart) is 400.
let formLimitStatus (e: InvalidDataException) : int =
    let m = if isNull e.Message then "" else e.Message

    if m.Contains("value length limit", StringComparison.OrdinalIgnoreCase)
       || m.Contains("body length limit", StringComparison.OrdinalIgnoreCase) then
        StatusCodes.Status413PayloadTooLarge
    else
        StatusCodes.Status400BadRequest

/// HTTP status for a client-side request failure hidden in an exception chain:
/// - an oversized body raises BadHttpRequestException (413);
/// - a form over the FormOptions limits raises InvalidDataException in the form reader (BUG-08);
/// both are often wrapped by the antiforgery (AntiforgeryValidationException).
/// None = real server error.
let rec clientErrorStatus (e: exn) : int option =
    match e with
    | null -> None
    | :? BadHttpRequestException as b -> Some b.StatusCode
    | :? InvalidDataException as d when not (isNull d.Source) && formReaderSources.Contains d.Source -> Some(formLimitStatus d)
    | :? AggregateException as a when a.InnerExceptions.Count = 1 -> clientErrorStatus a.InnerExceptions[0]
    | _ -> clientErrorStatus e.InnerException

/// Short, non-technical text for a client error status (never the exception message).
let clientErrorText (status: int) =
    if status = StatusCodes.Status413PayloadTooLarge then "Request body too large" else "Bad request"

/// Generic bilingual error page: no exception message, type or trace, in any environment.
let genericErrorPage =
    """<!DOCTYPE html>
<html lang="fr">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex">
<title>Erreur temporaire · Temporary error — Au Clair des Nôtres</title>
<link rel="stylesheet" href="/css/site.css">
</head>
<body>
<main id="contenu" class="error-page">
<h1>Un problème est survenu de notre côté.</h1>
<p>La page n’a pas pu s’afficher. Réessayez dans quelques minutes ou revenez à l’<a href="/">accueil</a>.</p>
<section lang="en" aria-labelledby="error-en">
<h2 id="error-en">Something went wrong on our side.</h2>
<p>The page could not be displayed. Please try again in a few minutes or go back to the <a href="/en">home page</a>.</p>
</section>
</main>
</body>
</html>"""

/// Saturn/Giraffe error handler (replaces Saturn's default, which writes `ex.Message`):
/// client errors (BUG-02, BUG-08) get their 400/413 status and a short text, logged as
/// warnings; real errors are logged in full but answered with the generic page (BUG-08).
let errorHandler (ex: exn) (logger: ILogger) : HttpHandler =
    fun _ ctx ->
        match clientErrorStatus ex with
        | Some status ->
            logger.LogWarning("Client error {Status} on {Method} {Path}: {Reason}", status, ctx.Request.Method, ctx.Request.Path, ex.GetBaseException().Message)
            ctx.Response.Clear()
            applySecurityHeaders ctx
            ctx.SetStatusCode status
            ctx.WriteTextAsync(clientErrorText status)
        | None ->
            logger.LogError(ex, "Unhandled exception on {Method} {Path}", ctx.Request.Method, ctx.Request.Path)
            ctx.Response.Clear()
            applySecurityHeaders ctx
            ctx.Response.Headers["Cache-Control"] <- StringValues "no-store"
            ctx.SetStatusCode StatusCodes.Status500InternalServerError
            ctx.WriteHtmlStringAsync genericErrorPage

/// Middleware: turns those client errors into their status (413/400) instead of a 500 (BUG-02).
let clientErrors (ctx: HttpContext) (next: RequestDelegate) : Task =
    task {
        try
            do! next.Invoke ctx
        with e ->
            match clientErrorStatus e with
            | Some status when not ctx.Response.HasStarted ->
                ctx.Response.Clear()
                applySecurityHeaders ctx
                ctx.Response.StatusCode <- status
                ctx.Response.ContentType <- "text/plain; charset=utf-8"
                do! ctx.Response.WriteAsync(clientErrorText status)
            | _ ->
                ExceptionDispatchInfo.Capture(e).Throw()
    }
    :> Task

/// Rejects unsafe requests whose antiforgery token is missing or invalid.
/// An oversized body (BUG-02) or a form over the FormOptions limits (BUG-08) is answered
/// 413/400 here, before any handler runs.
let requireAntiforgery: HttpHandler =
    fun next ctx ->
        task {
            if HttpMethods.IsGet ctx.Request.Method || HttpMethods.IsHead ctx.Request.Method then
                return! next ctx
            else
                let af = ctx.GetService<IAntiforgery>()

                let! outcome =
                    task {
                        try
                            let! valid = af.IsRequestValidAsync ctx
                            return Ok valid
                        with e ->
                            match clientErrorStatus e with
                            | Some status -> return Error status
                            | None ->
                                ExceptionDispatchInfo.Capture(e).Throw()
                                return Ok false
                    }

                match outcome with
                | Ok true -> return! next ctx
                | Ok false -> return! (setStatusCode 400 >=> text "Invalid antiforgery token") earlyReturn ctx
                | Error status -> return! (setStatusCode status >=> text (clientErrorText status)) earlyReturn ctx
        }
