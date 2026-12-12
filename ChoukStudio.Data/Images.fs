namespace ChoukStudio.Data

open System
open System.Threading
open System.Threading.Tasks
open ChoukStudio.Domain

[<CLIMutable>]
type ImageRow =
    { Id: int64
      StoryId: int64 option
      StorageKey: string
      Width: int
      Height: int
      DominantColor: string
      BlurDataUri: string option
      VariantWidths: string
      AltFr: string
      AltEn: string
      IsBlackWhite: bool
      SortOrder: int
      /// AVIF files exist for every variant width (migration 0002).
      HasAvif: bool
      /// "x,y,s,score;..." normalized focal points, strongest first (migration 0003).
      /// None = not computed yet, Some "" = computed, nothing salient found.
      FocalPoints: string option }

module ImageRow =
    let variants (row: ImageRow) =
        row.VariantWidths.Split(',', StringSplitOptions.RemoveEmptyEntries)
        |> Array.choose (fun s ->
            match Int32.TryParse s with
            | true, v -> Some v
            | _ -> None)
        |> List.ofArray

    let toInfo (row: ImageRow) : ImageInfo =
        { Id = row.Id
          StorageKey = row.StorageKey
          Width = row.Width
          Height = row.Height
          DominantColor = row.DominantColor.Trim()
          Alt = { Fr = row.AltFr; En = row.AltEn }
          SortOrder = row.SortOrder }

    let isLandscape (row: ImageRow) = row.Width > row.Height

type NewImage =
    { StoryId: int64 option
      StorageKey: string
      Width: int
      Height: int
      DominantColor: string
      BlurDataUri: string option
      VariantWidths: int list
      AltFr: string
      AltEn: string
      IsBlackWhite: bool
      HasAvif: bool }

