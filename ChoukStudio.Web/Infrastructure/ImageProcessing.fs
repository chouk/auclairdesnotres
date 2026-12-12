/// Image pipeline on NetVips (libvips) — user decision of 2026-11-27, replacing
/// ImageSharp (no licence key, Release build works without any variable).
/// Role unchanged (architecture §7.2): real format detected from bytes, pixel limit,
/// auto-orientation, sRGB, ALL metadata stripped (EXIF/XMP/IPTC incl. GPS),
/// master JPEG, variants 480/800/1200/1600/2400 in AVIF + WebP + progressive JPEG,
/// dominant colour and ~20 px blurred placeholder.
module ChoukStudio.Web.Infrastructure.ImageProcessing

open System
open NetVips

/// Variant widths required by the design system (style R.9).
let variantWidths = [ 480; 800; 1200; 1600; 2400 ]

/// Decompression-bomb guard (checked on the header, before decoding pixels).
let maxPixelSide = 12000

/// The private master is capped (long side) to bound memory and disk use on a small host;
/// it still exceeds the largest public variant (2400 px).
let masterMaxSide = 3600

/// AVIF settings (optimisation 2026-11-29, measured on 24 MP photos): q 55 / effort 2 gives
/// files about 45 % lighter than WebP q 80 for ~0.3 s (800 px) to ~0.6 s (1200 px) of encoding;
/// effort 4 saves another ~20 % but is 6 times slower, too slow for a 20-photo upload.
let avifQuality = 55
let avifEffort = 2

let private encodeAvif (image: Image) =
    image.HeifsaveBuffer(
        q = avifQuality,
        compression = Enums.ForeignHeifCompression.Av1,
        effort = avifEffort,
        keep = Enums.ForeignKeep.None
    )

type ProbeResult =
    { Width: int
      Height: int
      Format: string }

/// Global libvips settings: no operation cache (keeps memory low and never holds file
/// handles, which matters on Windows when temp files are deleted), untrusted loaders blocked.
let configure () =
    Cache.Max <- 0
    Cache.MaxFiles <- 0
    NetVips.BlockUntrusted <- true

let libvipsVersion () =
    sprintf "%d.%d.%d" (NetVips.Version 0) (NetVips.Version 1) (NetVips.Version 2)

/// Reads only the header. Format comes from the magic bytes (libvips loader
/// detection); the file extension and the Content-Type are ignored.
let probe (path: string) : Result<ProbeResult, string> =
    try
        let format =
            match Image.FindLoad path with
            | null -> None
            | loader when loader.StartsWith("VipsForeignLoadJpeg", StringComparison.Ordinal) -> Some "JPEG"
            | loader when loader.StartsWith("VipsForeignLoadPng", StringComparison.Ordinal) -> Some "PNG"
            | loader when loader.StartsWith("VipsForeignLoadWebp", StringComparison.Ordinal) -> Some "WEBP"
            | _ -> None

        match format with
        | None -> Error "unsupported_format"
        | Some fmt ->
            use header = Image.NewFromFile(path, access = Enums.Access.Sequential)

            if header.Width > maxPixelSide || header.Height > maxPixelSide then
                Error "image_too_large"
            else
                Ok { Width = header.Width; Height = header.Height; Format = fmt }
    with :? VipsException ->
        Error "unsupported_format"

type ProcessedImage =
    { Width: int
      Height: int
      DominantColor: string
      BlurDataUri: string
      IsBlackWhite: bool
      /// Generated widths (no upscaling).
      Variants: int list
      /// (width, ".avif" | ".webp" | ".jpg", bytes)
      Files: (int * string * byte[]) list }

let private hex (pixel: float[]) =
    let c (v: float) = int (Math.Round(Math.Clamp(v, 0.0, 255.0)))
    sprintf "#%02X%02X%02X" (c pixel[0]) (c pixel[1]) (c pixel[2])

/// Normalizes any loaded image to 8-bit sRGB without alpha (flattened on --c-pierre).
let private toSrgb (image: Image) =
    let srgb =
        if image.Interpretation = Enums.Interpretation.Srgb && image.Format = Enums.BandFormat.Uchar then
            image
        else
            image.Colourspace(Enums.Interpretation.Srgb)

    let flat =
        if srgb.HasAlpha() then
            srgb.Flatten(background = [| 236.0; 235.0; 231.0 |])
        else
            srgb

    let rgb = if flat.Bands > 3 then flat.ExtractBand(0, n = 3) else flat
    if rgb.Format = Enums.BandFormat.Uchar then rgb else rgb.Cast(Enums.BandFormat.Uchar)

