namespace ChoukStudio.Data

open System
open System.Threading
open System.Threading.Tasks
open Dapper
open ChoukStudio.Domain

[<CLIMutable>]
type StoryRow =
    { Id: int64
      Numero: int option
      CategoryId: int64
      CategoryCode: string
      SlugFr: string
      SlugEn: string
      TitleFr: string
      TitleEn: string
      BodyFr: string
      BodyEn: string
      Location: string
      SessionDate: DateOnly option
      ClientConsentOn: DateOnly option
      IsPublished: bool
      PublishedAt: DateTimeOffset option
      IsFeatured: bool
      SortOrder: int
      CoverImageId: int64 option
      MetaTitleFr: string option
      MetaTitleEn: string option
      MetaDescriptionFr: string option
      MetaDescriptionEn: string option }

module StoryRow =
    let category (row: StoryRow) =
        SessionCategory.tryParseCode row.CategoryCode |> Option.defaultValue Family

    let slug lang (row: StoryRow) =
        match lang with
        | Fr -> row.SlugFr
        | En -> row.SlugEn

    let title lang (row: StoryRow) =
        match lang with
        | Fr -> row.TitleFr
        | En -> row.TitleEn

    let body lang (row: StoryRow) =
        match lang with
        | Fr -> row.BodyFr
        | En -> row.BodyEn

    let number (row: StoryRow) =
        row.Numero |> Option.bind (fun n -> StoryNumber.create n |> Result.toOption)

    /// Domain view used by the publication rules.
    let toDomain (images: ImageRow list) (row: StoryRow) : Story =
        { Id = row.Id
          Number = number row
          Category = category row
          Slug = { Fr = row.SlugFr; En = row.SlugEn }
          Title = { Fr = row.TitleFr; En = row.TitleEn }
          Body = { Fr = row.BodyFr; En = row.BodyEn }
          Location = row.Location
          SessionDate = row.SessionDate
          ClientConsentOn = row.ClientConsentOn
          IsPublished = row.IsPublished
          IsFeatured = row.IsFeatured
          SortOrder = row.SortOrder
          CoverImageId = row.CoverImageId
          Images = images |> List.map ImageRow.toInfo }

/// Editable fields of a story (admin form).
type StoryInput =
    { CategoryCode: string
      SlugFr: string
      SlugEn: string
      TitleFr: string
      TitleEn: string
      BodyFr: string
      BodyEn: string
      Location: string
      SessionDate: DateOnly option
      ClientConsentOn: DateOnly option
      MetaTitleFr: string option
      MetaTitleEn: string option
      MetaDescriptionFr: string option
      MetaDescriptionEn: string option }

