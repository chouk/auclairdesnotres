module ChoukStudio.Web.Views.PagesViews

open System
open Giraffe.ViewEngine
open ChoukStudio.Domain
open ChoukStudio.Data
open ChoukStudio.Web
open ChoukStudio.Web.I18n
open ChoukStudio.Web.Views.ViewModel
open ChoukStudio.Web.Views.Components

let private finalBook (ctx: ViewCtx) =
    finalBanner ctx (Content.finalQuestion ctx.Lang) (Routes.path ctx.Lang Routes.Book) ctx.T.CtaBook

// ---------------------------------------------------------------- L'expérience

let experience (ctx: ViewCtx) : XmlNode list =
    let lang = ctx.Lang

    [ div [ _class "section sticky-layout" ] [
          div [ _class "sticky-layout__aside" ] [
              div [ _class "sticky-layout__inner" ] [
                  sectionTitle "h1" ctx.T.NavExperience (tr lang "De la demande à la galerie" "From request to gallery")
                  p [ _class "t-lead" ] [ str (Content.experienceLead lang) ]
                  ctaArrow "" (Routes.path lang Routes.Book) ctx.T.CtaBook
              ]
          ]
          div [ _class "sticky-layout__rule"; attr "aria-hidden" "true" ] []
          div [ _class "sticky-layout__main" ] [
              ol [ _class "steps" ] [
                  for (num, title, paras) in Content.experienceSteps lang do
                      li [ _class "steps__item reveal" ] [
                          p [ _class "process__num" ] [ str num ]
                          h2 [ _class "steps__title" ] [ str title ]
                          for para in paras do p [] [ str para ]
                      ]
              ]
              section [ _class "receive"; attr "aria-labelledby" "recevez" ] [
                  h2 [ _class "duo__caps"; _id "recevez" ] [ str (Content.experienceReceiveTitle lang) ]
                  ul [ _class "dash-list" ] [ for item in Content.experienceReceive lang do li [] [ str item ] ]
                  div [ _class "cta-row" ] [
                      ctaArrow "" (Routes.path lang Routes.Pricing) ctx.T.CtaPricing
                      ctaArrow "" (Routes.path lang Routes.Faq) (tr lang "Questions fréquentes" "Frequently asked questions")
                  ]
              ]
          ]
      ]
      finalBook ctx ]

// ---------------------------------------------------------------- Tarifs

let pricingPage (ctx: ViewCtx) (prices: PriceRow list) : XmlNode list =
    let lang = ctx.Lang

    [ section [ _class "section page-head" ] [
          sectionTitle "h1" ctx.T.NavPricing (tr lang "Prix de départ" "Starting prices")
          p [ _class "t-lead" ] [ str (Content.pricingLead lang) ]
      ]
      section [ _class "section section--creme"; attr "aria-labelledby" "grille-tarifs" ] [
          hiddenHeading "grille-tarifs" (tr lang "Tarifs par type de séance" "Prices by session type")
          pricing ctx false prices
          pricingNote ctx
      ]
      section [ _class "section" ] [
          h2 [ _class "duo__caps" ] [ str (Content.pricingExtrasTitle lang) ]
          ul [ _class "dash-list" ] [ for item in Content.pricingExtras lang do li [] [ str item ] ]
          div [ _class "cta-row" ] [
              ctaArrow "" (Routes.path lang Routes.Experience) ctx.T.CtaExperience
              ctaArrow "" (Routes.path lang Routes.Faq) (tr lang "Questions fréquentes" "Frequently asked questions")
          ]
      ]
      finalBook ctx ]

// ---------------------------------------------------------------- À propos