/// Re-encodes the upload into the private master: auto-oriented (thumbnail applies
/// EXIF orientation), sRGB, capped size, every metadata block removed.
let writeMaster (sourcePath: string) (masterPath: string) =
    use thumb =
        Image.Thumbnail(sourcePath, masterMaxSide, height = masterMaxSide, size = Enums.Size.Down)

    use normalized = toSrgb thumb
    normalized.Jpegsave(masterPath, q = 92, optimizeCoding = true, keep = Enums.ForeignKeep.None)

/// Builds every public variant from the (already clean) master.
let buildVariants (masterPath: string) : ProcessedImage =
    use master = Image.NewFromFile(masterPath, access = Enums.Access.Sequential)
    let width, height = master.Width, master.Height

    let widths =
        match variantWidths |> List.filter (fun w -> w <= width) with
        | [] -> [ width ]
        | ws -> ws

    let files =
        [ for w in widths do
              use resized =
                  Image.Thumbnail(masterPath, w, height = 100000, size = Enums.Size.Down).CopyMemory()

              yield w, ".avif", encodeAvif resized
              yield w, ".webp", resized.WebpsaveBuffer(q = 80, smartSubsample = true, keep = Enums.ForeignKeep.None)

              yield
                  w,
                  ".jpg",
                  resized.JpegsaveBuffer(q = 82, interlace = true, optimizeCoding = true, keep = Enums.ForeignKeep.None) ]

    use one = Image.Thumbnail(masterPath, 1, height = 1, size = Enums.Size.Force).CopyMemory()
    let dominant = hex (one.Getpoint(0, 0))

    use tiny = Image.Thumbnail(masterPath, 20, height = 20).CopyMemory()
    let blur = "data:image/webp;base64," + Convert.ToBase64String(tiny.WebpsaveBuffer(q = 40, keep = Enums.ForeignKeep.None))

    // Near-zero chroma in Lab = black and white image (flag shown in the admin).
    use small = Image.Thumbnail(masterPath, 64, height = 64).CopyMemory()
    use lab = small.Colourspace(Enums.Interpretation.Lab)
    let chroma = (lab[1].Abs().Avg() + lab[2].Abs().Avg()) / 2.0

    { Width = width
      Height = height
      DominantColor = dominant
      BlurDataUri = blur
      IsBlackWhite = chroma < 1.5
      Variants = widths
      Files = files }

/// AVIF files only, for images imported before AVIF existed (backfill-avif command).
let buildAvifVariants (masterPath: string) (widths: int list) =
    [ for w in widths do
          use resized =
              Image.Thumbnail(masterPath, w, height = 100000, size = Enums.Size.Down).CopyMemory()

          yield w, encodeAvif resized ]

