/// Helpers shared by the controllers: view context, page rendering, 404,
/// structured data (JSON-LD) and form reading.
module ChoukStudio.Web.Controllers.Common

open System
open System.Text.Json
open System.Threading.Tasks
open Microsoft.AspNetCore.Http
open Giraffe
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web
open ChoukStudio.Web.Infrastructure
open ChoukStudio.Web.Views
open ChoukStudio.Web.Views.ViewModel

let settings (ctx: HttpContext) = ctx.GetService<Settings.AppSettings>()
let db (ctx: HttpContext) = ctx.GetService<ConnectionFactory>()
let images (ctx: HttpContext) = ctx.GetService<ImageService>()

let imageUrl (ctx: HttpContext) =
    let svc = images ctx
    fun (key: string) (width: int) (ext: string) -> svc.Url(key, width, ext)

let private slotKeys =
    [ SiteSettings.heroLeft
      SiteSettings.heroRight
      SiteSettings.aboutPortrait
      SiteSettings.menuPhoto
      SiteSettings.finalBanner ]
    @ SiteSettings.processSteps

/// Loads the site image slots (one settings query + one image query).
let loadSiteImages (ctx: HttpContext) (lang: Lang) =
    task {
        let ct = ctx.RequestAborted
        let! all = SiteSettings.getAll (db ctx) ct
        let ids = slotKeys |> List.choose (fun k -> SiteSettings.tryInt64 k all |> Option.map (fun id -> k, id))
        let! rows = Images.byIds (db ctx) ct (ids |> List.map snd)
        let byId = rows |> List.map (fun r -> r.Id, r) |> Map.ofList

        return
            ids
            |> List.choose (fun (k, id) -> byId |> Map.tryFind id |> Option.map (fun r -> k, Pic.ofRow lang r))
            |> Map.ofList
    }

let viewCtx (ctx: HttpContext) (lang: Lang) : Task<ViewCtx> =
    task {
        let! siteImages = loadSiteImages ctx lang

        return
            { Lang = lang
              T = I18n.texts lang
              Settings = settings ctx
              ImageUrl = imageUrl ctx
              SiteImages = siteImages
              CurrentPath = ctx.Request.Path.Value }
    }

let render (vctx: ViewCtx) (pm: Layout.PageMeta) content : HttpHandler =
    htmlView (Layout.render vctx pm content)

/// Styled 404 in the language of the URL prefix.
let notFound: HttpHandler =
    fun next ctx ->
        task {
            let lang =
                if ctx.Request.Path.StartsWithSegments(PathString "/en") then En else Fr

            let! vctx = viewCtx ctx lang

            let pm: Layout.PageMeta =
                { Layout.pageMeta (I18n.tr lang "Page introuvable" "Page not found") (Content.notFoundBody lang) Routes.Home with
                    NoIndex = true
                    Current = None }

            return! (setStatusCode StatusCodes.Status404NotFound >=> render vctx pm (PagesViews.notFound vctx)) next ctx
        }

/// Cards for a list of stories (covers loaded in one query).
let storyCards (ctx: HttpContext) (lang: Lang) (stories: StoryRow list) =
    task {
        let coverIds = stories |> List.choose (fun s -> s.CoverImageId)
        let! covers = Images.byIds (db ctx) ctx.RequestAborted coverIds
        let byId = covers |> List.map (fun r -> r.Id, Pic.ofRow lang r) |> Map.ofList

        return
            stories
            |> List.map (fun s ->
                ({ Story = s
                   Cover = s.CoverImageId |> Option.bind (fun id -> byId |> Map.tryFind id) }
                : Components.StoryCardModel))
    }

let testimonialItems (ctx: HttpContext) (lang: Lang) (category: SessionCategory option) =
    task {
        let! rows = Testimonials.listPublished (db ctx) ctx.RequestAborted category
        let! photos = Images.byIds (db ctx) ctx.RequestAborted (rows |> List.choose (fun t -> t.PhotoImageId))
        let byId = photos |> List.map (fun r -> r.Id, Pic.ofRow lang r) |> Map.ofList
        return rows |> List.map (fun t -> t, t.PhotoImageId |> Option.bind (fun id -> byId |> Map.tryFind id))
    }

