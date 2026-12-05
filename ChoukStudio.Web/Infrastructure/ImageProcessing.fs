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