let about (ctx: ViewCtx) : XmlNode list =
    let lang = ctx.Lang

    [ section [ _class "section section--creme about" ] [
          div [ _class "about__grid" ] [
              div [ _class "about__media" ] [
                  picture ctx (ViewCtx.siteImage SiteSettings.aboutPortrait ctx) (picOptions "(min-width: 768px) 40vw, 100vw" "r-4-5")
              ]
              div [ _class "about__text" ] [
                  sectionTitle "h1" ctx.T.NavAbout (Content.aboutTitle lang)
                  for para in Content.aboutParagraphs lang do p [ _class "reveal" ] [ str para ]
                  h2 [ _class "duo__caps about__values-title" ] [ str (Content.aboutValuesTitle lang) ]
                  ul [ _class "dash-list" ] [ for v in Content.aboutValues lang do li [] [ str v ] ]
                  div [ _class "cta-row" ] [
                      ctaArrow "" (Routes.path lang Routes.Sessions) ctx.T.CtaSeeSessions
                      ctaArrow "" (Routes.path lang Routes.Book) ctx.T.CtaBook
                  ]
              ]
          ]
      ]
      finalBook ctx ]

// ---------------------------------------------------------------- FAQ

let faq (ctx: ViewCtx) : XmlNode list =
    let lang = ctx.Lang

    [ section [ _class "section page-head" ] [
          sectionTitle "h1" ctx.T.NavFaq (tr lang "Les questions qu’on me pose le plus souvent" "The questions I get asked most often")
      ]
      section [ _class "section section--tight" ] [
          div [ _class "faq" ] [
              for item in Content.faq lang do
                  tag "details" [ _class "faq__item"; _id item.Id ] [
                      tag "summary" [ _class "faq__q" ] [
                          span [] [ str item.Question ]
                          span [ _class "faq__icon"; attr "aria-hidden" "true" ] []
                      ]
                      div [ _class "faq__a" ] [ for para in item.Answer do p [] [ str para ] ]
                  ]
          ]
          p [ _class "faq__more" ] [
              str (tr lang "Votre question n’y est pas ? " "Your question isn’t here? ")
              a [ _href (Routes.path lang Routes.Book); _class "inline-link" ] [ str (tr lang "Écrivez-moi par le formulaire de demande." "Write to me through the request form.") ]
          ]
      ]
      finalBook ctx ]

// ---------------------------------------------------------------- Legal pages

let private orTodo lang (value: string) =
    if String.IsNullOrWhiteSpace value then
        tr lang "[à compléter avant la mise en ligne]" "[to be completed before launch]"
    else
        value

let private legalSection (title: string) (paras: XmlNode list) =
    section [ _class "legal__section" ] (h2 [ _class "legal__title" ] [ str title ] :: paras)

