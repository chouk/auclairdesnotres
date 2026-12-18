/// Booking request form (R.8 §11) and thank-you page.
module ChoukStudio.Web.Views.BookingViews

open System
open Giraffe.ViewEngine
open ChoukStudio.Domain
open ChoukStudio.Web
open ChoukStudio.Web.I18n
open ChoukStudio.Web.Views.ViewModel
open ChoukStudio.Web.Views.Components

type FormState =
    { Values: Map<string, string>
      Consent: bool
      Errors: FieldError list
      /// The time token was older than 2 h: the form is shown again with a message.
      Expired: bool
      CsrfField: string
      CsrfToken: string
      TimeToken: string }

let private aria name value = attr ("aria-" + name) value

let private value (s: FormState) key =
    s.Values |> Map.tryFind key |> Option.defaultValue ""

let private errorFor (s: FormState) field =
    s.Errors |> List.tryFind (fun e -> e.Field = field)

let private required lang = tr lang " (obligatoire)" " (required)"

/// Ids of the first focusable control of each field (error summary links).
let private anchorOf field =
    match field with
    | "sessionType" -> "f-sessionType-family"
    | other -> "f-" + other

let private describedBy (s: FormState) field hasHelp =
    [ (if hasHelp then Some("h-" + field) else None)
      (if (errorFor s field).IsSome then Some("e-" + field) else None) ]
    |> List.choose id
    |> String.concat " "

let private errorText (ctx: ViewCtx) (s: FormState) field =
    match errorFor s field with
    | Some e ->
        p [ _class "field__error"; _id ("e-" + field) ] [
            span [ _class "visually-hidden" ] [ str (tr ctx.Lang "Erreur : " "Error: ") ]
            str (fieldError ctx.Lang e.Key)
        ]
    | None -> rawText ""

let private textField (ctx: ViewCtx) (s: FormState) (field: string) (inputType: string) (isRequired: bool) (maxLength: int) (autocomplete: string) (help: string option) =
    let invalid = (errorFor s field).IsSome
    let described = describedBy s field help.IsSome

    div [ _class (if invalid then "field field--invalid" else "field") ] [
        label [ _for ("f-" + field); _class "field__label" ] [
            str (fieldLabel ctx.Lang field)
            if isRequired then span [ _class "field__req" ] [ str (required ctx.Lang) ]
        ]
        input (
            [ _type inputType
              _id ("f-" + field)
              _name field
              _value (value s field)
              attr "maxlength" (string maxLength)
              attr "autocomplete" autocomplete
              _class "field__input" ]
            @ (if isRequired then [ attr "required" "required" ] else [])
            @ (if invalid then [ aria "invalid" "true" ] else [])
            @ (if described <> "" then [ aria "describedby" described ] else [])
        )
        match help with
        | Some h -> p [ _class "field__help"; _id ("h-" + field) ] [ str h ]
        | None -> ()
        errorText ctx s field
    ]

