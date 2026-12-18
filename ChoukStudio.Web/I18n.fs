/// Interface strings (labels, buttons, e-mails). Typed F# records and exhaustive
/// matches instead of .resx: a missing translation is a compile error, never a
/// runtime blank. Editorial content (stories, testimonials, prices) lives in the
/// database with *_fr / *_en columns; long page texts are in Views/Content.fs.
module ChoukStudio.Web.I18n

open System
open System.Globalization
open ChoukStudio.Domain

/// Picks the text of the page language. French gets its typography (U+202F before ; : ! ?).
let tr (lang: Lang) (fr: string) (en: string) =
    match lang with
    | Fr -> Typography.french fr
    | En -> en

let culture =
    function
    | Fr -> CultureInfo.GetCultureInfo "fr-CA"
    | En -> CultureInfo.GetCultureInfo "en-CA"

type Texts =
    { HtmlLang: string
      OgLocale: string
      SiteName: string
      Tagline: string
      HeaderPlace: string
      HeaderAvailability: string
      NavHome: string
      NavSessions: string
      NavExperience: string
      NavPricing: string
      NavAbout: string
      NavFaq: string
      NavBook: string
      NavPrivacy: string
      NavLegal: string
      CtaBook: string
      CtaSeeSessions: string
      CtaMeet: string
      CtaExperience: string
      CtaPricing: string
      Menu: string
      Close: string
      MainNav: string
      FooterNav: string
      LanguageSwitchLabel: string
      SkipToContent: string
      ResponseDelay: string
      AreaServed: string
      MenuMention: string
      MenuPhrase: string
      FooterPhrase: string
      BackToTop: string
      PhotoComing: string
      DemoAltPrefix: string
      Breadcrumb: string
      AllSessions: string
      FilterLabel: string
      PriceFrom: string
      Previous: string
      Next: string
      TestimonialsTitle: string
      TestimonialsSubtitle: string
      Social: string
      OpensNewTab: string }

let fr: Texts =
    { HtmlLang = "fr-CA"
      OgLocale = "fr_CA"
      SiteName = "Au Clair des Nôtres"
      Tagline = "Photographe de famille, de couple et de portrait artistique à Montréal & environs"
      HeaderPlace = "MONTRÉAL & ENVIRONS"
      HeaderAvailability = "VOS MOMENTS. VOTRE HISTOIRE."
      NavHome = "Accueil"
      NavSessions = "Séances"
      NavExperience = "L’expérience"
      NavPricing = "Tarifs"
      NavAbout = "À propos"
      NavFaq = "FAQ"
      NavBook = "Réserver"
      NavPrivacy = "Confidentialité"
      NavLegal = "Mentions légales"
      CtaBook = "Réserver une séance"
      CtaSeeSessions = "Voir les séances"
      CtaMeet = "Me connaître"
      CtaExperience = "Le déroulement d’une séance"
      CtaPricing = "Voir les tarifs"
      Menu = "Menu"
      Close = "Fermer"
      MainNav = "Navigation principale"
      FooterNav = "Plan du site"
      LanguageSwitchLabel = "Français / English"
      SkipToContent = "Aller au contenu"
      ResponseDelay = "Réponse sous 48 h"
      AreaServed = "Grand Montréal"
      MenuMention = "Famille · Couple · Portrait"
      MenuPhrase = "Des séances sans poses figées, à votre rythme."
      FooterPhrase = "Famille, couple et portrait artistique, en lumière naturelle."
      BackToTop = "Haut de page"
      PhotoComing = "Photo à venir"
      DemoAltPrefix = "Image de démonstration à remplacer"
      Breadcrumb = "Fil d’Ariane"
      AllSessions = "Toutes"
      FilterLabel = "Filtrer par type de séance"
      PriceFrom = "à partir de"
      Previous = "Préc."
      Next = "Suiv."
      TestimonialsTitle = "Ils en parlent"
      TestimonialsSubtitle = "Quelques mots après la séance"
      Social = "Réseaux sociaux"
      OpensNewTab = "(nouvel onglet)" }