let privacy (ctx: ViewCtx) : XmlNode list =
    let lang = ctx.Lang
    let b = ctx.Settings.Business
    let pv = ctx.Settings.Privacy
    let t lang fr en = p [] [ str (tr lang fr en) ]
    let owner = orTodo lang b.OwnerName
    let email = orTodo lang b.ContactEmail

    [ section [ _class "section page-head" ] [
          sectionTitle "h1" (tr lang "Politique de confidentialité" "Privacy policy") (tr lang "Vos renseignements, en termes simples" "Your information, in plain terms")
          p [ _class "legal__version" ] [ str (tr lang ("Version du " + pv.PolicyVersion) ("Version of " + pv.PolicyVersion)) ]
      ]
      section [ _class "section section--tight legal" ] [
          legalSection
              (tr lang "Responsable de la protection des renseignements personnels" "Person in charge of the protection of personal information")
              [ t lang (sprintf "Chouk Studio, Montréal (Québec). Responsable : %s. Pour toute question ou demande : %s." owner email) (sprintf "Chouk Studio, Montréal (Québec). Person in charge: %s. For any question or request: %s." owner email) ]
          legalSection
              (tr lang "Renseignements recueillis" "Information collected")
              [ t lang "Par le formulaire de demande seulement : votre nom, votre courriel, votre téléphone (facultatif), le type de séance, le nombre de personnes (avec l’âge approximatif des enfants si vous l’indiquez), la période et le lieu souhaités, votre budget approximatif, la façon dont vous avez connu Au Clair des Nôtres et votre message. La langue de la page est enregistrée pour vous répondre dans la même langue." "Through the request form only: your name, e-mail, phone (optional), session type, number of people (with the approximate age of children if you provide it), preferred period and location, approximate budget, how you heard about Au Clair des Nôtres and your message. The page language is recorded so I can reply in the same language."
                t lang "N’indiquez pas de renseignements sensibles (santé, par exemple) dans le message." "Please do not include sensitive information (health, for example) in your message." ]
          legalSection
              (tr lang "Pourquoi" "Why")
              [ t lang "Uniquement pour répondre à votre demande, organiser la séance et vous livrer vos photos. Vos renseignements ne sont ni vendus, ni utilisés pour de la publicité." "Only to answer your request, organize the session and deliver your photos. Your information is never sold nor used for advertising." ]
          legalSection
              (tr lang "Consentement" "Consent")
              [ t lang "La case de consentement du formulaire n’est jamais cochée d’avance. La date de votre consentement et la version de cette politique sont conservées comme preuve. Vous pouvez retirer votre consentement à tout moment en m’écrivant." "The consent box on the form is never pre-checked. The date of your consent and the version of this policy are kept as proof. You can withdraw your consent at any time by writing to me." ]
          legalSection
              (tr lang "Durée de conservation" "Retention period")
              [ t
                    lang
                    (sprintf "Une demande qui n’aboutit pas à une séance est anonymisée %d mois après sa dernière mise à jour ; une demande confirmée, %d mois après. L’anonymisation efface le nom, le courriel, le téléphone, le message et les notes ; seuls restent le type de séance, la langue, la source et les dates, à des fins de statistiques." pv.RetentionMonthsUnconverted pv.RetentionMonthsConfirmed)
                    (sprintf "A request that does not lead to a session is anonymized %d months after its last update; a confirmed request, %d months after. Anonymization erases the name, e-mail, phone, message and notes; only the session type, language, source and dates remain, for statistics." pv.RetentionMonthsUnconverted pv.RetentionMonthsConfirmed) ]
          legalSection
              (tr lang "Fournisseurs" "Service providers")
              [ t lang (sprintf "Hébergement du site et de la base de données : %s. Envoi des courriels : %s. Livraison des photos : galerie en ligne d’un service spécialisé, indiqué au moment de la livraison. Lorsque des renseignements sont communiqués hors du Québec, une évaluation des facteurs relatifs à la vie privée est faite au préalable." (orTodo lang b.HostingProvider) (orTodo lang b.EmailProvider)) (sprintf "Website and database hosting: %s. E-mail delivery: %s. Photo delivery: an online gallery from a specialized service, named at delivery time. When information is transferred outside Québec, a privacy impact assessment is carried out beforehand." (orTodo lang b.HostingProvider) (orTodo lang b.EmailProvider)) ]
          legalSection
              (tr lang "Témoins (cookies) et mesure d’audience" "Cookies and analytics")
              [ t lang "Le site n’utilise que des témoins strictement nécessaires : un témoin de sécurité pour les formulaires et, pour le photographe seulement, un témoin de connexion à l’administration. Aucun outil publicitaire, aucun pixel de suivi, aucune police ni script chargé depuis un tiers." "The site only uses strictly necessary cookies: a security cookie for forms and, for the photographer only, an admin login cookie. No advertising tool, no tracking pixel, no font or script loaded from a third party." ]
          legalSection
              (tr lang "Vos droits" "Your rights")
              [ t lang "Vous pouvez demander l’accès à vos renseignements, leur rectification, leur suppression ou leur désindexation, et retirer votre consentement. Écrivez à l’adresse ci-dessus ; je réponds dans un délai de 30 jours. Vous pouvez aussi vous adresser à la Commission d’accès à l’information du Québec." "You can request access to your information, its correction, deletion or de-indexing, and withdraw your consent. Write to the address above; I reply within 30 days. You may also contact the Commission d’accès à l’information du Québec." ]
          legalSection
              (tr lang "Sécurité et incidents" "Security and incidents")
              [ t lang "Les échanges avec le site sont chiffrés, l’administration est protégée par mot de passe et les adresses IP ne sont pas conservées. En cas d’incident de confidentialité présentant un risque de préjudice sérieux, les personnes concernées et la Commission d’accès à l’information sont avisées, et l’incident est consigné dans un registre." "Exchanges with the site are encrypted, the admin area is password-protected and IP addresses are not stored. In the event of a privacy incident presenting a risk of serious injury, the people concerned and the Commission d’accès à l’information are notified, and the incident is recorded in a register." ]
          legalSection
              (tr lang "Photos de clients" "Client photos")
              [ t lang "Aucune photo de séance n’est publiée sans l’autorisation écrite des personnes photographiées, et des parents pour les enfants. Aucun prénom d’enfant n’apparaît sur le site." "No session photo is published without the written permission of the people photographed, and of the parents for children. No child’s first name appears on the site." ]
      ] ]

