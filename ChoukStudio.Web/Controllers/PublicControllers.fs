/// Public pages: plain handler modules ("controllers") selected by the bilingual
/// route table (Routes.parse, see Router.publicSite).
namespace ChoukStudio.Web.Controllers

open System
open System.Text
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.Logging
open Giraffe
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web
open ChoukStudio.Web.I18n
open ChoukStudio.Web.Views
open ChoukStudio.Web.Views.ViewModel
open ChoukStudio.Web.Controllers.Common

module HomeController =
    let index (lang: Lang) : HttpHandler =
        fun next ctx ->
            task {
                let ct = ctx.RequestAborted
                let! vctx = viewCtx ctx lang
                let! featured = Stories.listFeatured (db ctx) ct
                let! featuredCards = storyCards ctx lang featured
                let! latest = Stories.listLatest (db ctx) ct 3
                let! latestCards = storyCards ctx lang latest

                // Fallback photos for the "How it works" cards: non-cover photos of the
                // latest sessions, one per session in turn so the four cards vary.
                let! perStory =
                    task {
                        let mutable acc = []

                        for s in latest do
                            let! rows = Images.forStory (db ctx) ct s.Id
                            let photos = rows |> List.filter (fun r -> Some r.Id <> s.CoverImageId)
                            acc <- acc @ [ photos ]

                        return acc
                    }

                let sessionPhotos =
                    let maxLen = perStory |> List.map List.length |> List.fold max 0
                    [ for i in 0 .. maxLen - 1 do
                          for photos in perStory do
                              match List.tryItem i photos with
                              | Some r -> Pic.ofRow lang r
                              | None -> () ]
                    |> List.truncate 4

                // Opening mosaic pool: the hero site images first, then up to 80 photos of
                // published sessions (mosaic.js shuffles them on every visit).
                let! mosaicRows = Images.forHomeMosaic (db ctx) ct 80

                let mosaic =
                    [ yield! [ SiteSettings.heroLeft; SiteSettings.heroRight ] |> List.choose (fun k -> ViewCtx.siteImage k vctx)
                      yield! mosaicRows |> List.map (Pic.ofRow lang) ]
                    |> List.distinctBy (fun p -> p.Key)
                    // The same photo uploaded twice has other keys but identical size and focal points.
                    |> List.distinctBy (fun p ->
                        if List.isEmpty p.Focal then p.Key else sprintf "%dx%d %A" p.Width p.Height p.Focal)

                let! prices = Prices.listActive (db ctx) ct
                let! testimonials = testimonialItems ctx lang None

                let pm =
                    { Layout.pageMeta
                          (tr lang "Au Clair des Nôtres — photographe famille, couple et portrait à Montréal" "Au Clair des Nôtres — family, couple and portrait photographer in Montréal")
                          (tr
                              lang
                              "Photographe de famille, de couple et de portrait artistique à Montréal. Séances naturelles, sans poses figées, les soirs et fins de semaine. Tarifs affichés, réponse sous 48 h."
                              "Family, couple and artistic portrait photographer in Montréal. Natural, unposed sessions on evenings and weekends. Clear pricing, reply within 48 hours.")
                          Routes.Home with
                        JsonLd = [ localBusiness vctx prices ] }

                let model: HomeViews.HomeModel =
                    { Featured = featuredCards
                      Latest = latestCards
                      SessionPhotos = sessionPhotos
                      Mosaic = mosaic
                      Prices = prices
                      Testimonials = testimonials }

                return! render vctx pm (HomeViews.page vctx model) next ctx
            }

    /// Liveness + database check, for the host's health probe.
    let health: HttpHandler =
        fun next ctx ->
            task {
                try
                    let! categories = Categories.listAll (db ctx) ctx.RequestAborted
                    return! text (sprintf "ok (%d categories)" categories.Length) next ctx
                with ex ->
                    ctx.GetLogger("health").LogError(ex, "Health check failed")
                    return! (setStatusCode StatusCodes.Status503ServiceUnavailable >=> text "db unavailable") next ctx
            }