/// Focal points for the home mosaic: where the eye goes in a photo (a face, an eye,
/// a hand, a vase, a cat...). libvips has no face detector, so this is a classic
/// saliency map computed on a ~200 px copy:
///   - colour rarity: Lab distance of each (slightly blurred) pixel to the image mean
///     (frequency-tuned saliency, Achanta et al. 2009);
///   - fine detail: local luminance gradient energy (eyes, lashes, textures, edges);
///   - skin tones (YCbCr box), so faces and hands win over busy backgrounds;
///   - all of it weighted by focus (local sharpness), so a colourful bokeh never wins
///     over the sharp subject.
/// Peaks are then picked greedily with non-maximum suppression: one "primary" point at
/// a coarse scale (where to centre a large crop), then up to 5 "detail" points at a fine
/// scale (what to zoom on in a small square).
module Saliency =
    type FocalPoint =
        { /// Centre, as a fraction of the width / height (0..1).
          X: float
          Y: float
          /// Side of the salient window, as a fraction of the image's short side.
          Size: float
          /// Mean saliency of the window, relative to the strongest window (0..1).
          Score: float }

    /// Saliency map (one value per pixel, 0..1) from interleaved Lab (3 floats) and RGB (3 bytes).
    let map (width: int) (height: int) (lab: float32[]) (rgb: byte[]) : float[] =
        let n = width * height
        let mutable mL, mA, mB = 0.0, 0.0, 0.0

        for i in 0 .. n - 1 do
            mL <- mL + float lab[3 * i]
            mA <- mA + float lab[3 * i + 1]
            mB <- mB + float lab[3 * i + 2]

        mL <- mL / float n
        mA <- mA / float n
        mB <- mB / float n

        let lum i = float lab[3 * i]

        let colour = Array.zeroCreate<float> n
        let detail = Array.zeroCreate<float> n
        let skin = Array.zeroCreate<float> n

        for y in 0 .. height - 1 do
            for x in 0 .. width - 1 do
                let i = y * width + x
                // Colour rarity (a and b weigh double: luminance alone is mostly lighting).
                let dl = float lab[3 * i] - mL
                let da = float lab[3 * i + 1] - mA
                let db = float lab[3 * i + 2] - mB
                colour[i] <- sqrt (dl * dl + 2.0 * da * da + 2.0 * db * db)
                // Central-difference gradient of L*.
                let xl, xr = max 0 (x - 1), min (width - 1) (x + 1)
                let yu, yd = max 0 (y - 1), min (height - 1) (y + 1)
                let gx = lum (y * width + xr) - lum (y * width + xl)
                let gy = lum (yd * width + x) - lum (yu * width + x)
                detail[i] <- sqrt (gx * gx + gy * gy)
                // Skin: classic YCbCr box, ignoring very dark and blown-out pixels.
                let r, g, b = float rgb[3 * i], float rgb[3 * i + 1], float rgb[3 * i + 2]
                let yy = 0.299 * r + 0.587 * g + 0.114 * b
                let cb = 128.0 - 0.168736 * r - 0.331264 * g + 0.5 * b
                let cr = 128.0 + 0.5 * r - 0.418688 * g - 0.081312 * b

                skin[i] <-
                    if yy > 40.0 && yy < 240.0 && cb >= 77.0 && cb <= 127.0 && cr >= 133.0 && cr <= 173.0 then
                        1.0
                    else
                        0.0

        // Robust normalisation (98th percentile), so one hot pixel does not flatten the rest.
        let normalize (values: float[]) =
            let sorted = Array.sort values
            let p98 = sorted[min (n - 1) (int (0.98 * float n))]
            let scale = if p98 > 1e-6 then p98 else 1.0
            values |> Array.map (fun v -> min 1.0 (v / scale))

        let colour = normalize colour
        let detail = normalize detail
        // A black-and-white photo has no colour rarity and no skin: detail and luminance carry it.
        let isGrey = abs mA < 2.0 && abs mB < 2.0

        let saliency =
            Array.init n (fun i ->
                if isGrey then
                    0.4 * colour[i] + 0.6 * detail[i]
                else
                    0.4 * colour[i] + 0.35 * detail[i] + 0.35 * skin[i] * (0.4 + detail[i]))

        // Focus: the photographer's subject is the sharp part. Local Laplacian energy of the
        // unblurred luminance, averaged over a small neighbourhood; out-of-focus areas (bokeh,
        // soft backgrounds, however colourful) keep only a fraction of their saliency.
        let luma i =
            0.299 * float rgb[3 * i] + 0.587 * float rgb[3 * i + 1] + 0.114 * float rgb[3 * i + 2]

        let laplacian =
            Array.init n (fun i ->
                let x, y = i % width, i / width

                if x = 0 || y = 0 || x = width - 1 || y = height - 1 then
                    0.0
                else
                    abs (4.0 * luma i - luma (i - 1) - luma (i + 1) - luma (i - width) - luma (i + width)))

        let radius = max 2 (min width height / 25)
        let w1 = width + 1
        let sat = Array.zeroCreate<float> (w1 * (height + 1))

        for y in 1..height do
            let mutable row = 0.0

            for x in 1..width do
                row <- row + laplacian[(y - 1) * width + (x - 1)]
                sat[y * w1 + x] <- sat[(y - 1) * w1 + x] + row

        let focus =
            Array.init n (fun i ->
                let x, y = i % width, i / width
                let x0, x1 = max 0 (x - radius), min width (x + radius + 1)
                let y0, y1 = max 0 (y - radius), min height (y + radius + 1)
                let s = sat[y1 * w1 + x1] - sat[y0 * w1 + x1] - sat[y1 * w1 + x0] + sat[y0 * w1 + x0]
                s / float ((x1 - x0) * (y1 - y0)))

        let sortedFocus = Array.sort focus
        let focusP98 = sortedFocus[min (n - 1) (int (0.98 * float n))]

        if focusP98 < 1.0 then
            // No texture anywhere (flat or synthetic image): nothing to tell sharp from soft.
            saliency
        else
            Array.init n (fun i ->
                let f = sqrt (min 1.0 (focus[i] / focusP98))
                saliency[i] * (0.06 + 0.94 * f))

    /// Greedy window peaks of a saliency map. window = side in pixels; returns
    /// (centreX, centreY, mean) in pixels, strongest first, windows at least
    /// `spacing` windows apart.
    let peaks (width: int) (height: int) (sal: float[]) (window: int) (spacing: float) (count: int) =
        let window = max 1 (min window (min width height))
        // Summed-area table, one extra row and column of zeros.
        let w1 = width + 1
        let sat = Array.zeroCreate<float> (w1 * (height + 1))

        for y in 1..height do
            let mutable row = 0.0

            for x in 1..width do
                row <- row + sal[(y - 1) * width + (x - 1)]
                sat[y * w1 + x] <- sat[(y - 1) * w1 + x] + row

        let area = float (window * window)

        let means =
            [| for y in 0 .. height - window do
                   for x in 0 .. width - window do
                       let s =
                           sat[(y + window) * w1 + x + window] - sat[y * w1 + x + window] - sat[(y + window) * w1 + x]
                           + sat[y * w1 + x]

                       float x + float window / 2.0, float y + float window / 2.0, s / area |]
            |> Array.sortByDescending (fun (_, _, m) -> m)

        let minDistance = spacing * float window
        let picked = ResizeArray<float * float * float>()
        let mutable i = 0

        while picked.Count < count && i < means.Length do
            let (cx, cy, _) as candidate = means[i]

            if picked |> Seq.forall (fun (px, py, _) -> (px - cx) ** 2.0 + (py - cy) ** 2.0 >= minDistance * minDistance) then
                picked.Add candidate

            i <- i + 1

        List.ofSeq picked

    /// Primary point (coarse window, slight pull towards the centre) followed by up to
    /// `details` fine points whose strength is at least 35 % of the strongest one.
    let focalPoints (width: int) (height: int) (sal: float[]) (details: int) : FocalPoint list =
        let short = float (min width height)

        let point window (cx: float, cy: float, m: float) best =
            { X = cx / float width
              Y = cy / float height
              Size = float window / short
              Score = if best > 0.0 then min 1.0 (m / best) else 0.0 }

        // Centre bias (photographers frame on purpose): strong for the primary point,
        // gentle for details, so background bokeh in a corner rarely beats a face.
        let centreBias strength =
            Array.init sal.Length (fun i ->
                let x = (float (i % width) + 0.5) / float width - 0.5
                let y = (float (i / width) + 0.5) / float height - 0.5
                sal[i] * (1.0 - strength * (x * x + y * y)))

        let coarse = max 2 (int (0.45 * short))
        let fine = max 2 (int (0.16 * short))

        let primary =
            peaks width height (centreBias 0.6) coarse 1.0 1
            |> List.map (fun ((_, _, m) as p) -> point coarse p m)

        let fines = peaks width height (centreBias 1.2) fine 1.2 details

        let detailPoints =
            match fines with
            | [] -> []
            | (_, _, best) :: _ ->
                fines
                |> List.filter (fun (_, _, m) -> best > 1e-6 && m >= 0.35 * best)
                |> List.map (fun p -> point fine p best)

        match primary with
        | [] -> []
        | p :: _ -> { p with Score = 1.0 } :: detailPoints

    /// "x,y,s,score;..." with 3 decimals (invariant culture), as stored in image.focal_points.
    let serialize (points: FocalPoint list) =
        points
        |> List.map (fun p ->
            String.Join(
                ",",
                [| p.X; p.Y; p.Size; p.Score |]
                |> Array.map (fun v -> Math.Round(v, 3).ToString(Globalization.CultureInfo.InvariantCulture))
            ))
        |> String.concat ";"

