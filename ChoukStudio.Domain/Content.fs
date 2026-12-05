namespace ChoukStudio.Domain

open System
open System.Globalization
open System.Text

/// Story series layout (style R.8 §8): portrait (4:5) images go two by two,
/// and one landscape (3:2) image is placed full width after each pair.
type MosaicRow<'T> =
    | Pair of 'T * 'T
    | Full of 'T
    | Single of 'T

module Mosaic =
    let layout (isLandscape: 'T -> bool) (images: 'T list) : MosaicRow<'T> list =
        let portraits = images |> List.filter (isLandscape >> not)
        let landscapes = images |> List.filter isLandscape

        let rec go ps ls acc =
            match ps, ls with
            | p1 :: p2 :: prest, l :: lrest -> go prest lrest (Full l :: Pair(p1, p2) :: acc)
            | p1 :: p2 :: prest, [] -> go prest [] (Pair(p1, p2) :: acc)
            | [ p ], ls -> go [] ls (Single p :: acc)
            | [], l :: lrest -> go [] lrest (Full l :: acc)
            | [], [] -> List.rev acc

        go portraits landscapes []

/// URL slugs generated from titles ("Une soirée aux Carrières" -> "une-soiree-aux-carrieres").
module Slug =
    let fromText (text: string) =
        if String.IsNullOrWhiteSpace text then
            ""
        else
            let normalized = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD)
            let sb = StringBuilder()
            let mutable lastDash = true

            for c in normalized do
                match CharUnicodeInfo.GetUnicodeCategory c with
                | UnicodeCategory.NonSpacingMark -> ()
                | _ when (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') ->
                    sb.Append c |> ignore
                    lastDash <- false
                | _ when c = 'œ' ->
                    sb.Append "oe" |> ignore
                    lastDash <- false
                | _ when not lastDash ->
                    sb.Append '-' |> ignore
                    lastDash <- true
                | _ -> ()

            let s = sb.ToString().Trim('-')
            if s.Length > 80 then s.Substring(0, 80).Trim('-') else s

    let isValid (slug: string) =
        not (String.IsNullOrEmpty slug) && slug.Length <= 80 && slug = fromText slug

/// French typography (style R.4): narrow no-break space (U+202F) before ; : ! ?
/// and no-break spaces inside « guillemets ». Applied to French display text.
module Typography =
    let private nnbsp = " "
    let private nbsp = " "

    let french (text: string) =
        if String.IsNullOrEmpty text then
            text
        else
            text
                .Replace(" ;", nnbsp + ";")
                .Replace(" :", nnbsp + ":")
                .Replace(" !", nnbsp + "!")
                .Replace(" ?", nnbsp + "?")
                .Replace("« ", "«" + nbsp)
                .Replace(" »", nbsp + "»")

/// Money formatting: "275 $" (fr-CA, narrow no-break space) / "$275" (en-CA).
module Money =
    let formatFrom (lang: Lang) (cents: int) =
        let dollars = decimal cents / 100m
        let whole = dollars = Math.Floor dollars

        match lang with
        | Fr ->
            let number =
                if whole then
                    (int dollars).ToString("#,0", CultureInfo.InvariantCulture).Replace(",", " ")
                else
                    dollars.ToString("#,0.00", CultureInfo.InvariantCulture).Replace(",", " ").Replace(".", ",")

            number + " $"
        | En ->
            let number =
                if whole then
                    (int dollars).ToString("#,0", CultureInfo.InvariantCulture)
                else
                    dollars.ToString("#,0.00", CultureInfo.InvariantCulture)

            "$" + number