let private radioGroup (ctx: ViewCtx) (s: FormState) (field: string) (legendText: string) (isRequired: bool) (options: (string * string) list) =
    let invalid = (errorFor s field).IsSome
    let current = value s field

    fieldset [ _class (if invalid then "field field--choices field--invalid" else "field field--choices")
               if invalid then aria "describedby" ("e-" + field) ] [
        legend [ _class "field__label" ] [
            str legendText
            if isRequired then span [ _class "field__req" ] [ str (required ctx.Lang) ]
        ]
        div [ _class "pills" ] [
            for (code, label') in options do
                let id = sprintf "f-%s-%s" field code

                div [ _class "pill" ] [
                    input (
                        [ _type "radio"; _id id; _name field; _value code; _class "pill__input" ]
                        @ (if current = code then [ attr "checked" "checked" ] else [])
                        @ (if isRequired then [ attr "required" "required" ] else [])
                    )
                    label [ _for id; _class "pill__label" ] [ str label' ]
                ]
        ]
        errorText ctx s field
    ]

let private selectField (ctx: ViewCtx) (s: FormState) (field: string) (labelText: string) (options: (string * string) list) =
    let current = value s field

    div [ _class "field" ] [
        label [ _for ("f-" + field); _class "field__label" ] [ str labelText ]
        select [ _id ("f-" + field); _name field; _class "field__input field__select" ] [
            for (code, label') in options do
                option ([ _value code ] @ (if current = code then [ attr "selected" "selected" ] else [])) [ str label' ]
        ]
    ]

let form (ctx: ViewCtx) (s: FormState) : XmlNode list =
    let lang = ctx.Lang
    let hasErrors = not (List.isEmpty s.Errors)

    [ section [ _class "section page-head page-head--narrow" ] [
          sectionTitle "h1" ctx.T.NavBook (Content.bookingTitle lang)
          p [ _class "t-lead" ] [ str (Content.bookingLead lang) ]
      ]
      section [ _class "section section--creme booking" ] [
          form [ _class "booking__form"; _method "post"; _action (Routes.path lang Routes.Book); attr "novalidate" "novalidate"; attr "data-booking-form" "" ] [
              if s.Expired then
                  div [ _class "notice"; attr "role" "status" ] [
                      p [] [ str (tr lang "Le formulaire est resté ouvert longtemps. Vos réponses sont conservées : vérifiez-les puis envoyez à nouveau." "The form stayed open for a long time. Your answers are kept: please check them and send again.") ]
                  ]
              if hasErrors then
                  div [ _class "error-summary"; _tabindex "-1"; attr "role" "alert"; aria "labelledby" "erreurs-titre"; attr "data-error-summary" "" ] [
                      h2 [ _id "erreurs-titre"; _class "error-summary__title" ] [
                          str (tr lang (sprintf "Le formulaire contient %d erreur%s" s.Errors.Length (if s.Errors.Length > 1 then "s" else "")) (sprintf "The form has %d error%s" s.Errors.Length (if s.Errors.Length > 1 then "s" else "")))
                      ]
                      ul [] [
                          for e in s.Errors do
                              li [] [ a [ _href ("#" + anchorOf e.Field) ] [ str (fieldLabel lang e.Field + " : " + fieldError lang e.Key) ] ]
                      ]
                  ]

              input [ _type "hidden"; _name s.CsrfField; _value s.CsrfToken ]
              input [ _type "hidden"; _name "ts"; _value s.TimeToken ]

              // Honeypot: off-screen for humans, filled by bots (architecture §8.2).
              div [ _class "hp"; aria "hidden" "true" ] [
                  label [ _for "f-website" ] [ str (tr lang "Ne pas remplir ce champ" "Leave this field empty") ]
                  input [ _type "text"; _id "f-website"; _name "website"; _tabindex "-1"; attr "autocomplete" "off" ]
              ]

              textField ctx s "fullName" "text" true Booking.maxNameLength "name" None
              div [ _class "field-row" ] [
                  textField ctx s "email" "email" true 254 "email" None
                  textField ctx s "phone" "tel" false 40 "tel" (Some(tr lang "Facultatif, si vous préférez un appel." "Optional, if you prefer a call."))
              ]
              radioGroup ctx s "sessionType" (fieldLabel lang "sessionType") true (sessionTypeOptions lang)
              textField ctx s "peopleCount" "text" false Booking.maxShortText "off" (Some(tr lang "Par exemple : 2 adultes et 2 enfants de 3 et 6 ans. L’âge approximatif suffit." "For example: 2 adults and 2 children aged 3 and 6. Approximate ages are enough."))
              textField ctx s "preferredPeriod" "text" true Booking.maxShortText "off" (Some(tr lang "Une date, un mois ou simplement « flexible »." "A date, a month or simply “flexible”."))
              radioGroup ctx s "preferredMoment" (tr lang "Moment préféré" "Preferred time") false (momentOptions lang)
              radioGroup ctx s "locationType" (tr lang "Lieu envisagé" "Location") false (locationOptions lang)
              textField ctx s "locationDetail" "text" false Booking.maxShortText "off" (Some(tr lang "Un parc, un quartier, votre domicile…" "A park, a neighbourhood, your home…"))
              div [ _class "field-row" ] [
                  selectField ctx s "budgetRange" (tr lang "Budget approximatif" "Approximate budget") (budgetOptions lang)
                  selectField ctx s "source" (tr lang "Comment avez-vous connu Au Clair des Nôtres ?" "How did you hear about Au Clair des Nôtres?") (sourceOptions lang)
              ]

              let messageInvalid = (errorFor s "message").IsSome

              div [ _class (if messageInvalid then "field field--invalid" else "field") ] [
                  label [ _for "f-message"; _class "field__label" ] [
                      str (fieldLabel lang "message")
                      span [ _class "field__req" ] [ str (required lang) ]
                  ]
                  textarea (
                      [ _id "f-message"; _name "message"; attr "rows" "6"; attr "maxlength" (string Booking.maxMessageLength); attr "required" "required"; _class "field__input field__textarea"; aria "describedby" (describedBy s "message" true) ]
                      @ (if messageInvalid then [ aria "invalid" "true" ] else [])
                  ) [ str (value s "message") ]
                  p [ _class "field__help"; _id "h-message" ] [
                      str (tr lang "Ce que vous aimeriez garder de ce moment, vos questions. N’indiquez pas de renseignements sensibles (santé, par exemple)." "What you would like to keep from this moment, your questions. Please don’t include sensitive information (health, for example).")
                  ]
                  errorText ctx s "message"
              ]

              let consentInvalid = (errorFor s "consent").IsSome

              div [ _class (if consentInvalid then "field field--consent field--invalid" else "field field--consent") ] [
                  input (
                      [ _type "checkbox"; _id "f-consent"; _name "consent"; _value "true"; attr "required" "required"; _class "consent__input" ]
                      @ (if s.Consent then [ attr "checked" "checked" ] else [])
                      @ (if consentInvalid then [ aria "invalid" "true"; aria "describedby" "e-consent" ] else [])
                  )
                  label [ _for "f-consent"; _class "consent__label" ] [
                      str (tr lang "J’accepte que Chouk Studio utilise ces renseignements pour répondre à ma demande et organiser la séance, selon la " "I agree that Chouk Studio may use this information to answer my request and organize the session, as described in the ")
                      a [ _href (Routes.path lang Routes.Privacy); _class "inline-link" ] [ str (tr lang "politique de confidentialité" "privacy policy") ]
                      str "."
                      span [ _class "field__req" ] [ str (required lang) ]
                  ]
                  errorText ctx s "consent"
              ]

              button [ _type "submit"; _class "btn-submit"; attr "data-sending" (tr lang "Envoi…" "Sending…") ] [
                  span [ _class "btn-submit__label" ] [ str (tr lang "Envoyer ma demande" "Send my request") ]
                  arrowSvg
              ]
          ]
      ] ]

let thanks (ctx: ViewCtx) : XmlNode list =
    let lang = ctx.Lang

    [ section [ _class "section" ] [
          div [ _class "solid-block" ] [
              h1 [ _class "solid-block__title" ] [ str (Content.thanksTitle lang) ]
              for para in Content.thanksBody lang do p [] [ str para ]
          ]
          div [ _class "cta-row cta-row--center" ] [
              ctaArrow "" (Routes.path lang Routes.Experience) ctx.T.CtaExperience
              ctaArrow "" (Routes.path lang Routes.Sessions) ctx.T.CtaSeeSessions
          ]
      ] ]
