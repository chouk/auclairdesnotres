module ChoukStudio.Tests.ImageTests

open System
open System.IO
open Expecto
open ChoukStudio.Web.Infrastructure

[<Tests>]
let tests =
    testList "Image pipeline (NetVips)" [
        test "focal points: the salient spot wins, details are spread out, round trip" {
            // Flat grey 100x80 with a busy red square around (70, 20): primary and first detail land on it.
            let w, h = 100, 80
            let lab = Array.zeroCreate<float32> (w * h * 3)
            let rgb = Array.create (w * h * 3) 128uy

            for y in 0 .. h - 1 do
                for x in 0 .. w - 1 do
                    let i = y * w + x
                    lab[3 * i] <- 50.0f

                    if abs (x - 70) < 7 && abs (y - 20) < 7 then
                        lab[3 * i] <- if (x + y) % 2 = 0 then 40.0f else 70.0f
                        lab[3 * i + 1] <- 60.0f
                        lab[3 * i + 2] <- 40.0f

            let sal = ImageProcessing.Saliency.map w h lab rgb
            let points = ImageProcessing.Saliency.focalPoints w h sal 5
            Expect.isNonEmpty points "found something"
            let first = points.Head
            Expect.isLessThan (abs (first.X - 0.70)) 0.2 "primary x"
            Expect.isLessThan (abs (first.Y - 0.25)) 0.25 "primary y"
            let detail = points.[1]
            Expect.isLessThan (abs (detail.X - 0.70)) 0.08 "detail x"
            Expect.isLessThan (abs (detail.Y - 0.25)) 0.1 "detail y"
            let text = ImageProcessing.Saliency.serialize points
            let parsed = ChoukStudio.Web.Views.ViewModel.Pic.parseFocal text
            Expect.equal parsed.Length points.Length "round trip"
            Expect.isEmpty (ChoukStudio.Web.Views.ViewModel.Pic.parseFocal "x;1,2,3;0.5,0.5,0.2,1.7") "malformed or out of range entries are skipped"
        }

        test "focal points: a sharp subject beats a larger colourful bokeh" {
            // Left: a big smooth orange blob (out of focus). Right: a small grey, finely textured
            // subject (in focus). The primary point must land on the subject.
            let w, h = 120, 80
            let lab = Array.zeroCreate<float32> (w * h * 3)
            let rgb = Array.create (w * h * 3) 110uy

            for y in 0 .. h - 1 do
                for x in 0 .. w - 1 do
                    let i = y * w + x
                    lab[3 * i] <- 45.0f
                    let dx, dy = float (x - 30), float (y - 40)

                    // Out of focus: soft falloff over 14 px, no hard edge (like real bokeh).
                    let t = Math.Clamp((26.0 - sqrt (dx * dx + dy * dy)) / 14.0, 0.0, 1.0)

                    if t > 0.0 then
                        let mix (a: float) (b: float) = a + (b - a) * t
                        lab[3 * i] <- float32 (mix 45.0 65.0)
                        lab[3 * i + 1] <- float32 (mix 0.0 45.0)
                        lab[3 * i + 2] <- float32 (mix 0.0 60.0)
                        rgb[3 * i] <- byte (mix 110.0 230.0)
                        rgb[3 * i + 1] <- byte (mix 110.0 130.0)
                        rgb[3 * i + 2] <- byte (mix 110.0 60.0)

                    if abs (x - 95) < 8 && abs (y - 40) < 8 then
                        let v = if (x / 2 + y / 2) % 2 = 0 then 60uy else 200uy
                        lab[3 * i] <- (if v = 60uy then 30.0f else 75.0f)
                        rgb[3 * i] <- v
                        rgb[3 * i + 1] <- v
                        rgb[3 * i + 2] <- v

            let sal = ImageProcessing.Saliency.map w h lab rgb
            let points = ImageProcessing.Saliency.focalPoints w h sal 5
            Expect.isGreaterThan points.Head.X 0.6 "primary on the sharp subject, not the bokeh"
            Expect.isGreaterThan points.[1].X 0.7 "first detail on the sharp subject"
        }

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