let legal (ctx: ViewCtx) : XmlNode list =
    let lang = ctx.Lang
    let b = ctx.Settings.Business
    let t fr en = p [] [ str (tr lang fr en) ]

    [ section [ _class "section page-head" ] [ sectionTitle "h1" (tr lang "Mentions légales" "Legal notice") "Chouk Studio" ]
      section [ _class "section section--tight legal" ] [
          legalSection
              (tr lang "Éditeur du site" "Site publisher")
              [ t (sprintf "Au Clair des Nôtres, projet de photographie de famille, de couple et de portrait artistique de Chouk Studio, %s (%s), Canada. Responsable de la publication : %s. Contact : %s." b.City b.Region (orTodo lang b.OwnerName) (orTodo lang b.ContactEmail)) (sprintf "Au Clair des Nôtres, a family, couple and artistic portrait photography project by Chouk Studio, %s (%s), Canada. Publisher: %s. Contact: %s." b.City b.Region (orTodo lang b.OwnerName) (orTodo lang b.ContactEmail)) ]
          legalSection
              (tr lang "Hébergement" "Hosting")
              [ t (sprintf "Hébergeur : %s." (orTodo lang b.HostingProvider)) (sprintf "Host: %s." (orTodo lang b.HostingProvider)) ]
          legalSection
              (tr lang "Propriété intellectuelle" "Intellectual property")
              [ t "Les photographies, textes et le logotype de ce site appartiennent à Chouk Studio. Toute reproduction sans autorisation écrite est interdite. Les personnes photographiées ont autorisé la diffusion de leurs images sur ce site." "The photographs, texts and logo on this site belong to Chouk Studio. Any reproduction without written permission is prohibited. The people photographed have authorized the publication of their images on this site."
                t "Polices : Fraunces et Lato, sous licence SIL Open Font License 1.1, hébergées sur ce site. Logo dessiné d’après Cormorant Garamond et Jost (même licence)." "Fonts: Fraunces and Lato, under the SIL Open Font License 1.1, hosted on this site. Logo drawn from Cormorant Garamond and Jost (same license)." ]
          legalSection
              (tr lang "Langue" "Language")
              [ t "Le site est offert en français et en anglais ; la version française fait foi." "The site is available in French and English; the French version prevails." ]
          legalSection
              (tr lang "Renseignements personnels" "Personal information")
              [ p [] [
                    str (tr lang "Voir la " "See the ")
                    a [ _href (Routes.path lang Routes.Privacy); _class "inline-link" ] [ str (tr lang "politique de confidentialité" "privacy policy") ]
                    str "."
                ] ]
      ] ]

// ---------------------------------------------------------------- 404

let notFound (ctx: ViewCtx) : XmlNode list =
    let lang = ctx.Lang

    [ section [ _class "section page-head not-found" ] [
          header [ _class "duo" ] [
              p [ _class "duo__caps" ] [ str (tr lang "Erreur 404" "Error 404") ]
              h1 [ _class "t-h1" ] [ str (Content.notFoundTitle lang) ]
          ]
          p [ _class "t-lead" ] [ str (Content.notFoundBody lang) ]
          div [ _class "cta-row" ] [
              ctaArrow "" (Routes.path lang Routes.Home) ctx.T.NavHome
              ctaArrow "" (Routes.path lang Routes.Sessions) ctx.T.CtaSeeSessions
              ctaArrow "" (Routes.path lang Routes.Book) ctx.T.CtaBook
          ]
      ] ]
