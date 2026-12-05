/// Design system components (02-style.md "Direction retenue", R.8).
/// One function per component; CSS classes are documented in wwwroot/css/site.css.
module ChoukStudio.Web.Views.Components

open System
open Giraffe.ViewEngine
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web
open ChoukStudio.Web.I18n
open ChoukStudio.Web.Views.ViewModel

let private aria name value = attr ("aria-" + name) value

/// Thin 16 x 8 arrow (R.8 §4), decorative.
let arrowSvg =
    rawText
        """<svg class="arrow" width="16" height="8" viewBox="0 0 16 8" aria-hidden="true" focusable="false"><path d="M0 4h15M11.5.5 15 4l-3.5 3.5" fill="none" stroke="currentColor" stroke-width="1"/></svg>"""

let arrowLeftSvg =
    rawText
        """<svg class="arrow arrow--left" width="16" height="8" viewBox="0 0 16 8" aria-hidden="true" focusable="false"><path d="M16 4H1M4.5.5 1 4l3.5 3.5" fill="none" stroke="currentColor" stroke-width="1"/></svg>"""

/// 4. Text CTA + arrow (sapin, capitals, 44 px hit area).
let ctaArrow (cls: string) (href: string) (label: string) =
    a [ _class ("cta " + cls); _href href ] [ span [ _class "cta__label" ] [ str label ]; arrowSvg ]

/// Signature duo: one capitals line + one italic line (R.4).
let sectionTitle (headingLevel: string) (caps: string) (italic: string) =
    let h =
        match headingLevel with
        | "h1" -> h1
        | "h3" -> h3
        | _ -> h2

    header [ _class "duo" ] [
        h [ _class "duo__caps" ] [ str caps ]
        p [ _class "duo__italic" ] [ str italic ]
    ]

/// Neutral placeholder (no image yet): flat colour + visible "Photo à venir".
let placeholder (ctx: ViewCtx) (ratioClass: string) =
    div [ _class ("ph " + ratioClass) ] [ span [ _class "ph__label" ] [ str ctx.T.PhotoComing ] ]

type PicOptions =
    { Sizes: string
      Ratio: string
      /// LCP candidate: fetchpriority="high", loaded at once, no fade.
      Priority: bool
      /// Above the fold but not the LCP: loaded at once (no loading="lazy"), no fade.
      Eager: bool
      Class: string }

let picOptions sizes ratio =
    { Sizes = sizes
      Ratio = ratio
      Priority = false
      Eager = false
      Class = "" }

/// Responsive image (architecture §7.3): AVIF (when generated) + WebP + JPEG srcset, width/height always set,
/// immediate dominant-colour background (data-bg, applied by img-fade.js because the CSP
/// forbids inline styles), lazy loading except for the opening image (no fade there).
let picture (ctx: ViewCtx) (pic: Pic option) (o: PicOptions) =
    match pic with
    | None -> placeholder ctx o.Ratio
    | Some p ->
        let srcset ext =
            p.Variants |> List.map (fun w -> sprintf "%s %dw" (ctx.ImageUrl p.Key w ext) w) |> String.concat ", "

        let fallbackWidth =
            p.Variants |> List.filter (fun w -> w <= 800) |> List.tryLast |> Option.defaultValue (List.head p.Variants)

        let alt =
            if p.IsDemo then
                (if String.IsNullOrWhiteSpace p.Alt then ctx.T.DemoAltPrefix else ctx.T.DemoAltPrefix + " : " + p.Alt)
                |> Typography.french
            elif ctx.Lang = Fr then
                Typography.french p.Alt
            else
                p.Alt

        let loading =
            if o.Priority then
                [ attr "fetchpriority" "high"; attr "decoding" "async" ]
            elif o.Eager then
                [ attr "decoding" "async" ]
            else
                [ attr "loading" "lazy"; attr "decoding" "async"; _class "fade" ]

        tag "picture" [ _class ("pic " + o.Ratio + " " + o.Class) ] [
            // AVIF first (about 45 % lighter than WebP on real photos), then WebP, then JPEG.
            if p.HasAvif then
                voidTag "source" [ _type "image/avif"; attr "srcset" (srcset ".avif"); attr "sizes" o.Sizes ]
            voidTag "source" [ _type "image/webp"; attr "srcset" (srcset ".webp"); attr "sizes" o.Sizes ]
            img (
                [ _src (ctx.ImageUrl p.Key fallbackWidth ".jpg")
                  attr "srcset" (srcset ".jpg")
                  attr "sizes" o.Sizes
                  attr "width" (string p.Width)
                  attr "height" (string p.Height)
                  _alt alt
                  attr "data-bg" p.Dominant ]
                @ loading
            )
        ]