module Images =
    let private columns =
        """id, story_id AS StoryId, storage_key AS StorageKey, width, height,
           dominant_color AS DominantColor, blur_data_uri AS BlurDataUri,
           variant_widths AS VariantWidths, alt_fr AS AltFr, alt_en AS AltEn,
           is_black_white AS IsBlackWhite, sort_order AS SortOrder, has_avif AS HasAvif,
           focal_points AS FocalPoints"""

    let insert (db: ConnectionFactory) ct (image: NewImage) =
        Sql.scalar<int64>
            db
            ct
            """
            INSERT INTO image (story_id, storage_key, width, height, dominant_color, blur_data_uri,
                               variant_widths, alt_fr, alt_en, is_black_white, has_avif, sort_order)
            VALUES (@StoryId, @StorageKey, @Width, @Height, @DominantColor, @BlurDataUri,
                    @VariantWidths, @AltFr, @AltEn, @IsBlackWhite, @HasAvif,
                    COALESCE((SELECT MAX(sort_order) + 1 FROM image
                              WHERE (story_id = @StoryId) OR (story_id IS NULL AND @StoryId IS NULL)), 0))
            RETURNING id
            """
            {| StoryId = image.StoryId
               StorageKey = image.StorageKey
               Width = image.Width
               Height = image.Height
               DominantColor = image.DominantColor
               BlurDataUri = image.BlurDataUri
               VariantWidths = image.VariantWidths |> List.map string |> String.concat ","
               AltFr = image.AltFr
               AltEn = image.AltEn
               IsBlackWhite = image.IsBlackWhite
               HasAvif = image.HasAvif |}

    let get (db: ConnectionFactory) ct (id: int64) =
        Sql.tryFirst<ImageRow> db ct (sprintf "SELECT %s FROM image WHERE id = @Id" columns) {| Id = id |}

    let byIds (db: ConnectionFactory) ct (ids: int64 list) =
        task {
            if List.isEmpty ids then
                return []
            else
                // Npgsql binds arrays natively (= ANY), SQLite needs Dapper's IN-list expansion.
                let filter =
                    match db.Provider with
                    | Postgres -> "id = ANY(@Ids)"
                    | Sqlite -> "id IN @Ids"

                return! Sql.query<ImageRow> db ct (sprintf "SELECT %s FROM image WHERE %s" columns filter) {| Ids = Array.ofList ids |}
        }

    let forStory (db: ConnectionFactory) ct (storyId: int64) =
        Sql.query<ImageRow>
            db
            ct
            (sprintf "SELECT %s FROM image WHERE story_id = @StoryId ORDER BY sort_order, id" columns)
            {| StoryId = storyId |}

    let updateText (db: ConnectionFactory) ct (id: int64) (altFr: string) (altEn: string) (isBlackWhite: bool) =
        Sql.execute
            db
            ct
            "UPDATE image SET alt_fr = @AltFr, alt_en = @AltEn, is_black_white = @Bw WHERE id = @Id"
            {| Id = id; AltFr = altFr; AltEn = altEn; Bw = isBlackWhite |}

    /// Images imported before AVIF existed (backfill-avif command).
    let withoutAvif (db: ConnectionFactory) ct =
        Sql.query<ImageRow> db ct (sprintf "SELECT %s FROM image WHERE has_avif = @F ORDER BY id" columns) {| F = false |}

    /// Photos of published stories, for the home mosaic (most recent sessions first).
    let forHomeMosaic (db: ConnectionFactory) ct (limit: int) =
        Sql.query<ImageRow>
            db
            ct
            (sprintf
                """SELECT %s FROM image
                   WHERE story_id IN (SELECT id FROM story WHERE is_published = @P)
                   ORDER BY id DESC LIMIT @N"""
                columns)
            {| P = true; N = limit |}

    /// Images whose focal points were never computed (FocalBackfillService).
    let withoutFocalPoints (db: ConnectionFactory) ct =
        Sql.query<ImageRow> db ct (sprintf "SELECT %s FROM image WHERE focal_points IS NULL ORDER BY id" columns) null

    /// Forgets every focal point, so the next backfill recomputes them all
    /// (after a change to the saliency algorithm: CLI "recompute-focal").
    let clearFocalPoints (db: ConnectionFactory) ct =
        Sql.execute db ct "UPDATE image SET focal_points = NULL" null

    let setFocalPoints (db: ConnectionFactory) ct (id: int64) (points: string) =
        Sql.execute db ct "UPDATE image SET focal_points = @F WHERE id = @Id" {| Id = id; F = points |}

    let markAvif (db: ConnectionFactory) ct (id: int64) =
        Sql.execute db ct "UPDATE image SET has_avif = @T WHERE id = @Id" {| Id = id; T = true |}

    let delete (db: ConnectionFactory) ct (id: int64) =
        Sql.execute db ct "DELETE FROM image WHERE id = @Id" {| Id = id |}

    /// Swaps the sort order with the previous (-1) or next (+1) image of the same story.
    let move (db: ConnectionFactory) (ct: CancellationToken) (id: int64) (direction: int) =
        task {
            match! get db ct id with
            | None -> return ()
            | Some image ->
                let! siblings =
                    match image.StoryId with
                    | Some sid -> Sql.query<ImageRow> db ct (sprintf "SELECT %s FROM image WHERE story_id = @S ORDER BY sort_order, id" columns) {| S = sid |}
                    | None -> Task.FromResult []

                let arr = Array.ofList siblings
                let index = arr |> Array.findIndex (fun r -> r.Id = id)
                let target = index + direction

                if target >= 0 && target < arr.Length then
                    let ordered = arr |> Array.copy
                    let tmp = ordered[index]
                    ordered[index] <- ordered[target]
                    ordered[target] <- tmp
                    use! connection = db.OpenAsync ct
                    use tx = connection.BeginTransaction()

                    for i in 0 .. ordered.Length - 1 do
                        let! _ =
                            Dapper.SqlMapper.ExecuteAsync(
                                connection,
                                Dapper.CommandDefinition(
                                    "UPDATE image SET sort_order = @O WHERE id = @Id",
                                    {| O = i; Id = ordered[i].Id |},
                                    tx,
                                    cancellationToken = ct
                                )
                            )

                        ()

                    tx.Commit()
        }
