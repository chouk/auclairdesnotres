module ChoukStudio.Web.Program

open System
open System.IO
open System.IO.Compression
open System.Net
open System.Threading
open Microsoft.AspNetCore.Authentication.Cookies
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.DataProtection
open Microsoft.AspNetCore.Http
open Microsoft.AspNetCore.Http.Features
open Microsoft.AspNetCore.HttpOverrides
open Microsoft.AspNetCore.ResponseCompression
open Microsoft.AspNetCore.StaticFiles
open Microsoft.Extensions.Configuration
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.Hosting
open Microsoft.Extensions.Logging
open Microsoft.Extensions.Logging.Abstractions
open Microsoft.Extensions.Primitives
open Saturn
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web.Settings
open ChoukStudio.Web.Infrastructure

/// Relative paths in configuration are resolved against the content root,
/// so the app behaves the same on Windows and Linux.
let private fromRoot (root: string) (path: string) =
    if Path.IsPathRooted path then path else Path.GetFullPath(Path.Combine(root, path))

let private resolvePaths (root: string) (raw: AppSettings) =
    { raw with
        Email = { raw.Email with DropFolder = fromRoot root raw.Email.DropFolder }
        Storage =
            { raw.Storage with
                UploadsFolder = fromRoot root raw.Storage.UploadsFolder
                OriginalsFolder = fromRoot root raw.Storage.OriginalsFolder }
        DataProtectionKeysFolder = fromRoot root raw.DataProtectionKeysFolder }

/// Max request size of the upload routes: 20 files of MaxUploadBytes, plus margin.
let private uploadRequestLimit (settings: AppSettings) =
    settings.Storage.MaxUploadBytes * 20L + 1024L * 1024L

let private configureServices (ctx: HostBuilderContext) (services: IServiceCollection) =
    let env = ctx.HostingEnvironment
    let settings = Settings.load ctx.Configuration |> resolvePaths env.ContentRootPath

    ImageProcessing.configure ()
    services.AddSingleton<AppSettings>(settings) |> ignore
    services.AddSingleton<ConnectionFactory>(ConnectionFactory settings.Db) |> ignore
    services.AddSingleton<IClock, SystemClock>() |> ignore

    services.AddSingleton<IImageStore>(LocalDiskImageStore(settings.Storage.UploadsFolder, settings.Storage.UploadsBaseUrl))
    |> ignore

    services.AddSingleton<ImageService>() |> ignore

    match settings.Email.Mode with
    | FileDrop -> services.AddSingleton<IEmailSender>(FileDropEmailSender settings.Email) |> ignore
    | Smtp -> services.AddSingleton<IEmailSender>(SmtpEmailSender settings.Email) |> ignore

    services.AddHostedService<RetentionService>() |> ignore
    services.AddHostedService<FocalBackfillService>() |> ignore

    // Keys must survive restarts (admin cookie, antiforgery and booking time tokens).
    services
        .AddDataProtection()
        .SetApplicationName("ChoukStudio")
        .PersistKeysToFileSystem(DirectoryInfo settings.DataProtectionKeysFolder)
    |> ignore

    services.AddAntiforgery(fun o ->
        o.FormFieldName <- "__csrf"
        o.Cookie.Name <- "cs-af"
        o.Cookie.HttpOnly <- true
        o.Cookie.SameSite <- SameSiteMode.Strict
        o.Cookie.SecurePolicy <- CookieSecurePolicy.SameAsRequest)
    |> ignore

    services.Configure<FormOptions>(fun (o: FormOptions) ->
        o.MultipartBodyLengthLimit <- uploadRequestLimit settings
        o.ValueCountLimit <- 200)
    |> ignore

    services
        .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
        .AddCookie(fun o ->
            o.Cookie.Name <- "cs-admin"
            o.Cookie.HttpOnly <- true
            o.Cookie.SameSite <- SameSiteMode.Strict
            o.Cookie.SecurePolicy <-
                if env.IsDevelopment() then CookieSecurePolicy.SameAsRequest else CookieSecurePolicy.Always
            o.LoginPath <- PathString "/admin/connexion"
            o.ExpireTimeSpan <- TimeSpan.FromHours 8.0
            o.SlidingExpiration <- true)
    |> ignore

    services.AddAuthorization() |> ignore
    Security.addRateLimiting services

    // Brotli / gzip for HTML and text assets (CSS, JS, SVG, manifest), HTTPS included.
    // Saturn's use_gzip kept the defaults: static files were never compressed (the middleware
    // ran after UseStaticFiles) and, behind the TLS proxy, every request is HTTPS, so nothing
    // at all was compressed in production (EnableForHttps = false). BREACH: the antiforgery
    // and booking time tokens are re-encrypted with a random IV on every response, so the
    // pages carry no stable secret to guess.
    services.AddResponseCompression(fun o ->
        o.EnableForHttps <- true
        o.Providers.Add<BrotliCompressionProvider>()
        o.Providers.Add<GzipCompressionProvider>()
        o.MimeTypes <- Seq.append ResponseCompressionDefaults.MimeTypes [ "image/svg+xml"; "application/manifest+json" ])
    |> ignore

    services.Configure<BrotliCompressionProviderOptions>(fun (o: BrotliCompressionProviderOptions) ->
        o.Level <- CompressionLevel.Optimal)
    |> ignore

    services.Configure<GzipCompressionProviderOptions>(fun (o: GzipCompressionProviderOptions) ->
        o.Level <- CompressionLevel.Optimal)
    |> ignore