/// 6. Numbered story card: a single link, the title is its accessible name.
type StoryCardModel =
    { Story: StoryRow
      Cover: Pic option }

let storyNumber (story: StoryRow) =
    match StoryRow.number story with
    | Some n -> StoryNumber.format n
    | None -> "—"

/// `loading` adjusts the cover's loading options (priority / eager for cards above the fold).
let storyCardWith (ctx: ViewCtx) (loading: PicOptions -> PicOptions) (m: StoryCardModel) =
    let s = m.Story
    let category = StoryRow.category s
    let href = Routes.path ctx.Lang (Routes.Story(category, StoryRow.slug ctx.Lang s))
    let titleId = sprintf "story-%d" s.Id

    let meta =
        [ categoryName ctx.Lang category
          if not (String.IsNullOrWhiteSpace s.Location) then s.Location ]
        |> String.concat " · "

    article [ _class "story-card" ] [
        // No aria-labelledby: the link name is its whole visible text (N°, category, place,
        // title), so voice control users can say what they see (WCAG 2.5.3, BUG-05).
        a [ _class "story-card__link"; _href href ] [
            div [ _class "story-card__frame" ] [
                picture
                    ctx
                    m.Cover
                    (loading (picOptions "(min-width: 1024px) 30vw, (min-width: 768px) 45vw, 100vw" "r-4-5"))
            ]
            p [ _class "story-card__num" ] [ span [ _class "num-prefix" ] [ str "N°" ]; str (" " + storyNumber s) ]
            p [ _class "story-card__meta" ] [ str meta ]
            h3 [ _class "story-card__title"; _id titleId ] [ str (tr ctx.Lang (StoryRow.title Fr s) (StoryRow.title En s)) ]
        ]
    ]

let storyCard (ctx: ViewCtx) (m: StoryCardModel) = storyCardWith ctx id m

let storyGrid (ctx: ViewCtx) (cards: StoryCardModel list) =
    div [ _class "story-grid" ] [ for c in cards do storyCard ctx c ]

/// Grid at the top of a page (sessions, category): the first card is the LCP image on
/// mobile, the first row (3 cards) is above the fold on desktop, so they are not lazy.
let storyGridTop (ctx: ViewCtx) (cards: StoryCardModel list) =
    div [ _class "story-grid" ] [
        for i, c in List.indexed cards do
            storyCardWith ctx (fun o -> { o with Priority = (i = 0); Eager = (i > 0 && i < 3) }) c
    ]

/// Hidden h2 for pages where story cards (h3) or price columns (h3) would otherwise
/// sit right under the h1 (heading order, BUG-06).
let hiddenHeading (id: string) (text: string) =
    h2 [ _class "visually-hidden"; _id id ] [ str text ]

let storiesHeading (ctx: ViewCtx) =
    hiddenHeading "histoires-titre" (tr ctx.Lang "Histoires de séances" "Session stories")

/// 9. Process 001-004.
let processSteps lang =
    [ "001.",
      tr lang "Votre demande" "Your request",
      tr
          lang
          "Vous remplissez le formulaire : type de séance, période souhaitée, ce qui compte pour vous. Rien n’est réservé à cette étape."
          "You fill in the form: session type, preferred period, what matters to you. Nothing is booked at this stage.",
      true
      "002.",
      tr lang "On en parle" "We talk it through",
      tr
          lang
          "Un court appel ou quelques courriels pour choisir le lieu, l’heure de la belle lumière et les tenues. La date est confirmée par écrit."
          "A short call or a few e-mails to pick the place, the time of the best light and what to wear. The date is confirmed in writing.",
      false
      "003.",
      tr lang "La séance" "The session",
      tr
          lang
          "Une à deux heures, à votre rythme. Je vous guide sans imposer de poses : on marche, on joue, on se parle. Les enfants ont le droit de bouger."
          "One to two hours, at your pace. I guide you without stiff poses: we walk, play and talk. Children are allowed to move.",
      false
      "004.",
      tr lang "Votre galerie en ligne" "Your online gallery",
      tr
          lang
          "Vos images retouchées arrivent dans une galerie privée en ligne, hors de ce site, prêtes à télécharger, à imprimer et à partager."
          "Your edited images arrive in a private online gallery, outside this site, ready to download, print and share.",
      false ]