let en: Texts =
    { HtmlLang = "en-CA"
      OgLocale = "en_CA"
      SiteName = "Au Clair des Nôtres"
      Tagline = "Family, couple and artistic portrait photographer in Montréal & beyond"
      HeaderPlace = "Montréal & beyond"
      HeaderAvailability = "Your moments. Your story."
      NavHome = "Home"
      NavSessions = "Sessions"
      NavExperience = "The experience"
      NavPricing = "Pricing"
      NavAbout = "About"
      NavFaq = "FAQ"
      NavBook = "Book"
      NavPrivacy = "Privacy"
      NavLegal = "Legal notice"
      CtaBook = "Book a session"
      CtaSeeSessions = "See the sessions"
      CtaMeet = "Meet me"
      CtaExperience = "How a session works"
      CtaPricing = "See pricing"
      Menu = "Menu"
      Close = "Close"
      MainNav = "Main navigation"
      FooterNav = "Site map"
      LanguageSwitchLabel = "Français / English"
      SkipToContent = "Skip to content"
      ResponseDelay = "Reply within 48 h"
      AreaServed = "Greater Montréal"
      MenuMention = "Family · Couple · Portrait"
      MenuPhrase = "Unposed sessions, at your own pace."
      FooterPhrase = "Family, couple and artistic portraits, in natural light."
      BackToTop = "Back to top"
      PhotoComing = "Photo coming soon"
      DemoAltPrefix = "Demo image to be replaced"
      Breadcrumb = "Breadcrumb"
      AllSessions = "All"
      FilterLabel = "Filter by session type"
      PriceFrom = "from"
      Previous = "Prev."
      Next = "Next"
      TestimonialsTitle = "In their words"
      TestimonialsSubtitle = "A few words after the session"
      Social = "Social media"
      OpensNewTab = "(new tab)" }

let texts =
    function
    | Fr -> fr
    | En -> en

let categoryName lang category =
    match lang, category with
    | Fr, Family -> "Famille"
    | Fr, Couple -> "Couple"
    | Fr, ArtisticPortrait -> "Portrait artistique"
    | En, Family -> "Family"
    | En, Couple -> "Couple"
    | En, ArtisticPortrait -> "Artistic portrait"

/// "RÉSERVER UNE SÉANCE FAMILLE" (text-transform in CSS: written in normal case).
let ctaBookCategory lang category =
    match lang, category with
    | Fr, Family -> "Réserver une séance famille"
    | Fr, Couple -> "Réserver une séance couple"
    | Fr, ArtisticPortrait -> "Réserver un portrait artistique"
    | En, Family -> "Book a family session"
    | En, Couple -> "Book a couple session"
    | En, ArtisticPortrait -> "Book an artistic portrait"

/// Booking form "type" query value (S2): famille|couple|portrait-artistique / family|couple|artistic-portrait.
let typeQueryValue lang category =
    match lang, category with
    | Fr, Family -> "famille"
    | Fr, Couple -> "couple"
    | Fr, ArtisticPortrait -> "portrait-artistique"
    | En, Family -> "family"
    | En, Couple -> "couple"
    | En, ArtisticPortrait -> "artistic-portrait"

let parseTypeQuery lang (value: string) =
    SessionCategory.all |> List.tryFind (fun c -> typeQueryValue lang c = value)

/// Closed lists of the booking form: (stored code, label).
let sessionTypeOptions lang =
    [ for c in SessionCategory.all -> SessionCategory.code c, categoryName lang c ]
    @ [ "other", tr lang "Autre" "Other" ]

let momentOptions lang =
    [ "weekday_evening", tr lang "Soir de semaine" "Weekday evening"
      "weekend", tr lang "Fin de semaine" "Weekend"
      "any", tr lang "Indifférent" "No preference" ]

let locationOptions lang =
    [ "outdoor", tr lang "Extérieur" "Outdoors"
      "home", tr lang "À domicile" "At home"
      "unknown", tr lang "Je ne sais pas encore" "Not sure yet" ]

let budgetOptions lang =
    [ "", tr lang "Choisir (facultatif)" "Choose (optional)"
      "under_300", tr lang "Moins de 300 $" "Under $300"
      "300_450", tr lang "De 300 à 450 $" "$300 to $450"
      "450_600", tr lang "De 450 à 600 $" "$450 to $600"
      "over_600", tr lang "Plus de 600 $" "Over $600"
      "unknown", tr lang "Je ne sais pas" "Not sure" ]

