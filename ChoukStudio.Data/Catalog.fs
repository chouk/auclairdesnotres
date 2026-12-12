namespace ChoukStudio.Data

open System
open System.Threading
open ChoukStudio.Domain

// Testimonials, "from" prices, admin users and site settings.

[<CLIMutable>]
type TestimonialRow =
    { Id: int64
      AuthorName: string
      CategoryCode: string option
      QuoteFr: string
      QuoteEn: string
      PhotoImageId: int64 option
      ClientConsentOn: DateOnly option
      IsPublished: bool
      SortOrder: int }

type TestimonialInput =
    { AuthorName: string
      CategoryCode: string option
      QuoteFr: string
      QuoteEn: string
      ClientConsentOn: DateOnly option
      IsPublished: bool
      SortOrder: int }

module Testimonials =
    let private select =
        """
        SELECT t.id, t.author_name AS AuthorName, c.code AS CategoryCode, t.quote_fr AS QuoteFr,
               t.quote_en AS QuoteEn, t.photo_image_id AS PhotoImageId, t.client_consent_on AS ClientConsentOn,
               t.is_published AS IsPublished, t.sort_order AS SortOrder
        FROM testimonial t
        LEFT JOIN session_category c ON c.id = t.category_id
        """

    /// Published testimonials (consent date required); a category also shows the general ones.
    let listPublished (db: ConnectionFactory) ct (category: SessionCategory option) =
        match category with
        | None ->
            Sql.query<TestimonialRow>
                db
                ct
                (select + " WHERE t.is_published = @P AND t.client_consent_on IS NOT NULL ORDER BY t.sort_order, t.id")
                {| P = true |}
        | Some c ->
            Sql.query<TestimonialRow>
                db
                ct
                (select
                 + " WHERE t.is_published = @P AND t.client_consent_on IS NOT NULL AND (c.code = @Code OR t.category_id IS NULL) ORDER BY t.sort_order, t.id")
                {| P = true; Code = SessionCategory.code c |}

    let listAll (db: ConnectionFactory) ct =
        Sql.query<TestimonialRow> db ct (select + " ORDER BY t.sort_order, t.id") null

    let get (db: ConnectionFactory) ct (id: int64) =
        Sql.tryFirst<TestimonialRow> db ct (select + " WHERE t.id = @Id") {| Id = id |}

    let private ps (input: TestimonialInput) =
        {| Author = input.AuthorName
           Code = input.CategoryCode
           QuoteFr = input.QuoteFr
           QuoteEn = input.QuoteEn
           ConsentOn = input.ClientConsentOn
           P = input.IsPublished
           O = input.SortOrder |}

    let create (db: ConnectionFactory) ct (input: TestimonialInput) =
        Sql.scalar<int64>
            db
            ct
            """
            INSERT INTO testimonial (author_name, category_id, quote_fr, quote_en, client_consent_on, is_published, sort_order)
            VALUES (@Author, (SELECT id FROM session_category WHERE code = @Code), @QuoteFr, @QuoteEn, @ConsentOn, @P, @O)
            RETURNING id
            """
            (ps input)

    let update (db: ConnectionFactory) ct (id: int64) (input: TestimonialInput) =
        Sql.execute
            db
            ct
            """
            UPDATE testimonial SET author_name = @Author, category_id = (SELECT id FROM session_category WHERE code = @Code),
                   quote_fr = @QuoteFr, quote_en = @QuoteEn, client_consent_on = @ConsentOn, is_published = @P, sort_order = @O
            WHERE id = @Id
            """
            {| (ps input) with Id = id |}

    let setPhoto (db: ConnectionFactory) ct (id: int64) (imageId: int64 option) =
        Sql.execute db ct "UPDATE testimonial SET photo_image_id = @I WHERE id = @Id" {| Id = id; I = imageId |}

    let delete (db: ConnectionFactory) ct (id: int64) =
        Sql.execute db ct "DELETE FROM testimonial WHERE id = @Id" {| Id = id |}

[<CLIMutable>]
type PriceRow =
    { CategoryId: int64
      CategoryCode: string
      NameFr: string
      NameEn: string
      PriceFromCents: int option
      Currency: string option
      DurationMinutes: int option
      ImageCount: int option
      DeliveryDays: int option
      InclusionsFr: string option
      InclusionsEn: string option
      IsActive: bool option }

