namespace ChoukStudio.Web.Infrastructure

open System
open System.Threading
open System.Threading.Tasks
open Microsoft.AspNetCore.Identity
open Microsoft.Extensions.Hosting
open Microsoft.Extensions.Logging
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web.Settings

/// Loi 25 retention (architecture §12): once a day, anonymizes the requests whose
/// retention period is over (pure rule: Domain/Retention.fs).
type RetentionService(settings: AppSettings, db: ConnectionFactory, clock: IClock, logger: ILogger<RetentionService>) =
    inherit BackgroundService()

    member _.RunOnceAsync(ct: CancellationToken) =
        task {
            let policy =
                { UnconvertedMonths = settings.Privacy.RetentionMonthsUnconverted
                  ConfirmedMonths = settings.Privacy.RetentionMonthsConfirmed }

            let now = clock.UtcNow
            let! candidates = BookingRequests.retentionCandidates db ct
            let mutable count = 0

            for c in candidates do
                let status = RequestStatus.tryParse c.Status |> Option.defaultValue New

                if Retention.isDue policy now status c.StatusChangedAt then
                    let! n = BookingRequests.anonymize db ct c.Id now
                    count <- count + n

            if count > 0 then
                logger.LogInformation("Retention: {Count} request(s) anonymized.", count)

            return count
        }

    override this.ExecuteAsync(ct: CancellationToken) =
        task {
            // Small delay so migrations run first at startup.
            try
                do! Task.Delay(TimeSpan.FromSeconds 10.0, ct)

                while not ct.IsCancellationRequested do
                    try
                        let! _ = this.RunOnceAsync ct
                        ()
                    with
                    | :? OperationCanceledException -> ()
                    | ex -> logger.LogError(ex, "Retention job failed")

                    do! Task.Delay(TimeSpan.FromHours 24.0, ct)
            with :? OperationCanceledException ->
                ()
        }

/// Fills the focal points of images imported before migration 0003, once, shortly
/// after startup (a few hundred ms per photo, one at a time through ImageService's gate).
type FocalBackfillService(images: ImageService, logger: ILogger<FocalBackfillService>) =
    inherit BackgroundService()

    override _.ExecuteAsync(ct: CancellationToken) =
        task {
            try
                do! Task.Delay(TimeSpan.FromSeconds 15.0, ct)
                let! count = images.BackfillFocalPointsAsync((fun msg -> logger.LogDebug msg), ct)

                if count > 0 then
                    logger.LogInformation("Focal points computed for {Count} image(s).", count)
            with
            | :? OperationCanceledException -> ()
            | ex -> logger.LogError(ex, "Focal points backfill failed")
        }

/// Admin password hashing (ASP.NET Core PasswordHasher, PBKDF2) and lockout rule.
module AdminAuth =
    type AdminMarker() = class end

    let private hasher = PasswordHasher<AdminMarker>()

    let minPasswordLength = 14
    let maxFailures = 5
    let lockoutDuration = TimeSpan.FromMinutes 15.0

    let hash (password: string) = hasher.HashPassword(AdminMarker(), password)

    /// Ok (Some newHash when the stored hash must be upgraded) or Error.
    let verify (storedHash: string) (password: string) =
        match hasher.VerifyHashedPassword(AdminMarker(), storedHash, password) with
        | PasswordVerificationResult.Success -> Ok None
        | PasswordVerificationResult.SuccessRehashNeeded -> Ok(Some(hash password))
        | _ -> Error()

    /// Creates or resets the single admin account (CLI and dev bootstrap only).
    let createOrReset (db: ConnectionFactory) (ct: CancellationToken) (email: string) (password: string) =
        task {
            if String.IsNullOrWhiteSpace email || not (email.Contains '@') then
                return Error "Adresse courriel invalide."
            elif isNull password || password.Length < minPasswordLength then
                return Error(sprintf "Mot de passe trop court (%d caractères minimum)." minPasswordLength)
            else
                let! _ = AdminUsers.upsert db ct email (hash password)
                return Ok()
        }