let sourceOptions lang =
    [ "", tr lang "Choisir (facultatif)" "Choose (optional)"
      "google", "Google"
      "instagram", "Instagram"
      "facebook", "Facebook"
      "word_of_mouth", tr lang "Bouche-à-oreille" "Word of mouth"
      "other", tr lang "Autre" "Other" ]

let labelOf (options: (string * string) list) (code: string option) =
    match code with
    | None -> "—"
    | Some c ->
        options
        |> List.tryFind (fun (k, _) -> k = c)
        |> Option.map snd
        |> Option.defaultValue c

/// Admin is French only (concept §10).
let statusLabel =
    function
    | New -> "Nouvelle"
    | InProgress -> "En cours"
    | Confirmed -> "Confirmée"
    | Declined -> "Refusée"
    | Archived -> "Archivée"

/// "Juin 2026" / "June 2026".
let monthYear lang (date: DateOnly) =
    let s = date.ToString("MMMM yyyy", culture lang)
    string (Char.ToUpper(s[0], culture lang)) + s.Substring 1

/// Montréal local time for display (dates are stored in UTC).
let private montreal =
    try
        TimeZoneInfo.FindSystemTimeZoneById "America/Toronto"
    with _ ->
        try
            TimeZoneInfo.FindSystemTimeZoneById "Eastern Standard Time"
        with _ ->
            TimeZoneInfo.Utc

let localDateTime (value: DateTimeOffset) =
    TimeZoneInfo.ConvertTime(value, montreal).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)

/// Validation error key -> message.
let fieldError lang (key: string) =
    match lang, key with
    | Fr, "required" -> "Ce champ est obligatoire."
    | En, "required" -> "This field is required."
    | Fr, "invalid_email" -> "Entrez une adresse courriel valide, par exemple nom@exemple.com."
    | En, "invalid_email" -> "Enter a valid e-mail address, for example name@example.com."
    | Fr, "too_long" -> "Ce texte est trop long."
    | En, "too_long" -> "This text is too long."
    | Fr, "invalid_choice" -> "Choisissez une des options proposées."
    | En, "invalid_choice" -> "Choose one of the options offered."
    | Fr, "invalid_phone" -> "Entrez un numéro de téléphone valide, par exemple 514 555-0123."
    | En, "invalid_phone" -> "Enter a valid phone number, for example 514 555-0123."
    | Fr, "invalid_name" -> "Entrez votre nom avec des lettres."
    | En, "invalid_name" -> "Enter your name using letters."
    | Fr, "no_links" -> "Les liens web ne sont pas acceptés dans ce champ."
    | En, "no_links" -> "Web links are not accepted in this field."
    | Fr, "invalid_text" -> "Ce texte contient des caractères non acceptés."
    | En, "invalid_text" -> "This text contains characters that are not accepted."
    | Fr, "consent_required" -> "Votre consentement est nécessaire pour que je puisse traiter la demande."
    | En, "consent_required" -> "Your consent is required so I can process the request."
    | Fr, _ -> "Valeur invalide."
    | En, _ -> "Invalid value."

/// Field label used in the error summary.
let fieldLabel lang (field: string) =
    match lang, field with
    | Fr, "fullName" -> "Prénom et nom"
    | En, "fullName" -> "First and last name"
    | Fr, "email" -> "Courriel"
    | En, "email" -> "E-mail"
    | Fr, "phone" -> "Téléphone"
    | En, "phone" -> "Phone"
    | Fr, "sessionType" -> "Type de séance"
    | En, "sessionType" -> "Session type"
    | Fr, "peopleCount" -> "Nombre de personnes"
    | En, "peopleCount" -> "Number of people"
    | Fr, "preferredPeriod" -> "Date ou période souhaitée"
    | En, "preferredPeriod" -> "Preferred date or period"
    | Fr, "locationDetail" -> "Précision sur le lieu"
    | En, "locationDetail" -> "Location details"
    | Fr, "message" -> "Ce qui compte pour vous"
    | En, "message" -> "What matters to you"
    | Fr, "budgetRange" -> "Budget approximatif"
    | En, "budgetRange" -> "Approximate budget"
    | Fr, "source" -> "Comment avez-vous connu Au Clair des Nôtres ?"
    | En, "source" -> "How did you hear about Au Clair des Nôtres?"
    | Fr, "consent" -> "Consentement"
    | En, "consent" -> "Consent"
    | _, other -> other