module PriceRow =
    let category (row: PriceRow) =
        SessionCategory.tryParseCode row.CategoryCode |> Option.defaultValue Family

    let inclusions lang (row: PriceRow) =
        let text =
            match lang with
            | Fr -> row.InclusionsFr
            | En -> row.InclusionsEn

        (defaultArg text "").Split('\n', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
        |> List.ofArray

type PriceInput =
    { CategoryCode: string
      PriceFromCents: int
      DurationMinutes: int option
      ImageCount: int option
      DeliveryDays: int option
      InclusionsFr: string
      InclusionsEn: string
      IsActive: bool }

module Prices =
    /// One row per category (LEFT JOIN: categories without price yet are listed too).
    let listAll (db: ConnectionFactory) ct =
        Sql.query<PriceRow>
            db
            ct
            """
            SELECT c.id AS CategoryId, c.code AS CategoryCode, c.name_fr AS NameFr, c.name_en AS NameEn,
                   p.price_from_cents AS PriceFromCents, p.currency, p.duration_minutes AS DurationMinutes,
                   p.image_count AS ImageCount, p.delivery_days AS DeliveryDays, p.inclusions_fr AS InclusionsFr,
                   p.inclusions_en AS InclusionsEn, p.is_active AS IsActive
            FROM session_category c
            LEFT JOIN price_package p ON p.category_id = c.id
            ORDER BY c.sort_order
            """
            null

    let listActive (db: ConnectionFactory) (ct: CancellationToken) =
        task {
            let! rows = listAll db ct
            return rows |> List.filter (fun r -> r.PriceFromCents.IsSome && r.IsActive = Some true)
        }

    /// Portable upsert (ON CONFLICT works on PostgreSQL and SQLite).
    let upsert (db: ConnectionFactory) ct (input: PriceInput) =
        Sql.execute
            db
            ct
            """
            INSERT INTO price_package (category_id, price_from_cents, currency, duration_minutes, image_count,
                                       delivery_days, inclusions_fr, inclusions_en, is_active, updated_at)
            VALUES ((SELECT id FROM session_category WHERE code = @Code), @Cents, 'CAD', @Duration, @Images,
                    @Days, @InclFr, @InclEn, @Active, @Now)
            ON CONFLICT (category_id) DO UPDATE SET
                price_from_cents = excluded.price_from_cents, duration_minutes = excluded.duration_minutes,
                image_count = excluded.image_count, delivery_days = excluded.delivery_days,
                inclusions_fr = excluded.inclusions_fr, inclusions_en = excluded.inclusions_en,
                is_active = excluded.is_active, updated_at = excluded.updated_at
            """
            {| Code = input.CategoryCode
               Cents = input.PriceFromCents
               Duration = input.DurationMinutes
               Images = input.ImageCount
               Days = input.DeliveryDays
               InclFr = input.InclusionsFr
               InclEn = input.InclusionsEn
               Active = input.IsActive
               Now = DateTimeOffset.UtcNow |}

[<CLIMutable>]
type AdminUserRow =
    { Id: int64
      Email: string
      PasswordHash: string
      FailedLoginCount: int
      LockoutUntil: DateTimeOffset option
      LastLoginAt: DateTimeOffset option }

module AdminUsers =
    let private columns =
        "id, email, password_hash AS PasswordHash, failed_login_count AS FailedLoginCount, lockout_until AS LockoutUntil, last_login_at AS LastLoginAt"

    let normalizeEmail (email: string) =
        if isNull email then "" else email.Trim().ToLowerInvariant()

    let findByEmail (db: ConnectionFactory) ct (email: string) =
        Sql.tryFirst<AdminUserRow> db ct (sprintf "SELECT %s FROM admin_user WHERE email = @E" columns) {| E = normalizeEmail email |}

    let count (db: ConnectionFactory) ct =
        Sql.scalar<int64> db ct "SELECT COUNT(*) FROM admin_user" null

    /// Creates the account or replaces its password (CLI only, never from the web).
    let upsert (db: ConnectionFactory) ct (email: string) (passwordHash: string) =
        Sql.execute
            db
            ct
            """
            INSERT INTO admin_user (email, password_hash, failed_login_count) VALUES (@E, @H, 0)
            ON CONFLICT (email) DO UPDATE SET password_hash = excluded.password_hash,
                failed_login_count = 0, lockout_until = NULL
            """
            {| E = normalizeEmail email; H = passwordHash |}

    let recordFailure (db: ConnectionFactory) ct (id: int64) (failedCount: int) (lockoutUntil: DateTimeOffset option) =
        Sql.execute
            db
            ct
            "UPDATE admin_user SET failed_login_count = @C, lockout_until = @L WHERE id = @Id"
            {| Id = id; C = failedCount; L = lockoutUntil |}

    let recordSuccess (db: ConnectionFactory) ct (id: int64) (now: DateTimeOffset) (newHash: string option) =
        Sql.execute
            db
            ct
            "UPDATE admin_user SET failed_login_count = 0, lockout_until = NULL, last_login_at = @Now, password_hash = COALESCE(@H, password_hash) WHERE id = @Id"
            {| Id = id; Now = now; H = newHash |}

[<CLIMutable>]
type SettingRow = { Key: string; Value: string }

module SiteSettings =
    // Keys of the site image slots (image ids stored as text).
    let heroLeft = "image.hero_left"
    let heroRight = "image.hero_right"
    let aboutPortrait = "image.about_portrait"
    let menuPhoto = "image.menu_photo"
    let finalBanner = "image.final_banner"
    /// Home "How it works" cards, one photo per step (1 to 4).
    let processStep (n: int) = sprintf "image.process_%d" n
    let processSteps = [ for n in 1..4 -> processStep n ]
    let pricesProvisional = "prices_provisional"
    let demoStoryIds = "demo_story_ids"

    let getAll (db: ConnectionFactory) (ct: CancellationToken) =
        task {
            let! rows = Sql.query<SettingRow> db ct "SELECT key, value FROM site_setting" null
            return rows |> List.map (fun r -> r.Key, r.Value) |> Map.ofList
        }

    let set (db: ConnectionFactory) ct (key: string) (value: string) =
        Sql.execute
            db
            ct
            "INSERT INTO site_setting (key, value) VALUES (@K, @V) ON CONFLICT (key) DO UPDATE SET value = excluded.value"
            {| K = key; V = value |}

    let remove (db: ConnectionFactory) ct (key: string) =
        Sql.execute db ct "DELETE FROM site_setting WHERE key = @K" {| K = key |}

    let tryInt64 (key: string) (settings: Map<string, string>) =
        settings
        |> Map.tryFind key
        |> Option.bind (fun v ->
            match Int64.TryParse v with
            | true, n -> Some n
            | _ -> None)