/// Focal points of a photo file (the private master), serialized for the database.
/// Never throws: an unreadable image gives "" (the mosaic then centres it).
let focalPoints (path: string) : string =
    try
        // 256 px: enough resolution for the sharp / out-of-focus difference to survive.
        use small = Image.Thumbnail(path, 256, height = 256).CopyMemory()
        use rgbImage = toSrgb small
        use blurred = rgbImage.Gaussblur(1.0)
        use lab = blurred.Colourspace(Enums.Interpretation.Lab).Cast(Enums.BandFormat.Float)
        let w, h = rgbImage.Width, rgbImage.Height
        let rgb = rgbImage.WriteToMemory<byte>()
        let labFloats = lab.WriteToMemory<float32>()
        let sal = Saliency.map w h labFloats rgb
        Saliency.focalPoints w h sal 5 |> Saliency.serialize
    with _ ->
        ""

/// Neutral demo placeholder: flat colour + the visible mention "Photo à venir",
/// clearly identified, to be replaced by the photographer's real images.
let placeholderJpeg (width: int) (height: int) (rgb: float[]) (label: string) =
    use background =
        Image.Black(width, height).NewFromImage(rgb).Copy(interpretation = Enums.Interpretation.Srgb)

    let luminance = 0.2126 * rgb[0] + 0.7152 * rgb[1] + 0.0722 * rgb[2]
    let ink = if luminance > 140.0 then [| 28.0; 26.0; 24.0 |] else [| 251.0; 249.0; 241.0 |]

    let composed =
        try
            let points = max 18 (width / 22)

            use text =
                Image.Text(label, font = sprintf "sans bold %d" points, align = Enums.Align.Centre, dpi = 72)

            use mask = text.Embed((width - text.Width) / 2, (height - text.Height) / 2, width, height)
            mask.Ifthenelse(ink, background, blend = true)
        with :? VipsException ->
            // libvips built without text support: plain flat colour (the HTML alt text still says "demo").
            background.Copy()

    use c = composed
    c.JpegsaveBuffer(q = 85, keep = Enums.ForeignKeep.None)
