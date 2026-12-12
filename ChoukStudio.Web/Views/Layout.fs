/// Master layout (Giraffe.ViewEngine): header (R.8 §1), full-screen menu (§2),
/// FR/EN switch (§3), "Réserver" tab (§5), footer (§15), SEO head.
module ChoukStudio.Web.Views.Layout

open System
open Giraffe.ViewEngine
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web
open ChoukStudio.Web.I18n
open ChoukStudio.Web.Views.ViewModel
open ChoukStudio.Web.Views.Components

type PageMeta =
    { Title: string
      Description: string
      /// Path of this page in each language (switcher, hreflang, canonical).
      PathFr: string
      PathEn: string
      /// Absolute URL of the Open Graph image (defaults to /img/og-default.jpg).
      OgImage: string option
      NoIndex: bool
      HideStickyBook: bool
      /// Serialized JSON-LD blocks.
      JsonLd: string list
      /// Page key used to mark the current menu entry.
      Current: Routes.Page option }

let pageMeta title description (page: Routes.Page) =
    { Title = title
      Description = description
      PathFr = Routes.path Fr page
      PathEn = Routes.path En page
      OgImage = None
      NoIndex = false
      HideStickyBook = false
      JsonLd = []
      Current = Some page }

let private aria name value = attr ("aria-" + name) value

/// Where a language switch is rendered: each landmark gets its own name (BUG-07).
type LangSwitchPlace =
    | InHeader
    | InMenu
    | InFooter

let langSwitchLabel (lang: Lang) (place: LangSwitchPlace) =
    match lang, place with
    | Fr, InHeader -> "Langue — en-tête"
    | Fr, InMenu -> "Langue — menu"
    | Fr, InFooter -> "Langue — pied de page"
    | En, InHeader -> "Language — header"
    | En, InMenu -> "Language — menu"
    | En, InFooter -> "Language — footer"

let langSwitch (ctx: ViewCtx) (pm: PageMeta) (place: LangSwitchPlace) (cls: string) =
    let item lang label href =
        if lang = ctx.Lang then
            span [ _class "lang-switch__current"; aria "current" "true"; _lang (Lang.code lang) ] [ str label ]
        else
            a [ _href href; _hreflang (Lang.code lang); _lang (Lang.code lang); _class "lang-switch__link" ] [
                span [ _class "visually-hidden" ] [ str (if lang = Fr then "Français" else "English") ]
                span [ aria "hidden" "true" ] [ str label ]
            ]

    nav [ _class ("lang-switch " + cls); aria "label" (langSwitchLabel ctx.Lang place) ] [
        item Fr "FR" pm.PathFr
        span [ _class "lang-switch__sep"; aria "hidden" "true" ] [ str "/" ]
        item En "EN" pm.PathEn
    ]

let private navItems (ctx: ViewCtx) =
    let t = ctx.T

    [ Routes.Home, t.NavHome
      Routes.Sessions, t.NavSessions
      Routes.Experience, t.NavExperience
      Routes.Pricing, t.NavPricing
      Routes.About, t.NavAbout
      Routes.Faq, t.NavFaq
      Routes.Book, t.NavBook ]

let private isCurrent (pm: PageMeta) (page: Routes.Page) =
    match pm.Current, page with
    | Some(Routes.Category _), Routes.Sessions
    | Some(Routes.Story _), Routes.Sessions
    | Some Routes.BookThanks, Routes.Book -> true
    | Some current, p -> current = p
    | None, _ -> false

/// Logo (direction "Mosaïque", 2026-12-11): the square cut into uneven cells, like the
/// home mosaic, one copper cell for "the photo", then "Chouk" in Fraunces italic and
/// "Studio" in spaced capitals. The words are live text in the site fonts (sharp at any
/// size, nothing extra to load); the mark is inline SVG (presentation attributes only,
/// allowed by the CSP).
let logoMark =
    rawText
        """<svg class="logo__mark" viewBox="-1 -1 54 54" aria-hidden="true" focusable="false"><g fill="currentColor"><rect x="0" y="0" width="30" height="20"/><rect x="33" y="0" width="19" height="31"/><rect x="0" y="23" width="14" height="29"/><rect x="17" y="39" width="13" height="13"/><rect x="33" y="34" width="19" height="18"/></g><rect class="logo__cell" x="17" y="23" width="13" height="13"/></svg>"""