let processBlock (ctx: ViewCtx) =
    ol [ _class "process" ] [
        for (num, title, body, first) in processSteps ctx.Lang do
            li [ _class "process__step" ] [
                span [ _class (if num = "004." then "dot dot--full" else "dot"); aria "hidden" "true" ] []
                p [ _class "process__num" ] [ str num ]
                h3 [ _class "process__title" ] [ str title ]
                p [ _class "process__body" ] [ str body ]
                if first then
                    p [ _class "process__note" ] [ str ctx.T.ResponseDelay ]
            ]
    ]

/// 10. "From" prices (variant "solid" = the single sapin block of the home page).
let pricing (ctx: ViewCtx) (solid: bool) (prices: PriceRow list) =
    let lang = ctx.Lang

    let column (row: PriceRow) =
        let category = PriceRow.category row

        div [ _class "pricing__col" ] [
            h3 [ _class "pricing__cat" ] [ str (categoryName lang category) ]
            p [ _class "pricing__from" ] [ str ctx.T.PriceFrom ]
            p [ _class "pricing__price" ] [ str (Money.formatFrom lang (defaultArg row.PriceFromCents 0)) ]
            ul [ _class "pricing__list" ] [ for item in PriceRow.inclusions lang row do li [] [ str (tr lang item item) ] ]
            ctaArrow
                (if solid then "cta--light" else "")
                (Routes.path lang Routes.Book + "?type=" + typeQueryValue lang category)
                (ctaBookCategory lang category)
        ]

    div [ _class (if solid then "pricing pricing--solid" else "pricing") ] [
        if List.isEmpty prices then
            p [ _class "pricing__empty" ] [
                str (tr lang "Les tarifs seront publiés sous peu. Écrivez-moi pour un prix adapté à votre séance." "Pricing will be published shortly. Write to me for a price suited to your session.")
            ]
        else
            div [ _class "pricing__cols" ] [ for row in prices do column row ]
    ]

let pricingNote (ctx: ViewCtx) =
    p [ _class "pricing-note" ] [
        str (
            tr
                ctx.Lang
                "Prix avant taxes applicables. Déplacements inclus dans le Grand Montréal ; au-delà, des frais calculés selon la distance sont annoncés avant toute confirmation."
                "Prices before applicable taxes. Travel included within Greater Montréal; beyond that, a distance-based fee is quoted before anything is confirmed."
        )
    ]

/// 13. Testimonials: hidden when none is published (Q6). Real buttons, no autoplay.
let testimonials (ctx: ViewCtx) (items: (TestimonialRow * Pic option) list) =
    match items with
    | [] -> rawText ""
    | _ ->
        section [ _class "section testimonials"; aria "labelledby" "temoignages-titre" ] [
              header [ _class "duo" ] [
                  h2 [ _class "duo__caps"; _id "temoignages-titre" ] [ str ctx.T.TestimonialsTitle ]
                  p [ _class "duo__italic" ] [ str ctx.T.TestimonialsSubtitle ]
              ]
              div [ _class "testimonials__track"; attr "data-testimonials" "" ] [
                  for i, (t, photo) in List.indexed items do
                      figure [ _class "testimonial"; _id (sprintf "temoignage-%d" (i + 1)); attr "data-index" (string i) ] [
                          div [ _class "testimonial__photo" ] [ picture ctx photo (picOptions "(min-width: 768px) 30vw, 80vw" "r-4-5") ]
                          div [ _class "testimonial__body" ] [
                              blockquote [ _class "testimonial__quote" ] [ p [] [ str (tr ctx.Lang t.QuoteFr t.QuoteEn) ] ]
                              figcaption [] [
                                  span [ _class "testimonial__name" ] [ str t.AuthorName ]
                                  match t.CategoryCode |> Option.bind SessionCategory.tryParseCode with
                                  | Some c -> span [ _class "testimonial__type" ] [ str (categoryName ctx.Lang c) ]
                                  | None -> ()
                              ]
                          ]
                      ]
              ]
              if items.Length > 1 then
                  div [ _class "testimonials__controls"; attr "hidden" "hidden"; attr "data-controls" "" ] [
                      button [ _type "button"; _class "testimonials__btn"; attr "data-prev" "" ] [ str (ctx.T.Previous + " —") ]
                      div [ _class "testimonials__dots" ] [
                          for i in 1 .. items.Length do
                              button [ _type "button"; _class "dot-btn"; attr "data-go" (string (i - 1)); aria "label" (sprintf "%d / %d" i items.Length) ] []
                      ]
                      button [ _type "button"; _class "testimonials__btn"; attr "data-next" "" ] [ str ctx.T.Next ]
                  ]
          ]

