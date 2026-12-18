module ChoukStudio.Web.Settings

open System
open Microsoft.Extensions.Configuration
open ChoukStudio.Data

/// Typed view of configuration. Values come from appsettings.json, then
/// appsettings.{Environment}.json, then user-secrets (dev) and environment
/// variables (e.g. ConnectionStrings__Main, Email__Smtp__Password).
/// Secrets are never committed.
type EmailMode =
    | FileDrop
    | Smtp

type SmtpSettings =
    { Host: string
      Port: int
      UseStartTls: bool
      User: string
      Password: string }

type EmailSettings =
    { Mode: EmailMode
      From: string
      NotifyTo: string
      DropFolder: string
      Smtp: SmtpSettings }

type StorageSettings =
    { /// Public uploads (generated variants), served as static files.
      UploadsFolder: string
      UploadsBaseUrl: string
      /// Private originals, never served.
      OriginalsFolder: string
      MaxUploadBytes: int64 }

type PrivacySettings =
    { PolicyVersion: string
      RetentionMonthsUnconverted: int
      RetentionMonthsConfirmed: int }

type FeatureSettings = { Journal: bool }

/// Public business information (legal notice, privacy policy, structured data).
/// Empty values are shown as "[à compléter]" so nothing is invented before launch.
type BusinessSettings =
    { OwnerName: string
      ContactEmail: string
      City: string
      Region: string
      InstagramUrl: string
      FacebookUrl: string
      HostingProvider: string
      EmailProvider: string }

/// Development-only bootstrap of the admin account. Values come from user-secrets or
/// environment variables (DevAdmin__Email, DevAdmin__Password), never from versioned files.
type DevAdminSettings = { Email: string; Password: string }

type AppSettings =
    { Db: DbSettings
      MigrateOnStartup: bool
      SiteBaseUrl: string
      Email: EmailSettings
      Storage: StorageSettings
      Privacy: PrivacySettings
      Features: FeatureSettings
      Business: BusinessSettings
      DevAdmin: DevAdminSettings option
      /// Reverse proxies whose X-Forwarded-For is trusted (production).
      KnownProxies: string list
      /// Networks (CIDR, e.g. 172.16.0.0/12 for a Docker network) whose proxies are trusted.
      KnownNetworks: string list
      DataProtectionKeysFolder: string }

let private required (config: IConfiguration) (key: string) =
    match config[key] with
    | null
    | "" -> failwithf "Missing configuration value '%s' (set it in appsettings or as an environment variable)." key
    | v -> v

let private orDefault (config: IConfiguration) (key: string) (fallback: string) =
    match config[key] with
    | null
    | "" -> fallback
    | v -> v

let private intOr config key (fallback: int) =
    match Int32.TryParse(orDefault config key "") with
    | true, v -> v
    | _ -> fallback

let private boolOr config key (fallback: bool) =
    match Boolean.TryParse(orDefault config key "") with
    | true, v -> v
    | _ -> fallback

let private splitList (value: string) =
    value.Split([| ','; ';' |], StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
    |> List.ofArray

let load (config: IConfiguration) : AppSettings =
    let provider =
        match DbProvider.tryParse (orDefault config "Database:Provider" "sqlite") with
        | Some p -> p
        | None -> failwith "Database:Provider must be 'postgres' or 'sqlite'."

    { Db =
        { Provider = provider
          ConnectionString = required config "ConnectionStrings:Main" }
      MigrateOnStartup = boolOr config "Database:MigrateOnStartup" false
      SiteBaseUrl = (orDefault config "Site:BaseUrl" "http://localhost:5016").TrimEnd('/')
      Email =
        { Mode =
            match (orDefault config "Email:Mode" "File").ToLowerInvariant() with
            | "smtp" -> Smtp
            | _ -> FileDrop
          From = orDefault config "Email:From" "Au Clair des Nôtres <bonjour@localhost>"
          NotifyTo = orDefault config "Email:NotifyTo" "photographe@localhost"
          DropFolder = orDefault config "Email:DropFolder" "App_Data/mail"
          Smtp =
            { Host = orDefault config "Email:Smtp:Host" ""
              Port = intOr config "Email:Smtp:Port" 587
              UseStartTls = boolOr config "Email:Smtp:UseStartTls" true
              User = orDefault config "Email:Smtp:User" ""
              Password = orDefault config "Email:Smtp:Password" "" } }
      Storage =
        { UploadsFolder = orDefault config "Storage:UploadsFolder" "wwwroot/uploads"
          UploadsBaseUrl = orDefault config "Storage:UploadsBaseUrl" "/uploads"
          OriginalsFolder = orDefault config "Storage:OriginalsFolder" "App_Data/originals"
          MaxUploadBytes = int64 (intOr config "Storage:MaxUploadMegabytes" 30) * 1024L * 1024L }
      Privacy =
        { PolicyVersion = orDefault config "Privacy:PolicyVersion" "2026-11-27"
          RetentionMonthsUnconverted = intOr config "Privacy:RetentionMonthsUnconverted" 12
          RetentionMonthsConfirmed = intOr config "Privacy:RetentionMonthsConfirmed" 36 }
      Features = { Journal = boolOr config "Features:Journal" false }
      Business =
        { OwnerName = orDefault config "Business:OwnerName" ""
          ContactEmail = orDefault config "Business:ContactEmail" ""
          City = orDefault config "Business:City" "Montréal"
          Region = orDefault config "Business:Region" "QC"
          InstagramUrl = orDefault config "Business:InstagramUrl" ""
          FacebookUrl = orDefault config "Business:FacebookUrl" ""
          HostingProvider = orDefault config "Business:HostingProvider" ""
          EmailProvider = orDefault config "Business:EmailProvider" "" }
      DevAdmin =
        match orDefault config "DevAdmin:Email" "", orDefault config "DevAdmin:Password" "" with
        | "", _
        | _, "" -> None
        | email, password -> Some { Email = email; Password = password }
      KnownProxies = splitList (orDefault config "ReverseProxy:KnownProxies" "")
      KnownNetworks = splitList (orDefault config "ReverseProxy:KnownNetworks" "")
      DataProtectionKeysFolder = orDefault config "DataProtection:KeysFolder" "App_Data/keys" }
