/// Portfolio: all sessions, one category, one story (R.8 §6-8).
module ChoukStudio.Web.Views.SessionsViews

open System
open Giraffe.ViewEngine
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web
open ChoukStudio.Web.I18n
open ChoukStudio.Web.Views.ViewModel
open ChoukStudio.Web.Views.Components

let index (ctx: ViewCtx) (cards: StoryCardModel list) : XmlNode list =
    let lang = ctx.Lang

    [ section [ _class "section page-head" ] [
          sectionTitle "h1" ctx.T.NavSessions (Content.sessionsIntro lang)
          categoryFilters ctx None
      ]
      section [ _class "section section--tight" ] [
          if List.isEmpty cards then
              p [ _class "empty-note" ] [ str (Content.sessionsEmpty lang) ]
          else
              storiesHeading ctx
              storyGridTop ctx cards
      ]
      finalBanner ctx (Content.finalQuestion lang) (Routes.path lang Routes.Book) ctx.T.CtaBook ]

let category
    (ctx: ViewCtx)
    (c: SessionCategory)
    (cards: StoryCardModel list)
    (testimonialItems: (TestimonialRow * Pic option) list)
    : XmlNode list =
    let lang = ctx.Lang
    let text = Content.category lang c
    let bookHref = Routes.path lang Routes.Book + "?type=" + typeQueryValue lang c

    [ div [ _class "section sticky-layout" ] [
          div [ _class "sticky-layout__aside" ] [
              div [ _class "sticky-layout__inner" ] [
                  breadcrumb ctx [ ctx.T.NavSessions, Some(Routes.path lang Routes.Sessions); categoryName lang c, None ]
                  header [ _class "duo" ] [
                      h1 [ _class "duo__caps" ] [ str (categoryName lang c) ]
                      p [ _class "duo__italic" ] [ str (tr lang "Séances photo à Montréal" "Photo sessions in Montréal") ]
                  ]
                  p [ _class "t-lead" ] [ str text.Lead ]
                  ul [ _class "dash-list" ] [ for b in text.Bullets do li [] [ str b ] ]
                  ctaArrow "" bookHref (ctaBookCategory lang c)
              ]
          ]
          div [ _class "sticky-layout__rule"; attr "aria-hidden" "true" ] []
          div [ _class "sticky-layout__main" ] [
              categoryFilters ctx (Some c)
              if List.isEmpty cards then
                  p [ _class "empty-note" ] [ str (Content.sessionsEmpty lang) ]
              else
                  storiesHeading ctx
                  // First row (2 cards) not lazy: below the intro on mobile, so no fetchpriority.
                  div [ _class "story-grid story-grid--two" ] [
                      for i, card in List.indexed cards do
                          storyCardWith ctx (fun o -> { o with Eager = (i < 2) }) card
                  ]
          ]
      ]
      testimonials ctx testimonialItems
      finalBanner ctx (Content.finalQuestion lang) bookHref (ctaBookCategory lang c) ]

type StoryModel =
    { Story: StoryRow
      Images: Pic list
      Previous: StoryRow option
      Next: StoryRow option }

let private paragraphs (text: string) =
    text.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
    |> List.ofArray

let story (ctx: ViewCtx) (m: StoryModel) : XmlNode list =
    let lang = ctx.Lang
    let s = m.Story
    let c = StoryRow.category s
    let number = storyNumber s
    let title = tr lang s.TitleFr s.TitleEn
    let bookHref = Routes.path lang Routes.Book + "?type=" + typeQueryValue lang c

    let label =
        [ categoryName lang c
          if not (String.IsNullOrWhiteSpace s.Location) then s.Location ]
        |> String.concat " · "

    let storyLink (other: StoryRow) =
        Routes.path lang (Routes.Story(StoryRow.category other, StoryRow.slug lang other))

    let sizesHalf = "(min-width: 768px) 45vw, 100vw"
    let sizesFull = "(min-width: 1440px) 1360px, 100vw"

    [ article [ _class "story" ] [
          div [ _class "section story-head" ] [
              breadcrumb
                  ctx
                  [ ctx.T.NavSessions, Some(Routes.path lang Routes.Sessions)
                    categoryName lang c, Some(Routes.path lang (Routes.Category c))
                    "N° " + number, None ]
              div [ _class "story-head__grid" ] [
                  p [ _class "story-head__num" ] [ span [ _class "num-prefix" ] [ str "N°" ]; str (" " + number) ]
                  div [ _class "story-head__text" ] [
                      p [ _class "story-head__label" ] [ str label ]
                      h1 [ _class "story-head__title" ] [ str title ]
                      for para in paragraphs (tr lang s.BodyFr s.BodyEn) do p [ _class "t-lead" ] [ str para ]
                      match s.SessionDate with
                      | Some d -> p [ _class "story-head__date" ] [ str (monthYear lang d) ]
                      | None -> ()
                  ]
              ]
          ]
          div [ _class "mosaic" ] [
              // The first image is the LCP (fetchpriority high, not lazy, no fade). Its pair
              // stays lazy: on mobile it sits below the fold and, loaded eagerly, it took half of
              // the bandwidth from the LCP image (Lighthouse mobile measured, 06-optimisation.md).
              for i, row in List.indexed (Mosaic.layout Pic.isLandscape m.Images) do
                  let opts sizes ratio first =
                      { picOptions sizes ratio with Priority = (i = 0 && first) }

                  match row with
                  | Pair(a, b) ->
                      div [ _class "mosaic__pair" ] [
                          picture ctx (Some a) (opts sizesHalf "r-4-5" true)
                          picture ctx (Some b) (opts sizesHalf "r-4-5" false)
                      ]
                  | Full l -> div [ _class "mosaic__full" ] [ picture ctx (Some l) (opts sizesFull "r-3-2" true) ]
                  | Single p -> div [ _class "mosaic__single" ] [ picture ctx (Some p) (opts sizesHalf "r-4-5" true) ]
          ]
          nav [ _class "section story-nav"; attr "aria-label" (tr lang "Autres séances" "Other sessions") ] [
              div [ _class "story-nav__links" ] [
                  match m.Previous with
                  | Some prev ->
                      a [ _class "cta cta--back"; _href (storyLink prev); _rel "prev" ] [
                          arrowLeftSvg
                          span [ _class "cta__label" ] [ str ("N° " + storyNumber prev) ]
                          span [ _class "visually-hidden" ] [ str (" — " + tr lang prev.TitleFr prev.TitleEn) ]
                      ]
                  | None -> span [] []
                  match m.Next with
                  | Some next ->
                      a [ _class "cta"; _href (storyLink next); _rel "next" ] [
                          span [ _class "cta__label" ] [ str ("N° " + storyNumber next) ]
                          span [ _class "visually-hidden" ] [ str (" — " + tr lang next.TitleFr next.TitleEn) ]
                          arrowSvg
                      ]
                  | None -> span [] []
              ]
              div [ _class "cta-row cta-row--center" ] [ ctaArrow "" bookHref (ctaBookCategory lang c) ]
          ]
      ]
      finalBanner ctx (Content.finalQuestion lang) bookHref (ctaBookCategory lang c) ]
