module ChoukStudio.Web.Views.HomeViews

open Giraffe.ViewEngine
open ChoukStudio.Data
open ChoukStudio.Web
open ChoukStudio.Web.I18n
open ChoukStudio.Web.Views.ViewModel
open ChoukStudio.Web.Views.Components

type HomeModel =
    { Featured: StoryCardModel list
      /// The three most recently published stories, shown as cards in "Recent sessions".
      Latest: StoryCardModel list
      Prices: PriceRow list
      Testimonials: (TestimonialRow * Pic option) list }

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

    [ section [ _class "hero"; attr "data-hero" "" ] [
          div [ _class "hero__diptych" ] [
              div [ _class "hero__item" ] [
                  picture ctx left { picOptions "(min-width: 768px) 50vw, 100vw" "r-4-5" with Priority = true }
              ]
              div [ _class "hero__item hero__item--second"; attr "data-no-fade" "" ] [
                  picture ctx right (picOptions "50vw" "r-4-5")
              ]
          ]
      ]

      section [ _class "section intro" ] [
          h1 [ _class "intro__title" ] [
              span [ _class "duo__caps" ] [ str (Content.homeKicker lang) ]
              span [ _class "t-display" ] [ str (Content.homeHeadline lang) ]
          ]
          div [ _class "intro__text reveal" ] [
              for para in Content.homeIntro lang do p [ _class "t-lead" ] [ str para ]
              div [ _class "cta-row" ] [
                  ctaArrow "" (Routes.path lang Routes.Sessions) t.CtaSeeSessions
                  ctaArrow "" (Routes.path lang Routes.About) t.CtaMeet
              ]
          ]
      ]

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

      section [ _class "section section--rule"; attr "aria-labelledby" "processus-titre" ] [
          header [ _class "duo" ] [
              h2 [ _class "duo__caps"; _id "processus-titre" ] [ str (Content.homeProcessTitle lang) ]
              p [ _class "duo__italic" ] [ str (Content.homeProcessSubtitle lang) ]
          ]
          processBlock ctx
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