/// Applies pending migrations when Database:MigrateOnStartup = true (dev default),
/// then (Development only) creates the admin account from DevAdmin:* if none exists.
let private migrate (app: IApplicationBuilder) =
    let services = app.ApplicationServices
    let settings = services.GetRequiredService<AppSettings>()
    let env = services.GetRequiredService<IHostEnvironment>()
    let logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup")
    logger.LogInformation("libvips {Version} (NetVips)", ImageProcessing.libvipsVersion ())

    if settings.MigrateOnStartup then
        let outcome = Migrations.run settings.Db

        if outcome.Succeeded then
            logger.LogInformation("Database up to date ({Count} script(s) applied).", outcome.AppliedScripts.Length)
        else
            failwithf "Database migration failed: %s" (defaultArg outcome.Error "unknown error")

    match env.IsDevelopment(), settings.DevAdmin with
    | true, Some dev ->
        let db = services.GetRequiredService<ConnectionFactory>()
        let count = (AdminUsers.count db CancellationToken.None).GetAwaiter().GetResult()

        if count = 0L then
            match (AdminAuth.createOrReset db CancellationToken.None dev.Email dev.Password).GetAwaiter().GetResult() with
            | Ok() -> logger.LogInformation("Development admin account created from DevAdmin settings.")
            | Error e -> logger.LogWarning("DevAdmin ignored: {Error}", e)
    | _ -> ()

    app

/// One-year immutable cache for fingerprinted assets (uploads have unique keys,
/// fonts never change, CSS/JS carry ?v=<hash>); one hour for the rest.
let private staticFileOptions () =
    // .avif is spelled out so the variants are served on every runtime version
    // (unknown extensions get a 404 from the static file middleware).
    let types = FileExtensionContentTypeProvider()
    types.Mappings[".avif"] <- "image/avif"

    StaticFileOptions(
        ContentTypeProvider = types,
        OnPrepareResponse =
            fun ctx ->
                let path = ctx.Context.Request.Path
                let immutable =
                    path.StartsWithSegments(PathString "/uploads")
                    || path.StartsWithSegments(PathString "/fonts")
                    || ctx.Context.Request.Query.ContainsKey "v"

                ctx.Context.Response.Headers.CacheControl <-
                    StringValues(if immutable then "public, max-age=31536000, immutable" else "public, max-age=3600")
    )