module SessionsController =
    let index (lang: Lang) : HttpHandler =
        fun next ctx ->
            task {
                let! vctx = viewCtx ctx lang
                let! stories = Stories.listPublished (db ctx) ctx.RequestAborted None
                let! cards = storyCards ctx lang stories

                let pm =
                    Layout.pageMeta
                        (tr lang "Séances photo : famille, couple, portrait" "Photo sessions: family, couple, portrait")
                        (tr
                            lang
                            "Toutes les séances d’Au Clair des Nôtres, présentées comme des histoires numérotées : familles, couples et portraits artistiques à Montréal."
                            "All Au Clair des Nôtres sessions, presented as numbered stories: families, couples and artistic portraits in Montréal.")
                        Routes.Sessions

                return! render vctx pm (SessionsViews.index vctx cards) next ctx
            }

    let category (lang: Lang) (c: SessionCategory) : HttpHandler =
        fun next ctx ->
            task {
                let! vctx = viewCtx ctx lang
                let! stories = Stories.listPublished (db ctx) ctx.RequestAborted (Some c)
                let! cards = storyCards ctx lang stories
                let! testimonials = testimonialItems ctx lang (Some c)
                let text = Content.category lang c

                let pm =
                    { Layout.pageMeta
                          (tr lang (sprintf "Photographe %s à Montréal" ((categoryName lang c).ToLowerInvariant())) (sprintf "%s photographer in Montréal" (categoryName lang c)))
                          text.MetaDescription
                          (Routes.Category c) with
                        JsonLd =
                            [ breadcrumbList
                                  vctx
                                  [ vctx.T.NavSessions, Routes.path lang Routes.Sessions
                                    categoryName lang c, Routes.path lang (Routes.Category c) ] ] }

                return! render vctx pm (SessionsViews.category vctx c cards testimonials) next ctx
            }

module StoryController =
    let private truncate (n: int) (s: string) =
        if s.Length <= n then s else s.Substring(0, n).TrimEnd() + "…"

    /// 404 when unpublished; 301 when the category in the URL is outdated.
    let show (lang: Lang) (c: SessionCategory) (slug: string) : HttpHandler =
        fun next ctx ->
            task {
                let ct = ctx.RequestAborted

                match! Stories.findPublishedBySlug (db ctx) ct lang slug with
                | None -> return! notFound next ctx
                | Some s when StoryRow.category s <> c ->
                    return! redirectTo true (Routes.path lang (Routes.Story(StoryRow.category s, slug))) next ctx
                | Some s ->
                    let! vctx = viewCtx ctx lang
                    let! imageRows = Images.forStory (db ctx) ct s.Id
                    let pics = imageRows |> List.map (Pic.ofRow lang)

                    let! previous, nextStory =
                        match s.Numero with
                        | Some n -> Stories.neighbours (db ctx) ct n
                        | None -> System.Threading.Tasks.Task.FromResult(None, None)

                    let title = tr lang s.TitleFr s.TitleEn

                    let metaTitle =
                        match lang with
                        | Fr -> s.MetaTitleFr
                        | En -> s.MetaTitleEn
                        |> Option.filter (String.IsNullOrWhiteSpace >> not)
                        |> Option.defaultValue (sprintf "N° %s — %s" (Components.storyNumber s) title)

                    let metaDescription =
                        match lang with
                        | Fr -> s.MetaDescriptionFr
                        | En -> s.MetaDescriptionEn
                        |> Option.filter (String.IsNullOrWhiteSpace >> not)
                        |> Option.defaultValue (truncate 155 ((tr lang s.BodyFr s.BodyEn).ReplaceLineEndings(" ")))

                    let cover =
                        imageRows
                        |> List.tryFind (fun i -> Some i.Id = s.CoverImageId)
                        |> Option.map (fun i ->
                            let w = ImageRow.variants i |> List.filter (fun w -> w <= 1200) |> List.tryLast |> Option.defaultValue 480
                            vctx.Settings.SiteBaseUrl + vctx.ImageUrl i.StorageKey w ".jpg")

                    let page = Routes.Story(c, slug)

                    let pm: Layout.PageMeta =
                        { Title = metaTitle
                          Description = metaDescription
                          PathFr = Routes.path Fr (Routes.Story(c, s.SlugFr))
                          PathEn = Routes.path En (Routes.Story(c, s.SlugEn))
                          OgImage = cover
                          NoIndex = false
                          HideStickyBook = false
                          JsonLd =
                            [ breadcrumbList
                                  vctx
                                  [ vctx.T.NavSessions, Routes.path lang Routes.Sessions
                                    categoryName lang c, Routes.path lang (Routes.Category c)
                                    title, Routes.path lang page ] ]
                          Current = Some page }

                    let model: SessionsViews.StoryModel =
                        { Story = s
                          Images = pics
                          Previous = previous
                          Next = nextStory }

                    return! render vctx pm (SessionsViews.story vctx model) next ctx
            }

