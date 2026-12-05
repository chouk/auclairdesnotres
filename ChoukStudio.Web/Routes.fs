/// Bilingual public URL table: French at the root (default language),
/// English under /en, localized slugs. One pure, bidirectional table:
/// `parse` (path -> page) and `path` (page -> path) are inverse functions,
/// which gives the FR/EN switcher and hreflang links for free.
module ChoukStudio.Web.Routes

open System
open ChoukStudio.Domain

type Page =
    | Home
    | Sessions
    | Category of SessionCategory
    /// Story detail: category + story slug in the page language.
    | Story of SessionCategory * slug: string
    | Experience
    | Pricing
    | About
    | Faq
    | Book
    | BookThanks
    | Privacy
    | LegalNotice
    | Journal

let private categorySlug lang category =
    match lang, category with
    | Fr, Family -> "famille"
    | Fr, Couple -> "couple"
    | Fr, ArtisticPortrait -> "portrait-artistique"
    | En, Family -> "family"
    | En, Couple -> "couple"
    | En, ArtisticPortrait -> "artistic-portrait"

let private tryCategory lang slug =
    SessionCategory.all |> List.tryFind (fun c -> categorySlug lang c = slug)

/// First path segment of each section, per language.
let private segment lang page =
    match lang, page with
    | Fr, (Sessions | Category _ | Story _) -> "seances"
    | En, (Sessions | Category _ | Story _) -> "sessions"
    | Fr, Experience -> "experience"
    | En, Experience -> "experience"
    | Fr, Pricing -> "tarifs"
    | En, Pricing -> "pricing"
    | Fr, About -> "a-propos"
    | En, About -> "about"
    | _, Faq -> "faq"
    | Fr, (Book | BookThanks) -> "reserver"
    | En, (Book | BookThanks) -> "book"
    | Fr, Privacy -> "confidentialite"
    | En, Privacy -> "privacy"
    | Fr, LegalNotice -> "mentions-legales"
    | En, LegalNotice -> "legal-notice"
    | _, Journal -> "journal"
    | _, Home -> ""

let private thanksSlug =
    function
    | Fr -> "merci"
    | En -> "thank-you"

let private prefix =
    function
    | Fr -> ""
    | En -> "/en"

/// Page -> absolute path ("/seances/couple", "/en/sessions/couple").
let path (lang: Lang) (page: Page) : string =
    let rest =
        match page with
        | Home -> ""
        | Category c -> sprintf "/%s/%s" (segment lang page) (categorySlug lang c)
        | Story(c, slug) -> sprintf "/%s/%s/%s" (segment lang page) (categorySlug lang c) slug
        | BookThanks -> sprintf "/%s/%s" (segment lang page) (thanksSlug lang)
        | _ -> "/" + segment lang page

    match lang, rest with
    | Fr, "" -> "/"
    | _ -> prefix lang + rest

let private simplePages =
    [ Sessions; Experience; Pricing; About; Faq; Book; Privacy; LegalNotice; Journal ]

/// Absolute request path -> (language, page). Trailing slash tolerated.
let parse (requestPath: string) : (Lang * Page) option =
    let p = if String.IsNullOrEmpty requestPath then "/" else requestPath.ToLowerInvariant()

    let lang, rest =
        if p = "/en" || p.StartsWith("/en/", StringComparison.Ordinal) then
            En, p.Substring 3
        else
            Fr, p

    let segments =
        rest.Split('/', StringSplitOptions.RemoveEmptyEntries) |> List.ofArray

    let page =
        match segments with
        | [] -> Some Home
        | [ s ] -> simplePages |> List.tryFind (fun pg -> segment lang pg = s)
        | [ s; c ] when s = segment lang Sessions -> tryCategory lang c |> Option.map Category
        | [ s; t ] when s = segment lang Book && t = thanksSlug lang -> Some BookThanks
        | [ s; c; slug ] when s = segment lang Sessions ->
            tryCategory lang c |> Option.map (fun cat -> Story(cat, slug))
        | _ -> None

    page |> Option.map (fun pg -> lang, pg)

/// Equivalent page in the other language. Story slugs differ per language,
/// so the caller supplies the translated slug (looked up in the database).
let translate (target: Lang) (page: Page) (storySlugIn: Lang -> string option) : string =
    match page with
    | Story(c, _) ->
        match storySlugIn target with
        | Some slug -> path target (Story(c, slug))
        | None -> path target (Category c)
    | other -> path target other