let private configurePipeline (app: IApplicationBuilder) =
    let services = app.ApplicationServices
    let env = services.GetRequiredService<IHostEnvironment>()
    let settings = services.GetRequiredService<AppSettings>()
    ChoukStudio.Web.Views.ViewModel.Assets.webRoot <- Path.Combine(env.ContentRootPath, "wwwroot")

    // Behind a reverse proxy, trust X-Forwarded-* only from the configured proxies
    // (addresses, or networks in CIDR form for a container network). A typo fails at startup
    // rather than silently ignoring the proxy (wrong client IP for the rate limiter, http links).
    if not (settings.KnownProxies.IsEmpty && settings.KnownNetworks.IsEmpty) then
        let options = ForwardedHeadersOptions(ForwardedHeaders = (ForwardedHeaders.XForwardedFor ||| ForwardedHeaders.XForwardedProto))

        for p in settings.KnownProxies do
            match IPAddress.TryParse p with
            | true, ip -> options.KnownProxies.Add ip
            | _ -> failwithf "ReverseProxy:KnownProxies: '%s' is not an IP address." p

        for n in settings.KnownNetworks do
            match System.Net.IPNetwork.TryParse n with
            | true, network -> options.KnownIPNetworks.Add network
            | _ -> failwithf "ReverseProxy:KnownNetworks: '%s' is not a CIDR network (e.g. 172.16.0.0/12)." n

        app.UseForwardedHeaders options |> ignore

    // First after the forwarded headers, so static files are compressed too.
    app.UseResponseCompression() |> ignore

    if not (env.IsDevelopment()) then
        app.UseHsts() |> ignore

    app.Use(Security.securityHeaders) |> ignore

    // Oversized bodies and forms over FormOptions limits -> 413/400 rather than 500 (BUG-02, BUG-08).
    app.Use(Security.clientErrors) |> ignore

    app.UseStaticFiles(staticFileOptions ()) |> ignore

    app
    |> migrate
    |> fun a ->
        a.UseAuthentication() |> ignore
        // Body limits depend on the admin cookie, so they come after authentication (BUG-03).
        a.Use(Security.bodyLimits (uploadRequestLimit settings)) |> ignore
        a.UseAuthorization().UseRateLimiter()

// ---------------------------------------------------------------- CLI

/// CLI commands read the configuration of the current folder (run them from
/// ChoukStudio.Web, as the scripts do): appsettings, user-secrets (Development), env vars.
let private cliSettings () =
    let envName =
        match Environment.GetEnvironmentVariable "ASPNETCORE_ENVIRONMENT" with
        | null
        | "" -> "Production"
        | e -> e

    let builder =
        ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional = false)
            .AddJsonFile(sprintf "appsettings.%s.json" envName, optional = true)

    if envName = "Development" then
        builder.AddUserSecrets(Reflection.Assembly.GetExecutingAssembly(), optional = true) |> ignore

    builder.AddEnvironmentVariables() |> ignore
    Settings.load (builder.Build()) |> resolvePaths (Directory.GetCurrentDirectory())

let private runMigrationsOnly () =
    let settings = cliSettings ()
    let outcome = Migrations.run settings.Db

    match outcome.Error with
    | None ->
        printfn "Migrations OK: %d script(s) applied %A" outcome.AppliedScripts.Length outcome.AppliedScripts
        0
    | Some err ->
        eprintfn "Migrations FAILED: %s" err
        1

/// Reads a password without echo (or from CHOUK_ADMIN_PASSWORD for scripted setups).
let private readPassword () =
    match Environment.GetEnvironmentVariable "CHOUK_ADMIN_PASSWORD" with
    | null
    | "" ->
        printf "Mot de passe (%d caractères minimum) : " AdminAuth.minPasswordLength
        let sb = Text.StringBuilder()
        let mutable reading = true

        while reading do
            let key = Console.ReadKey(true)

            match key.Key with
            | ConsoleKey.Enter -> reading <- false
            | ConsoleKey.Backspace when sb.Length > 0 -> sb.Length <- sb.Length - 1
            | _ when not (Char.IsControl key.KeyChar) -> sb.Append key.KeyChar |> ignore
            | _ -> ()

        printfn ""
        sb.ToString()
    | fromEnv -> fromEnv

