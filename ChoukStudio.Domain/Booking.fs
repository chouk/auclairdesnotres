namespace ChoukStudio.Domain

open System
open System.Text.RegularExpressions

/// Raw values posted by the booking form (all strings, as received).
type BookingForm =
    { FullName: string
      Email: string
      Phone: string
      SessionType: string
      PeopleCount: string
      PreferredPeriod: string
      PreferredMoment: string
      LocationType: string
      LocationDetail: string
      BudgetRange: string
      Source: string
      Message: string
      Consent: bool }

/// A booking request that passed validation, ready to be stored.
type ValidBookingRequest =
    { FullName: string
      Email: string
      Phone: string option
      SessionType: SessionType
      PeopleCount: string option
      PreferredPeriod: string
      PreferredMoment: PreferredMoment option
      LocationType: LocationType option
      LocationDetail: string option
      BudgetRange: string option
      Source: string option
      Message: string
      Lang: Lang }

/// Field-level validation error. The Web layer translates the key into FR/EN.
type FieldError = { Field: string; Key: string }

module Booking =
    let maxNameLength = 120
    let maxShortText = 200
    let maxMessageLength = 4000

    /// Codes offered by the optional "budget" and "source" drop-downs. The server accepts
    /// only these (or nothing): a select is no guarantee against a forged POST (BUG-04).
    let budgetCodes = [ "under_300"; "300_450"; "450_600"; "over_600"; "unknown" ]
    let sourceCodes = [ "google"; "instagram"; "facebook"; "word_of_mouth"; "other" ]

    let private emailPattern =
        Regex(@"^[^@\s]+@[^@\s]+\.[^@\s]{2,}$", RegexOptions.Compiled ||| RegexOptions.CultureInvariant)

    let private clean (value: string) =
        if isNull value then "" else value.Trim()

    let private optional (value: string) =
        let v = clean value
        if v = "" then None else Some v

    let parseSessionType =
        function
        | "family" -> Some(CategorySession Family)
        | "couple" -> Some(CategorySession Couple)
        | "portrait" -> Some(CategorySession ArtisticPortrait)
        | "other" -> Some OtherSession
        | _ -> None

    let private parseMoment =
        function
        | "weekday_evening" -> Some WeekdayEvening
        | "weekend" -> Some Weekend
        | "any" -> Some NoPreference
        | _ -> None

    let private parseLocation =
        function
        | "outdoor" -> Some Outdoor
        | "home" -> Some AtHome
        | "unknown" -> Some Undecided
        | _ -> None

    /// Pure server-side validation (client-side checks are only a convenience).
    let validate (lang: Lang) (form: BookingForm) : Result<ValidBookingRequest, FieldError list> =
        let name = clean form.FullName
        let email = clean form.Email
        let period = clean form.PreferredPeriod
        let message = clean form.Message
        let sessionType = parseSessionType (clean form.SessionType)

        let tooLong field max (value: string) =
            if value.Length > max then [ { Field = field; Key = "too_long" } ] else []

        let notInList field (codes: string list) (value: string) =
            let v = clean value
            if v <> "" && not (List.contains v codes) then [ { Field = field; Key = "invalid_choice" } ] else []

        let errors =
            [ if name = "" then { Field = "fullName"; Key = "required" }
              yield! tooLong "fullName" maxNameLength name
              if email = "" then { Field = "email"; Key = "required" }
              elif email.Length > 254 || not (emailPattern.IsMatch email) then { Field = "email"; Key = "invalid_email" }
              if sessionType.IsNone then { Field = "sessionType"; Key = "required" }
              if period = "" then { Field = "preferredPeriod"; Key = "required" }
              yield! tooLong "preferredPeriod" maxShortText period
              if message = "" then { Field = "message"; Key = "required" }
              yield! tooLong "message" maxMessageLength message
              yield! tooLong "phone" 40 (clean form.Phone)
              yield! tooLong "locationDetail" maxShortText (clean form.LocationDetail)
              yield! tooLong "peopleCount" maxShortText (clean form.PeopleCount)
              yield! notInList "budgetRange" budgetCodes form.BudgetRange
              yield! notInList "source" sourceCodes form.Source
              if not form.Consent then { Field = "consent"; Key = "consent_required" } ]

        match errors, sessionType with
        | [], Some st ->
            Ok
                { FullName = name
                  Email = email
                  Phone = optional form.Phone
                  SessionType = st
                  PeopleCount = optional form.PeopleCount
                  PreferredPeriod = period
                  PreferredMoment = parseMoment (clean form.PreferredMoment)
                  LocationType = parseLocation (clean form.LocationType)
                  LocationDetail = optional form.LocationDetail
                  BudgetRange = optional form.BudgetRange
                  Source = optional form.Source
                  Message = message
                  Lang = lang }
        | errs, _ -> Error errs