let private logo (ctx: ViewCtx) =
    a [ _class "site-header__logo logo"; _href (Routes.path ctx.Lang Routes.Home); attr "aria-label" (ctx.T.SiteName + " — " + ctx.T.NavHome) ] [
        logoMark
        span [ _class "logo__word"; attr "aria-hidden" "true" ] [ str "Chouk" ]
        span [ _class "logo__studio"; attr "aria-hidden" "true" ] [ str "Studio" ]
    ]

let private siteHeader (ctx: ViewCtx) (pm: PageMeta) =
    let t = ctx.T

    header [ _class "site-header"; _id "haut" ] [
        div [ _class "site-header__place" ] [ span [] [ str t.HeaderPlace ]; span [] [ str t.HeaderAvailability ] ]
        logo ctx
        div [ _class "site-header__actions" ] [
            langSwitch ctx pm InHeader ""
            a [ _class "site-header__book"; _href (Routes.path ctx.Lang Routes.Book) ] [ str t.NavBook ]
            button [ _type "button"; _class "menu-toggle"; aria "controls" "menu"; aria "expanded" "false"; aria "label" t.Menu; attr "data-menu-open" "" ] [
                span [ _class "menu-toggle__bars"; aria "hidden" "true" ] [ span [] []; span [] []; span [] [] ]
            ]
        ]
    ]

let private fullMenu (ctx: ViewCtx) (pm: PageMeta) =
    let t = ctx.T

    let decorative =
        ViewCtx.siteImage SiteSettings.menuPhoto ctx
        |> Option.map (fun p -> { p with Alt = ""; IsDemo = false })

    div [ _class "menu"; _id "menu"; attr "role" "dialog"; aria "modal" "true"; aria "label" t.Menu; attr "hidden" "hidden" ] [
        div [ _class "menu__media" ] [
            picture ctx decorative (picOptions "40vw" "r-4-5")
            span [ _class "menu__mention"; aria "hidden" "true" ] [ str t.MenuMention ]
        ]
        div [ _class "menu__main" ] [
            div [ _class "menu__top" ] [
                img [ _class "menu__mark"; _src (Assets.url "/img/logo-monogram-creme.svg"); _alt ""; attr "width" "32"; attr "height" "32" ]
                button [ _type "button"; _class "menu__close"; attr "data-menu-close" "" ] [
                    span [ _class "menu__close-icon"; aria "hidden" "true" ] []
                    span [ _class "menu__close-label" ] [ str t.Close ]
                ]
            ]
            nav [ _class "menu__nav"; aria "label" t.MainNav ] [
                ul [] [
                    for (page, label) in navItems ctx do
                        li [] [
                            if isCurrent pm page then
                                a [ _href (Routes.path ctx.Lang page); aria "current" "page" ] [ str label ]
                            else
                                a [ _href (Routes.path ctx.Lang page) ] [ str label ]
                        ]
                ]
            ]
            div [ _class "menu__bottom" ] [
                p [ _class "menu__phrase" ] [ str (tr ctx.Lang t.MenuPhrase t.MenuPhrase) ]
                socialLinks ctx
                langSwitch ctx pm InMenu "lang-switch--dark"
            ]
        ]
    ]

let private siteFooter (ctx: ViewCtx) (pm: PageMeta) =
    let t = ctx.T

    footer [ _class "site-footer" ] [
        div [ _class "site-footer__zones" ] [
            div [ _class "site-footer__zone" ] [
                img [ _src (Assets.url "/img/logo-monogram-creme.svg"); _alt t.SiteName; attr "width" "42"; attr "height" "42"; _class "site-footer__mark" ]
                p [ _class "site-footer__phrase" ] [ str t.FooterPhrase ]
                p [ _class "site-footer__small" ] [ str (t.AreaServed + " · " + t.ResponseDelay) ]
            ]
            nav [ _class "site-footer__zone site-footer__nav"; aria "label" t.FooterNav ] [
                ul [] [ for (page, label) in navItems ctx do li [] [ a [ _href (Routes.path ctx.Lang page) ] [ str label ] ] ]
            ]
            div [ _class "site-footer__zone" ] [
                socialLinks ctx
                langSwitch ctx pm InFooter "lang-switch--dark"
                a [ _href "#haut"; _class "site-footer__top" ] [ str (t.BackToTop + " ↑") ]
            ]
        ]
        div [ _class "site-footer__band" ] [
            span [] [ str (sprintf "© %d %s" DateTime.UtcNow.Year t.SiteName) ]
            a [ _href (Routes.path ctx.Lang Routes.Privacy) ] [ str t.NavPrivacy ]
            a [ _href (Routes.path ctx.Lang Routes.LegalNotice) ] [ str t.NavLegal ]
        ]
    ]