module PagesController =
    let private simple (lang: Lang) (page: Routes.Page) (title: string) (description: string) (view: ViewCtx -> Giraffe.ViewEngine.HtmlElements.XmlNode list) : HttpHandler =
        fun next ctx ->
            task {
                let! vctx = viewCtx ctx lang
                return! render vctx (Layout.pageMeta title description page) (view vctx) next ctx
            }

    let experience lang =
        simple
            lang
            Routes.Experience
            (tr lang "L’expérience : le déroulement d’une séance" "The experience: how a session works")
            (tr lang "Demande, échange, préparation, séance et galerie en ligne : le déroulement d’une séance photo avec Au Clair des Nôtres à Montréal." "Request, conversation, preparation, session and online gallery: how a photo session with Au Clair des Nôtres in Montréal works.")
            PagesViews.experience

    let pricing (lang: Lang) : HttpHandler =
        fun next ctx ->
            task {
                let! vctx = viewCtx ctx lang
                let! prices = Prices.listActive (db ctx) ctx.RequestAborted

                let pm =
                    { Layout.pageMeta
                          (tr lang "Tarifs des séances photo" "Photo session pricing")
                          (tr lang "Prix de départ des séances famille, couple et portrait artistique à Montréal, inclusions et délais de livraison." "Starting prices for family, couple and artistic portrait sessions in Montréal, with inclusions and delivery times.")
                          Routes.Pricing with
                        JsonLd = [ localBusiness vctx prices ] }

                return! render vctx pm (PagesViews.pricingPage vctx prices) next ctx
            }

    let about lang =
        simple
            lang
            Routes.About
            (tr lang "À propos d’Au Clair des Nôtres" "About Au Clair des Nôtres")
            (tr lang "Un photographe montréalais venu de la photo de concerts, qui photographie familles, couples et portraits sans poses figées." "A Montréal photographer coming from concert photography, who photographs families, couples and portraits without stiff poses.")
            PagesViews.about

    let faq lang =
        simple
            lang
            Routes.Faq
            (tr lang "Questions fréquentes" "Frequently asked questions")
            (tr lang "Tenues, météo, enfants, délais, livraison, droits d’utilisation, lieux et dépôt : les réponses aux questions les plus fréquentes." "Outfits, weather, children, turnaround, delivery, usage rights, locations and deposit: answers to the most common questions.")
            PagesViews.faq

    let privacy lang =
        simple
            lang
            Routes.Privacy
            (tr lang "Politique de confidentialité" "Privacy policy")
            (tr lang "Comment Chouk Studio recueille, utilise, conserve et protège vos renseignements personnels (Loi 25)." "How Chouk Studio collects, uses, keeps and protects your personal information (Québec Law 25).")
            PagesViews.privacy

    let legal lang =
        simple
            lang
            Routes.LegalNotice
            (tr lang "Mentions légales" "Legal notice")
            (tr lang "Éditeur, hébergement et propriété intellectuelle du site Au Clair des Nôtres." "Publisher, hosting and intellectual property of the Au Clair des Nôtres website.")
            PagesViews.legal

module SeoController =
    let private staticPages =
        [ Routes.Home; Routes.Sessions; Routes.Experience; Routes.Pricing; Routes.About; Routes.Faq; Routes.Book; Routes.Privacy; Routes.LegalNotice ]
        @ (SessionCategory.all |> List.map Routes.Category)

    let private esc (s: string) = Security.SecurityElement.Escape s

    /// sitemap.xml with FR/EN alternates for every URL (M9).
    let sitemap: HttpHandler =
        fun next ctx ->
            task {
                let baseUrl = (settings ctx).SiteBaseUrl
                let! stories = Stories.listPublished (db ctx) ctx.RequestAborted None
                let sb = StringBuilder()

                sb.Append("""<?xml version="1.0" encoding="UTF-8"?>""").Append('\n') |> ignore
                sb.Append("""<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" xmlns:xhtml="http://www.w3.org/1999/xhtml">""").Append('\n') |> ignore

                let entry (fr: string) (en: string) =
                    for loc in [ fr; en ] do
                        sb.Append("  <url><loc>").Append(esc (baseUrl + loc)).Append("</loc>") |> ignore
                        sb.Append("""<xhtml:link rel="alternate" hreflang="fr-CA" href=""").Append('"').Append(esc (baseUrl + fr)).Append("\"/>") |> ignore
                        sb.Append("""<xhtml:link rel="alternate" hreflang="en-CA" href=""").Append('"').Append(esc (baseUrl + en)).Append("\"/>") |> ignore
                        sb.Append("""<xhtml:link rel="alternate" hreflang="x-default" href=""").Append('"').Append(esc (baseUrl + fr)).Append("\"/>") |> ignore
                        sb.Append("</url>\n") |> ignore

                for page in staticPages do
                    entry (Routes.path Fr page) (Routes.path En page)

                for s in stories do
                    let c = StoryRow.category s
                    entry (Routes.path Fr (Routes.Story(c, s.SlugFr))) (Routes.path En (Routes.Story(c, s.SlugEn)))

                sb.Append("</urlset>\n") |> ignore
                ctx.SetContentType "application/xml; charset=utf-8"
                return! ctx.WriteStringAsync(sb.ToString())
            }

    let robots: HttpHandler =
        fun next ctx ->
            let baseUrl = (settings ctx).SiteBaseUrl
            ctx.SetContentType "text/plain; charset=utf-8"
            ctx.WriteStringAsync(sprintf "User-agent: *\nDisallow: /admin\nAllow: /\n\nSitemap: %s/sitemap.xml\n" baseUrl)