/// 14. Final banner (21:9 desktop / 4:5 mobile, veil for crème text contrast).
let finalBanner (ctx: ViewCtx) (question: string) (ctaHref: string) (ctaLabel: string) =
    section [ _class "final-banner"; aria "labelledby" "bandeau-titre" ] [
        div [ _class "final-banner__media" ] [
            picture ctx (ViewCtx.siteImage SiteSettings.finalBanner ctx) (picOptions "100vw" "r-banner")
        ]
        div [ _class "final-banner__veil" ] []
        div [ _class "final-banner__content" ] [
            img [ _class "final-banner__mark"; _src "/img/logo-monogram-creme.svg"; _alt ""; attr "width" "48"; attr "height" "48" ]
            h2 [ _class "final-banner__question"; _id "bandeau-titre" ] [ str question ]
            ctaArrow "cta--light" ctaHref ctaLabel
        ]
    ]

/// 5. "Réserver" tab (desktop) / bottom bar (mobile).
/// Wrapped in a labelled top-level <aside> so it belongs to a landmark (BUG-07);
/// the link itself stays position: fixed, so the wrapper has no layout effect.
let stickyBook (ctx: ViewCtx) =
    aside [ _class "sticky-book-region"; aria "label" (tr ctx.Lang "Réservation rapide" "Quick booking") ] [
        a [ _class "sticky-book"; _href (Routes.path ctx.Lang Routes.Book); attr "data-sticky-book" "" ] [
            span [ _class "sticky-book__label" ] [ str ctx.T.CtaBook ]
            arrowSvg
        ]
    ]

let breadcrumb (ctx: ViewCtx) (items: (string * string option) list) =
    nav [ _class "breadcrumb"; aria "label" ctx.T.Breadcrumb ] [
        ol [] [
            for (label, href) in items do
                li [] [
                    match href with
                    | Some h -> a [ _href h ] [ str label ]
                    | None -> span [ aria "current" "page" ] [ str label ]
                ]
        ]
    ]

/// Category filters as real links (R.8 §8).
let categoryFilters (ctx: ViewCtx) (active: SessionCategory option) =
    let link label href isActive =
        li [] [
            if isActive then
                a [ _href href; _class "filters__link is-active"; aria "current" "page" ] [ str label ]
            else
                a [ _href href; _class "filters__link" ] [ str label ]
        ]

    nav [ _class "filters"; aria "label" ctx.T.FilterLabel ] [
        ul [] [
            link ctx.T.AllSessions (Routes.path ctx.Lang Routes.Sessions) active.IsNone
            for c in SessionCategory.all do link (categoryName ctx.Lang c) (Routes.path ctx.Lang (Routes.Category c)) (active = Some c)
        ]
    ]

let private instagramSvg =
    rawText
        """<svg width="18" height="18" viewBox="0 0 24 24" aria-hidden="true" focusable="false"><rect x="3" y="3" width="18" height="18" rx="5" fill="none" stroke="currentColor" stroke-width="1.2"/><circle cx="12" cy="12" r="4.2" fill="none" stroke="currentColor" stroke-width="1.2"/><circle cx="17.3" cy="6.7" r="1" fill="currentColor"/></svg>"""

let private facebookSvg =
    rawText
        """<svg width="18" height="18" viewBox="0 0 24 24" aria-hidden="true" focusable="false"><path d="M14 8.5V6.8c0-.8.5-1.3 1.3-1.3H17V2.5h-2.6C11.9 2.5 10.6 4 10.6 6.5v2H8v3h2.6v10H14v-10h2.7l.4-3H14Z" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linejoin="round"/></svg>"""

/// Social links (simple links, no embedded feed: performance + no trackers).
let socialLinks (ctx: ViewCtx) =
    let b = ctx.Settings.Business

    let item (url: string) icon label =
        if String.IsNullOrWhiteSpace url then
            None
        else
            Some(
                li [] [
                    a [ _href url; _class "social__link"; _rel "noopener" ] [ icon; span [] [ str label ] ]
                ]
            )

    let items =
        [ item b.InstagramUrl instagramSvg "Instagram"; item b.FacebookUrl facebookSvg "Facebook" ]
        |> List.choose id

    if List.isEmpty items then
        rawText ""
    else
        ul [ _class "social"; aria "label" ctx.T.Social ] items