module Stories =
    let private select =
        """
        SELECT s.id, s.numero, s.category_id AS CategoryId, c.code AS CategoryCode,
               s.slug_fr AS SlugFr, s.slug_en AS SlugEn, s.title_fr AS TitleFr, s.title_en AS TitleEn,
               s.body_fr AS BodyFr, s.body_en AS BodyEn, s.location, s.session_date AS SessionDate,
               s.client_consent_on AS ClientConsentOn, s.is_published AS IsPublished,
               s.published_at AS PublishedAt, s.is_featured AS IsFeatured, s.sort_order AS SortOrder,
               s.cover_image_id AS CoverImageId, s.meta_title_fr AS MetaTitleFr, s.meta_title_en AS MetaTitleEn,
               s.meta_description_fr AS MetaDescriptionFr, s.meta_description_en AS MetaDescriptionEn
        FROM story s
        JOIN session_category c ON c.id = s.category_id
        """

    /// Published stories, newest number first; optionally one category.
    let listPublished (db: ConnectionFactory) ct (category: SessionCategory option) =
        match category with
        | None ->
            Sql.query<StoryRow> db ct (select + " WHERE s.is_published = @P ORDER BY s.sort_order, s.numero DESC") {| P = true |}
        | Some c ->
            Sql.query<StoryRow>
                db
                ct
                (select + " WHERE s.is_published = @P AND c.code = @Code ORDER BY s.sort_order, s.numero DESC")
                {| P = true; Code = SessionCategory.code c |}

    let listFeatured (db: ConnectionFactory) ct =
        Sql.query<StoryRow>
            db
            ct
            (select + " WHERE s.is_published = @P AND s.is_featured = @P ORDER BY s.sort_order, s.numero DESC")
            {| P = true |}

    /// The `count` most recently published stories (home page "Recent sessions").
    let listLatest (db: ConnectionFactory) ct (count: int) =
        Sql.query<StoryRow>
            db
            ct
            (select + " WHERE s.is_published = @P ORDER BY s.published_at DESC, s.numero DESC LIMIT @N")
            {| P = true; N = count |}

    let listAll (db: ConnectionFactory) ct =
        Sql.query<StoryRow> db ct (select + " ORDER BY s.sort_order, s.id DESC") null

    let get (db: ConnectionFactory) ct (id: int64) =
        Sql.tryFirst<StoryRow> db ct (select + " WHERE s.id = @Id") {| Id = id |}

    /// Published story by its slug in the given language (any category: the caller
    /// redirects with 301 when the category in the URL is outdated).
    let findPublishedBySlug (db: ConnectionFactory) ct (lang: Lang) (slug: string) =
        let column =
            match lang with
            | Fr -> "s.slug_fr"
            | En -> "s.slug_en"

        Sql.tryFirst<StoryRow>
            db
            ct
            (select + sprintf " WHERE %s = @Slug AND s.is_published = @P" column)
            {| Slug = slug; P = true |}

    /// Previous / next published story by number ("← N° 06 / N° 08 →").
    let neighbours (db: ConnectionFactory) (ct: CancellationToken) (numero: int) =
        task {
            let! previous =
                Sql.tryFirst<StoryRow>
                    db
                    ct
                    (select + " WHERE s.is_published = @P AND s.numero < @N ORDER BY s.numero DESC LIMIT 1")
                    {| P = true; N = numero |}

            let! next =
                Sql.tryFirst<StoryRow>
                    db
                    ct
                    (select + " WHERE s.is_published = @P AND s.numero > @N ORDER BY s.numero LIMIT 1")
                    {| P = true; N = numero |}

            return previous, next
        }

    let slugExists (db: ConnectionFactory) ct (lang: Lang) (slug: string) (exceptId: int64) =
        task {
            let column =
                match lang with
                | Fr -> "slug_fr"
                | En -> "slug_en"

            let! count =
                Sql.scalar<int64> db ct (sprintf "SELECT COUNT(*) FROM story WHERE %s = @Slug AND id <> @Id" column) {| Slug = slug; Id = exceptId |}

            return count > 0L
        }

    let private inputParams (input: StoryInput) =
        {| Code = input.CategoryCode
           SlugFr = input.SlugFr
           SlugEn = input.SlugEn
           TitleFr = input.TitleFr
           TitleEn = input.TitleEn
           BodyFr = input.BodyFr
           BodyEn = input.BodyEn
           Location = input.Location
           SessionDate = input.SessionDate
           ConsentOn = input.ClientConsentOn
           MetaTitleFr = input.MetaTitleFr
           MetaTitleEn = input.MetaTitleEn
           MetaDescriptionFr = input.MetaDescriptionFr
           MetaDescriptionEn = input.MetaDescriptionEn
           Now = DateTimeOffset.UtcNow |}

    let create (db: ConnectionFactory) ct (input: StoryInput) =
        Sql.scalar<int64>
            db
            ct
            """
            INSERT INTO story (category_id, slug_fr, slug_en, title_fr, title_en, body_fr, body_en, location,
                               session_date, client_consent_on, meta_title_fr, meta_title_en,
                               meta_description_fr, meta_description_en, sort_order, created_at, updated_at)
            VALUES ((SELECT id FROM session_category WHERE code = @Code), @SlugFr, @SlugEn, @TitleFr, @TitleEn,
                    @BodyFr, @BodyEn, @Location, @SessionDate, @ConsentOn, @MetaTitleFr, @MetaTitleEn,
                    @MetaDescriptionFr, @MetaDescriptionEn,
                    COALESCE((SELECT MIN(sort_order) - 1 FROM story), 0), @Now, @Now)
            RETURNING id
            """
            (inputParams input)

    let update (db: ConnectionFactory) ct (id: int64) (input: StoryInput) =
        Sql.execute
            db
            ct
            """
            UPDATE story SET category_id = (SELECT id FROM session_category WHERE code = @Code),
                   slug_fr = @SlugFr, slug_en = @SlugEn, title_fr = @TitleFr, title_en = @TitleEn,
                   body_fr = @BodyFr, body_en = @BodyEn, location = @Location, session_date = @SessionDate,
                   client_consent_on = @ConsentOn, meta_title_fr = @MetaTitleFr, meta_title_en = @MetaTitleEn,
                   meta_description_fr = @MetaDescriptionFr, meta_description_en = @MetaDescriptionEn,
                   updated_at = @Now
            WHERE id = @Id
            """
            {| (inputParams input) with Id = id |}

    let setCover (db: ConnectionFactory) ct (storyId: int64) (imageId: int64 option) =
        Sql.execute
            db
            ct
            "UPDATE story SET cover_image_id = @ImageId, updated_at = @Now WHERE id = @Id"
            {| Id = storyId; ImageId = imageId; Now = DateTimeOffset.UtcNow |}

    let setFeatured (db: ConnectionFactory) ct (id: int64) (featured: bool) =
        Sql.execute db ct "UPDATE story SET is_featured = @F, updated_at = @Now WHERE id = @Id" {| Id = id; F = featured; Now = DateTimeOffset.UtcNow |}

    /// Publishes a story. On FIRST publication the next global number is taken from
    /// the counter in the same transaction (portable SQL: UPDATE then SELECT); it is
    /// never changed nor reused afterwards (architecture §4.3).
    let publish (db: ConnectionFactory) (ct: CancellationToken) (id: int64) =
        task {
            use! connection = db.OpenAsync ct
            use tx = connection.BeginTransaction()

            let! current =
                connection.ExecuteScalarAsync<obj>(
                    CommandDefinition("SELECT numero FROM story WHERE id = @Id", {| Id = id |}, tx, cancellationToken = ct)
                )

            let hasNumber = not (isNull current || current = box DBNull.Value)

            if not hasNumber then
                let! _ =
                    connection.ExecuteAsync(
                        CommandDefinition(
                            "UPDATE counter SET value = value + 1 WHERE name = 'story_numero'",
                            null,
                            tx,
                            cancellationToken = ct
                        )
                    )

                let! value =
                    connection.ExecuteScalarAsync<int>(
                        CommandDefinition("SELECT value FROM counter WHERE name = 'story_numero'", null, tx, cancellationToken = ct)
                    )

                let! _ =
                    connection.ExecuteAsync(
                        CommandDefinition("UPDATE story SET numero = @N WHERE id = @Id", {| N = value; Id = id |}, tx, cancellationToken = ct)
                    )

                ()

            let! _ =
                connection.ExecuteAsync(
                    CommandDefinition(
                        "UPDATE story SET is_published = @P, published_at = COALESCE(published_at, @Now), updated_at = @Now WHERE id = @Id",
                        {| P = true; Now = DateTimeOffset.UtcNow; Id = id |},
                        tx,
                        cancellationToken = ct
                    )
                )

            tx.Commit()
        }

    let unpublish (db: ConnectionFactory) ct (id: int64) =
        Sql.execute
            db
            ct
            "UPDATE story SET is_published = @P, is_featured = @P, updated_at = @Now WHERE id = @Id"
            {| P = false; Now = DateTimeOffset.UtcNow; Id = id |}

    /// Only stories that never received a number can be deleted (a published
    /// number is never reused: such stories are unpublished instead).
    let deleteIfNeverPublished (db: ConnectionFactory) (ct: CancellationToken) (id: int64) =
        task {
            let! count = Sql.execute db ct "DELETE FROM story WHERE id = @Id AND numero IS NULL" {| Id = id |}
            return count > 0
        }

    /// Moves a story one step up (-1) or down (+1) in the manual order.
    let move (db: ConnectionFactory) (ct: CancellationToken) (id: int64) (direction: int) =
        task {
            let! all = listAll db ct
            let arr = Array.ofList all

            match arr |> Array.tryFindIndex (fun s -> s.Id = id) with
            | Some index when index + direction >= 0 && index + direction < arr.Length ->
                let target = index + direction
                let tmp = arr[index]
                arr[index] <- arr[target]
                arr[target] <- tmp
                use! connection = db.OpenAsync ct
                use tx = connection.BeginTransaction()

                for i in 0 .. arr.Length - 1 do
                    let! _ =
                        connection.ExecuteAsync(
                            CommandDefinition("UPDATE story SET sort_order = @O WHERE id = @Id", {| O = i; Id = arr[i].Id |}, tx, cancellationToken = ct)
                        )

                    ()

                tx.Commit()
            | _ -> ()
        }

    /// Used by the demo seed removal only: resets the counter to the highest remaining number.
    let resetCounterToMax (db: ConnectionFactory) ct =
        Sql.execute db ct "UPDATE counter SET value = COALESCE((SELECT MAX(numero) FROM story), 0) WHERE name = 'story_numero'" null

    let forceDelete (db: ConnectionFactory) ct (id: int64) =
        Sql.execute db ct "DELETE FROM story WHERE id = @Id" {| Id = id |}