// ---------------------------------------------------------------- Forms

let readForm (ctx: HttpContext) =
    task {
        let! form = ctx.Request.ReadFormAsync(ctx.RequestAborted)
        return form
    }

let formValue (form: IFormCollection) (key: string) =
    match form.TryGetValue key with
    | true, v -> (string v).Trim()
    | _ -> ""

let formOption (form: IFormCollection) key =
    match formValue form key with
    | "" -> None
    | v -> Some v

let formBool (form: IFormCollection) key = formValue form key = "true"

let formInt (form: IFormCollection) key =
    match Int32.TryParse(formValue form key) with
    | true, v -> Some v
    | _ -> None

let formDate (form: IFormCollection) key =
    match DateOnly.TryParseExact(formValue form key, "yyyy-MM-dd") with
    | true, v -> Some v
    | _ -> None

// ---------------------------------------------------------------- JSON-LD

let private json (value: obj) =
    JsonSerializer.Serialize(value, JsonSerializerOptions(WriteIndented = false))

/// LocalBusiness (schema.org has no "Photographer" business type: LocalBusiness +
/// knowsAbout photography, with one "from" offer per category).
let localBusiness (vctx: ViewCtx) (prices: PriceRow list) =
    let s = vctx.Settings
    let lang = vctx.Lang
    let sameAs = [ s.Business.InstagramUrl; s.Business.FacebookUrl ] |> List.filter (String.IsNullOrWhiteSpace >> not)

    let data =
        dict [
            "@context", box "https://schema.org"
            "@type", box "LocalBusiness"
            "@id", box (s.SiteBaseUrl + "/#business")
            "name", box "Au Clair des Nôtres"
            "description", box vctx.T.Tagline
            "url", box (s.SiteBaseUrl + Routes.path lang Routes.Home)
            "logo", box (s.SiteBaseUrl + "/img/icon-512.png")
            "image", box (s.SiteBaseUrl + "/img/og-default.jpg")
            "priceRange", box "$$"
            "currenciesAccepted", box "CAD"
            "knowsLanguage", box [| "fr-CA"; "en-CA" |]
            "knowsAbout", box [| "Family photography"; "Couple photography"; "Portrait photography" |]
            "areaServed", box (dict [ "@type", box "City"; "name", box "Montréal" ])
            "address",
            box (
                dict [
                    "@type", box "PostalAddress"
                    "addressLocality", box s.Business.City
                    "addressRegion", box s.Business.Region
                    "addressCountry", box "CA"
                ]
            )
            if not (String.IsNullOrWhiteSpace s.Business.ContactEmail) then
                "email", box s.Business.ContactEmail
            if not sameAs.IsEmpty then
                "sameAs", box (Array.ofList sameAs)
            if not prices.IsEmpty then
                "makesOffer",
                box [|
                    for p in prices ->
                        dict [
                            "@type", box "Offer"
                            "name", box (I18n.categoryName lang (PriceRow.category p))
                            "priceSpecification",
                            box (
                                dict [
                                    "@type", box "PriceSpecification"
                                    "minPrice", box (decimal (defaultArg p.PriceFromCents 0) / 100m)
                                    "priceCurrency", box "CAD"
                                ]
                            )
                        ]
                |]
        ]

    json data

let breadcrumbList (vctx: ViewCtx) (items: (string * string) list) =
    let data =
        dict [
            "@context", box "https://schema.org"
            "@type", box "BreadcrumbList"
            "itemListElement",
            box [|
                for (i, (name, path)) in List.indexed items ->
                    dict [
                        "@type", box "ListItem"
                        "position", box (i + 1)
                        "name", box name
                        "item", box (vctx.Settings.SiteBaseUrl + path)
                    ]
            |]
        ]

    json data

/// 303 See Other (PRG pattern after every POST).
let seeOther (path: string) : HttpHandler =
    fun _ ctx ->
        ctx.Response.StatusCode <- StatusCodes.Status303SeeOther
        ctx.Response.Headers.Location <- Microsoft.Extensions.Primitives.StringValues path
        Task.FromResult(Some ctx)
