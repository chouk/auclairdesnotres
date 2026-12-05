module ChoukStudio.Tests.ImageTests

open System
open System.IO
open Expecto
open ChoukStudio.Web.Infrastructure

[<Tests>]
let tests =
    testList "Image pipeline (NetVips)" [
        test "real format is detected from bytes; fakes are rejected" {
            ImageProcessing.configure ()
            let fake = Path.Combine(Path.GetTempPath(), sprintf "fake-%s.jpg" (Guid.NewGuid().ToString "N"))
            File.WriteAllText(fake, "<svg xmlns='http://www.w3.org/2000/svg'/>")

            try
                Expect.equal (ImageProcessing.probe fake) (Error "unsupported_format") "svg renamed .jpg"
            finally
                File.Delete fake
        }

        test "master + AVIF/WebP/JPEG variants without upscaling, dominant colour, no metadata" {
            ImageProcessing.configure ()
            let dir = Path.Combine(Path.GetTempPath(), sprintf "chouk-img-%s" (Guid.NewGuid().ToString "N"))
            Directory.CreateDirectory dir |> ignore

            try
                let source = Path.Combine(dir, "source.jpg")
                File.WriteAllBytes(source, ImageProcessing.placeholderJpeg 1300 1625 [| 47.0; 61.0; 51.0 |] "TEST")
                Expect.equal (ImageProcessing.probe source |> Result.map (fun p -> p.Format, p.Width)) (Ok("JPEG", 1300)) "probe"
                let master = Path.Combine(dir, "master.jpg")
                ImageProcessing.writeMaster source master
                let result = ImageProcessing.buildVariants master
                Expect.equal result.Variants [ 480; 800; 1200 ] "no upscaling beyond 1300 px"
                Expect.equal result.Files.Length 9 "AVIF + WebP + JPEG per width"
                Expect.isTrue (result.Files |> List.forall (fun (_, ext, bytes) -> bytes.Length > 0 && List.contains ext [ ".avif"; ".webp"; ".jpg" ])) "files"
                // AVIF really is AVIF (ISO BMFF "ftypavif" brand), without metadata.
                let _, _, avif = result.Files |> List.find (fun (w, ext, _) -> w = 800 && ext = ".avif")
                Expect.equal (Text.Encoding.ASCII.GetString(avif, 4, 8)) "ftypavif" "AVIF brand"
                use decoded = NetVips.Image.NewFromBuffer avif
                Expect.equal decoded.Width 800 "AVIF width"
                Expect.isFalse (decoded.Contains "exif-data") "AVIF without EXIF"
                Expect.equal (ImageProcessing.buildAvifVariants master [ 480 ] |> List.map fst) [ 480 ] "backfill variants"
                Expect.stringStarts result.BlurDataUri "data:image/webp;base64," "blur placeholder"
                Expect.isTrue (result.DominantColor.Length = 7 && result.DominantColor.StartsWith "#") "dominant colour"
                use check = NetVips.Image.NewFromFile master
                Expect.isFalse (check.Contains "exif-data") "EXIF stripped"
            finally
                Directory.Delete(dir, true)
        }
    ]
