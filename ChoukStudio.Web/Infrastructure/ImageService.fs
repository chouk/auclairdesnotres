namespace ChoukStudio.Web.Infrastructure

open System
open System.IO
open System.Threading
open System.Threading.Tasks
open Microsoft.Extensions.Logging
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web.Settings

/// Upload pipeline (architecture §7.2, steps 2 to 9). One image at a time
/// (SemaphoreSlim(1)) to fit in the memory of a small host.
type ImageService(settings: AppSettings, store: IImageStore, db: ConnectionFactory, logger: ILogger<ImageService>) =
    let gate = new SemaphoreSlim(1, 1)

    let originalPath (guid: string) =
        Path.Combine(settings.Storage.OriginalsFolder, guid + ".jpg")

    let variantKey (storageKey: string) (width: int) (ext: string) = sprintf "%s/%d%s" storageKey width ext

    let contentType ext =
        match ext with
        | ".avif" -> "image/avif"
        | ".webp" -> "image/webp"
        | _ -> "image/jpeg"

    member _.MaxUploadBytes = settings.Storage.MaxUploadBytes

    /// Processes a file already copied to a temporary path (the caller deletes it).
    /// Returns the new image id, or an error key ("unsupported_format", "image_too_large", "too_big").
    member _.ImportAsync
        (tempPath: string, storyId: int64 option, altFr: string, altEn: string, keyPrefix: string, ct: CancellationToken)
        : Task<Result<int64, string>> =
        task {
            let info = FileInfo tempPath

            if info.Length > settings.Storage.MaxUploadBytes then
                return Error "too_big"
            else
                match ImageProcessing.probe tempPath with
                | Error e -> return Error e
                | Ok _ ->
                    do! gate.WaitAsync ct

                    try
                        let guid = keyPrefix + Guid.NewGuid().ToString "N"
                        let storageKey = "img/" + guid
                        Directory.CreateDirectory settings.Storage.OriginalsFolder |> ignore
                        let master = originalPath guid
                        ImageProcessing.writeMaster tempPath master
                        let processed = ImageProcessing.buildVariants master

                        for (width, ext, bytes) in processed.Files do
                            use stream = new MemoryStream(bytes)
                            do! store.SaveAsync(variantKey storageKey width ext, stream, contentType ext, ct)

                        let! id =
                            Images.insert
                                db
                                ct
                                { StoryId = storyId
                                  StorageKey = storageKey
                                  Width = processed.Width
                                  Height = processed.Height
                                  DominantColor = processed.DominantColor
                                  BlurDataUri = Some processed.BlurDataUri
                                  VariantWidths = processed.Variants
                                  AltFr = altFr
                                  AltEn = altEn
                                  IsBlackWhite = processed.IsBlackWhite
                                  HasAvif = true }

                        // Where the eye goes (home mosaic crops and detail squares).
                        let! _ = Images.setFocalPoints db ct id (ImageProcessing.focalPoints master)

                        logger.LogInformation(
                            "Image {Id} imported ({Width}x{Height}, {Count} variants)",
                            id,
                            processed.Width,
                            processed.Height,
                            processed.Variants.Length
                        )

                        return Ok id
                    finally
                        gate.Release() |> ignore
        }

    /// Removes the public variants, the private master and the database row.
    member _.DeleteAsync(image: ImageRow, ct: CancellationToken) =
        task {
            for width in ImageRow.variants image do
                for ext in [ ".avif"; ".webp"; ".jpg" ] do
                    do! store.DeleteAsync(variantKey image.StorageKey width ext, ct)

            let guid = image.StorageKey.Substring(image.StorageKey.LastIndexOf('/') + 1)
            let master = originalPath guid

            if File.Exists master then
                File.Delete master

            let! _ = Images.delete db ct image.Id
            ()
        }

    /// Adds the AVIF variants of images imported before AVIF existed, from their private
    /// master (CLI "backfill-avif"; safe to run again: done rows are skipped).
    /// Returns (converted, skipped because the master is missing).
    member _.BackfillAvifAsync(log: string -> unit, ct: CancellationToken) =
        task {
            let! rows = Images.withoutAvif db ct
            let mutable converted = 0
            let mutable skipped = 0

            for row in rows do
                let guid = row.StorageKey.Substring(row.StorageKey.LastIndexOf('/') + 1)
                let master = originalPath guid

                if File.Exists master then
                    do! gate.WaitAsync ct

                    try
                        for (width, bytes) in ImageProcessing.buildAvifVariants master (ImageRow.variants row) do
                            use stream = new MemoryStream(bytes)
                            do! store.SaveAsync(variantKey row.StorageKey width ".avif", stream, "image/avif", ct)

                        let! _ = Images.markAvif db ct row.Id
                        converted <- converted + 1
                        log (sprintf "AVIF ajouté : image %d (%s)" row.Id row.StorageKey)
                    finally
                        gate.Release() |> ignore
                else
                    skipped <- skipped + 1
                    log (sprintf "Original introuvable, image %d ignorée (%s)" row.Id master)

            return converted, skipped
        }

    /// Computes the focal points of images imported before migration 0003, from their
    /// private master (FocalBackfillService at startup; safe to run again). A missing
    /// master stores "" so the row is not retried: the mosaic then centres that photo.
    member _.BackfillFocalPointsAsync(log: string -> unit, ct: CancellationToken) =
        task {
            let! rows = Images.withoutFocalPoints db ct
            let mutable computed = 0

            for row in rows do
                let guid = row.StorageKey.Substring(row.StorageKey.LastIndexOf('/') + 1)
                let master = originalPath guid
                do! gate.WaitAsync ct

                try
                    let points = if File.Exists master then ImageProcessing.focalPoints master else ""
                    let! _ = Images.setFocalPoints db ct row.Id points
                    computed <- computed + 1
                    log (sprintf "Points d'intérêt : image %d -> %s" row.Id (if points = "" then "(aucun)" else points))
                finally
                    gate.Release() |> ignore

            return computed
        }

    /// Public URL of one variant (used by the views through Components.picture).
    member _.Url(storageKey: string, width: int, ext: string) = store.PublicUrl(variantKey storageKey width ext)
