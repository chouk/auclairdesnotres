module ChoukStudio.Web.Views.HomeViews

open Giraffe.ViewEngine
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web
open ChoukStudio.Web.I18n
open ChoukStudio.Web.Views.ViewModel
open ChoukStudio.Web.Views.Components

type HomeModel =
    { Featured: StoryCardModel list
      /// The three most recently published stories, shown as cards in "Recent sessions".
      Latest: StoryCardModel list
      /// Photos from recent sessions (covers excluded), fallback for the "How it works" cards.
      SessionPhotos: Pic list
      /// Photo pool of the opening mosaic (published sessions, no duplicates).
      Mosaic: Pic list
      Prices: PriceRow list
      Testimonials: (TestimonialRow * Pic option) list }

/// Data of the opening mosaic for mosaic.js: the CSP forbids inline scripts that run,
/// but a JSON data block is not executed. System.Text.Json escapes "<" so the block
/// cannot be closed early by an alt text.
let private mosaicData (ctx: ViewCtx) (pics: Pic list) =
    let srcset (p: Pic) ext =
        p.Variants |> List.map (fun w -> sprintf "%s %dw" (ctx.ImageUrl p.Key w ext) w) |> String.concat ", "

    pics
    |> List.filter (fun p -> not (List.isEmpty p.Variants))
    |> List.map (fun p ->
        let fallback =
            p.Variants |> List.filter (fun w -> w <= 800) |> List.tryLast |> Option.defaultValue (List.head p.Variants)

        {| w = p.Width
           h = p.Height
           bg = p.Dominant
           alt = (if ctx.Lang = Fr then Typography.french p.Alt else p.Alt)
           src = ctx.ImageUrl p.Key fallback ".jpg"
           avif = (if p.HasAvif then srcset p ".avif" else "")
           webp = srcset p ".webp"
           jpg = srcset p ".jpg"
           mw = List.max p.Variants
           fp = p.Focal |> List.map (fun (x, y, sz, score) -> [| x; y; sz; score |]) |})
    |> System.Text.Json.JsonSerializer.Serialize

let page (ctx: ViewCtx) (m: HomeModel) : XmlNode list =
    let lang = ctx.Lang
    let t = ctx.T

    // Opening diptych (R.9): site images first, then featured covers, then neutral placeholders.
    let fallback i =
        m.Featured |> List.tryItem i |> Option.bind (fun c -> c.Cover)

    let left =
        ViewCtx.siteImage SiteSettings.heroLeft ctx |> Option.orElse (fallback 0)

    let right =
        ViewCtx.siteImage SiteSettings.heroRight ctx |> Option.orElse (fallback 1)

    // "How it works" cards: the admin's photo for each step, else a photo from a recent session.
    let processPhotos =
        SiteSettings.processSteps
        |> List.mapi (fun i key -> ViewCtx.siteImage key ctx |> Option.orElse (List.tryItem i m.SessionPhotos))

    let diptych =
        div [ _class "hero__diptych" ] [
            div [ _class "hero__item" ] [
                picture ctx left { picOptions "(min-width: 768px) 50vw, 100vw" "r-4-5" with Priority = true }
            ]
            div [ _class "hero__item hero__item--second"; attr "data-no-fade" "" ] [
                picture ctx right (picOptions "50vw" "r-4-5")
            ]
        ]

    let introTitle =
        h1 [ _class "intro__title" ] [
            span [ _class "duo__caps" ] [ str (Content.homeKicker lang) ]
            span [ _class "t-display" ] [ str (Content.homeHeadline lang) ]
        ]

    let introText (extra: string) =
        div [ _class ("intro__text " + extra) ] [
            p [ _class "t-lead" ] [ str (Content.homeIntro lang) ]
            div [ _class "cta-row" ] [
                ctaArrow "" (Routes.path lang Routes.Sessions) t.CtaSeeSessions
                ctaArrow "" (Routes.path lang Routes.About) t.CtaMeet
            ]
        ]

    [ if List.length m.Mosaic >= 6 then
          // Opening mosaic over the whole first screen: mosaic.js cuts it into a new uneven
          // grid on every visit and fills it with photos that never repeat (small cells are
          // framed closer on the face or detail found by ImageProcessing.focalPoints).
          // The banner (headline, intro, links) sits on top of it, in a white card.
          section [ _class "home-mosaic"; attr "data-hero" ""; attr "data-mosaic" "" ] [
              script [ _type "application/json"; attr "data-mosaic-photos" "" ] [ rawText (mosaicData ctx m.Mosaic) ]
              div [ _class "home-mosaic__grid"; attr "role" "list"; attr "aria-label" t.SiteName ] []
              noscript [] [ diptych ]
              div [ _class "home-mosaic__banner" ] [ introTitle; introText "" ]
          ]
      else
          section [ _class "hero"; attr "data-hero" "" ] [ diptych ]
          section [ _class "section intro" ] [ introTitle; introText "reveal" ]

      section [ _class "section section--rule"; attr "aria-labelledby" "seances-titre" ] [
          header [ _class "duo" ] [
              h2 [ _class "duo__caps"; _id "seances-titre" ] [ str (Content.homeStoriesTitle lang) ]
              p [ _class "duo__italic" ] [ str (Content.homeStoriesSubtitle lang) ]
          ]
          if List.isEmpty m.Latest then
              p [ _class "empty-note" ] [ str (Content.homeEmptyStories lang) ]
          else
              storyGrid ctx (m.Latest |> List.truncate 3)
          div [ _class "cta-row" ] [ ctaArrow "" (Routes.path lang Routes.Sessions) t.CtaSeeSessions ]
      ]

      section [ _class "section section--rule process-section"; attr "aria-labelledby" "processus-titre" ] [
          header [ _class "duo" ] [
              h2 [ _class "duo__caps"; _id "processus-titre" ] [ str (Content.homeProcessTitle lang) ]
              p [ _class "duo__italic" ] [ str (Content.homeProcessSubtitle lang) ]
          ]
          processBlock ctx processPhotos
          div [ _class "cta-row" ] [ ctaArrow "" (Routes.path lang Routes.Experience) t.CtaExperience ]
      ]

      // The single solid sapin block of the page (R.2 usage 6).
      section [ _class "section pricing-home"; attr "aria-labelledby" "tarifs-titre" ] [
          header [ _class "duo duo--light" ] [
              h2 [ _class "duo__caps"; _id "tarifs-titre" ] [ str (Content.homePricingTitle lang) ]
              p [ _class "duo__italic" ] [ str (Content.homePricingSubtitle lang) ]
          ]
          pricing ctx true m.Prices
          div [ _class "pricing-home__note" ] [ pricingNote ctx ]
          div [ _class "cta-row" ] [ ctaArrow "cta--light" (Routes.path lang Routes.Pricing) t.CtaPricing ]
      ]

      testimonials ctx m.Testimonials

      finalBanner ctx (Content.finalQuestion lang) (Routes.path lang Routes.Book) t.CtaBook ]