let private scripts =
    [ "/js/img-fade.js"; "/js/mosaic.js"; "/js/menu.js"; "/js/sticky-book.js"; "/js/reveal.js"; "/js/testimonials.js"; "/js/booking-form.js" ]

let render (ctx: ViewCtx) (pm: PageMeta) (content: XmlNode list) =
    let t = ctx.T
    let baseUrl = ctx.Settings.SiteBaseUrl
    let canonical = baseUrl + (if ctx.Lang = Fr then pm.PathFr else pm.PathEn)
    let fullTitle = if pm.Title = t.SiteName then pm.Title else pm.Title + " | " + t.SiteName
    let ogImage = pm.OgImage |> Option.defaultValue (baseUrl + "/img/og-default.jpg")

    html [ _lang t.HtmlLang ] [
        head [] [
            meta [ _charset "utf-8" ]
            meta [ _name "viewport"; _content "width=device-width, initial-scale=1" ]
            title [] [ str fullTitle ]
            meta [ _name "description"; _content pm.Description ]
            if pm.NoIndex then
                meta [ _name "robots"; _content "noindex, follow" ]
            link [ _rel "canonical"; _href canonical ]
            link [ _rel "alternate"; _hreflang "fr-CA"; _href (baseUrl + pm.PathFr) ]
            link [ _rel "alternate"; _hreflang "en-CA"; _href (baseUrl + pm.PathEn) ]
            link [ _rel "alternate"; _hreflang "x-default"; _href (baseUrl + pm.PathFr) ]
            meta [ attr "property" "og:type"; _content "website" ]
            meta [ attr "property" "og:site_name"; _content t.SiteName ]
            meta [ attr "property" "og:title"; _content pm.Title ]
            meta [ attr "property" "og:description"; _content pm.Description ]
            meta [ attr "property" "og:url"; _content canonical ]
            meta [ attr "property" "og:locale"; _content t.OgLocale ]
            meta [ attr "property" "og:locale:alternate"; _content (texts (Lang.other ctx.Lang)).OgLocale ]
            meta [ attr "property" "og:image"; _content ogImage ]
            meta [ _name "twitter:card"; _content "summary_large_image" ]
            meta [ _name "theme-color"; _content "#2F3D33" ]
            link [ _rel "icon"; _href "/img/favicon.svg"; _type "image/svg+xml" ]
            link [ _rel "icon"; _href "/img/icon-32.png"; attr "sizes" "32x32"; _type "image/png" ]
            link [ _rel "apple-touch-icon"; _href "/img/icon-180.png" ]
            link [ _rel "manifest"; _href "/site.webmanifest" ]
            link [ _rel "preload"; _href "/fonts/lato-latin-400-normal.woff2"; attr "as" "font"; _type "font/woff2"; attr "crossorigin" "" ]
            link [ _rel "preload"; _href "/fonts/fraunces-latin-full-italic.woff2"; attr "as" "font"; _type "font/woff2"; attr "crossorigin" "" ]
            link [ _rel "stylesheet"; _href (Assets.url "/css/fonts.css") ]
            link [ _rel "stylesheet"; _href (Assets.url "/css/tokens.css") ]
            link [ _rel "stylesheet"; _href (Assets.url "/css/site.css") ]
            for json in pm.JsonLd do tag "script" [ _type "application/ld+json" ] [ rawText json ]
            for s in scripts do script [ _type "module"; _src (Assets.url s) ] []
        ]
        body [ _class (if pm.HideStickyBook then "no-sticky" else "") ] [
            a [ _class "skip-link"; _href "#contenu" ] [ str t.SkipToContent ]
            siteHeader ctx pm
            fullMenu ctx pm
            main [ _id "contenu"; _tabindex "-1" ] content
            if not pm.HideStickyBook then
                stickyBook ctx
            siteFooter ctx pm
        ]
    ]