let private createAdmin (email: string) =
    let settings = cliSettings ()
    let migration = Migrations.run settings.Db

    if not migration.Succeeded then
        eprintfn "Migrations FAILED: %s" (defaultArg migration.Error "")
        1
    else
        let db = ConnectionFactory settings.Db

        match (AdminAuth.createOrReset db CancellationToken.None email (readPassword ())).GetAwaiter().GetResult() with
        | Ok() ->
            printfn "Compte administrateur prêt : %s" (AdminUsers.normalizeEmail email)
            0
        | Error e ->
            eprintfn "%s" e
            1

/// Container health probe (the runtime image has no shell nor curl): GET /healthz on the
/// local port. HEALTHCHECK_URL overrides the address. Exit code 0 = healthy.
let private healthcheck () =
    let url =
        match Environment.GetEnvironmentVariable "HEALTHCHECK_URL" with
        | null
        | "" ->
            let port =
                match Environment.GetEnvironmentVariable "ASPNETCORE_HTTP_PORTS" with
                | null
                | "" -> "8080"
                | ports -> (ports.Split([| ';'; ',' |], StringSplitOptions.RemoveEmptyEntries) |> Array.head).Trim()

            sprintf "http://127.0.0.1:%s/healthz" port
        | u -> u

    try
        use client = new Net.Http.HttpClient(Timeout = TimeSpan.FromSeconds 5.0)
        use response = client.GetAsync(url).GetAwaiter().GetResult()
        printfn "%s -> %d" url (int response.StatusCode)
        if response.IsSuccessStatusCode then 0 else 1
    with ex ->
        eprintfn "%s -> %s" url ex.Message
        1

let private withImageService (action: ConnectionFactory -> ImageService -> Threading.Tasks.Task) =
    let settings = cliSettings ()
    let migration = Migrations.run settings.Db

    if not migration.Succeeded then
        eprintfn "Migrations FAILED: %s" (defaultArg migration.Error "")
        1
    else
        ImageProcessing.configure ()
        let db = ConnectionFactory settings.Db
        let store = LocalDiskImageStore(settings.Storage.UploadsFolder, settings.Storage.UploadsBaseUrl)
        let svc = ImageService(settings, store, db, NullLogger<ImageService>.Instance)
        (action db svc).GetAwaiter().GetResult()
        0

[<EntryPoint>]
let main args =
    match args with
    | [| "migrate" |] -> runMigrationsOnly ()
    | [| "create-admin"; email |] -> createAdmin email
    | [| "seed-demo" |] -> withImageService (fun db svc -> DemoSeed.run db svc (printfn "%s"))
    | [| "remove-demo" |] -> withImageService (fun db svc -> DemoSeed.remove db svc (printfn "%s"))
    | [| "backfill-avif" |] ->
        withImageService (fun _ svc ->
            task {
                let! converted, skipped = svc.BackfillAvifAsync((printfn "%s"), CancellationToken.None)
                printfn "AVIF : %d image(s) complétée(s), %d ignorée(s) (original absent)." converted skipped
            })
    | [| "backfill-focal" |] ->
        withImageService (fun _ svc ->
            task {
                let! computed = svc.BackfillFocalPointsAsync((printfn "%s"), CancellationToken.None)
                printfn "Points d'intérêt : %d image(s) analysée(s)." computed
            })
    | [| "recompute-focal" |] ->
        withImageService (fun db svc ->
            task {
                let! _ = Images.clearFocalPoints db CancellationToken.None
                let! computed = svc.BackfillFocalPointsAsync((printfn "%s"), CancellationToken.None)
                printfn "Points d'intérêt recalculés : %d image(s)." computed
            })
    | [| "healthcheck" |] -> healthcheck ()
    | _ ->
        let app =
            application {
                use_router Router.app
                // No "site.map" diagnostic file: /app is read-only in the container
                // (it only logged "Couldn't write diagnostic site.map file").
                disable_diagnostics
                // Generic bilingual page, never the exception message (BUG-08).
                error_handler Security.errorHandler
                // Response compression is configured in configureServices / configurePipeline
                // (static files and HTTPS included), not with Saturn's use_gzip.
                host_config (fun host -> host.ConfigureServices(configureServices))
                app_config configurePipeline
            }

        run app
        0
