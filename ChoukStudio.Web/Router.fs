module ChoukStudio.Web.Router

open Microsoft.AspNetCore.Http
open Giraffe
open Saturn
open ChoukStudio.Domain
open ChoukStudio.Web.Controllers
open ChoukStudio.Web.Controllers.Admin

let private isRead (ctx: HttpContext) =
    HttpMethods.IsGet ctx.Request.Method || HttpMethods.IsHead ctx.Request.Method

/// Public, bilingual site: one dispatcher driven by the pure route table.
let publicSite: HttpHandler =
    fun next ctx ->
        match Routes.parse ctx.Request.Path.Value with
        | None -> skipPipeline
        | Some(lang, page) ->
            let read = isRead ctx
            let isPost = HttpMethods.IsPost ctx.Request.Method

            let handler =
                match page with
                | Routes.Home when read -> Some(HomeController.index lang)
                | Routes.Sessions when read -> Some(SessionsController.index lang)
                | Routes.Category c when read -> Some(SessionsController.category lang c)
                | Routes.Story(c, slug) when read -> Some(StoryController.show lang c slug)
                | Routes.Experience when read -> Some(PagesController.experience lang)
                | Routes.Pricing when read -> Some(PagesController.pricing lang)
                | Routes.About when read -> Some(PagesController.about lang)
                | Routes.Faq when read -> Some(PagesController.faq lang)
                | Routes.Privacy when read -> Some(PagesController.privacy lang)
                | Routes.LegalNotice when read -> Some(PagesController.legal lang)
                | Routes.Book when read -> Some(BookingController.form lang)
                | Routes.Book when isPost -> Some(Security.requireAntiforgery >=> BookingController.submit lang)
                | Routes.BookThanks when read -> Some(BookingController.thanks lang)
                // Journal (S1) is planned but disabled at launch: 404 (Features:Journal).
                | Routes.Journal -> None
                | _ -> None

            match handler with
            | Some h -> h next ctx
            | None -> skipPipeline

/// Antiforgery on every unsafe request of the admin area.
let private csrfPipeline = pipeline { plug Security.requireAntiforgery }

/// Everything except the login page requires the admin cookie.
let private adminPipeline =
    pipeline { requires_authentication (redirectTo false "/admin/connexion") }

// Saturn `router` (with getf/postf) rather than `controller { }`: controllers impose
// English segments (/add, /:id/edit) that do not match the French routes of §5.4.
let private adminProtected =
    router {
        pipe_through adminPipeline
        pipe_through csrfPipeline
        get "" (redirectTo false "/admin/demandes")
        get "/" (redirectTo false "/admin/demandes")
        post "/deconnexion" AuthController.logout

        get "/demandes" RequestsController.index
        get "/demandes/export.csv" RequestsController.export
        getf "/demandes/%d" RequestsController.show
        postf "/demandes/%d" RequestsController.update
        postf "/demandes/%d/supprimer" RequestsController.delete

        get "/histoires" StoriesController.index
        get "/histoires/ajouter" StoriesController.addForm
        post "/histoires/ajouter" StoriesController.create
        getf "/histoires/%d/modifier" StoriesController.edit
        postf "/histoires/%d/modifier" StoriesController.update
        postf "/histoires/%d/publier" StoriesController.publish
        postf "/histoires/%d/depublier" StoriesController.unpublish
        postf "/histoires/%d/vedette" StoriesController.toggleFeatured
        postf "/histoires/%d/supprimer" StoriesController.delete
        postf "/histoires/%d/monter" (StoriesController.move -1)
        postf "/histoires/%d/descendre" (StoriesController.move 1)
        postf "/histoires/%d/images" StoriesController.upload
        postf "/histoires/%d/images/textes" StoriesController.saveImageTexts
        postf "/histoires/%d/couverture/%d" StoriesController.setCover

        postf "/images/%d" ImagesController.update
        postf "/images/%d/monter" (ImagesController.move -1)
        postf "/images/%d/descendre" (ImagesController.move 1)
        postf "/images/%d/supprimer" ImagesController.delete

        get "/temoignages" TestimonialsController.index
        get "/temoignages/ajouter" TestimonialsController.addForm
        post "/temoignages/ajouter" TestimonialsController.create
        getf "/temoignages/%d/modifier" TestimonialsController.edit
        postf "/temoignages/%d/modifier" TestimonialsController.update
        postf "/temoignages/%d/photo" TestimonialsController.uploadPhoto
        postf "/temoignages/%d/supprimer" TestimonialsController.delete

        get "/tarifs" PricesController.index
        post "/tarifs" PricesController.save
        post "/tarifs/valider" PricesController.validate

        get "/images-du-site" SiteImagesController.index
        post "/images-du-site" SiteImagesController.upload
        post "/images-du-site/retirer" SiteImagesController.remove
    }

let private adminRouter =
    router {
        pipe_through csrfPipeline
        get "/connexion" AuthController.loginForm
        post "/connexion" AuthController.loginSubmit
        forward "" adminProtected
    }

let private systemRouter =
    router {
        get "/healthz" HomeController.health
        get "/sitemap.xml" SeoController.sitemap
        get "/robots.txt" SeoController.robots
        forward "/admin" adminRouter
    }

let app: HttpHandler = choose [ systemRouter; publicSite; Common.notFound ]
