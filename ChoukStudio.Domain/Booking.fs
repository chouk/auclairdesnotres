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

    /// Practical e-mail check: a usual local part (letters, digits and . _ % + ' -), one @,
    /// then dot-separated domain labels (letters, accents allowed, digits, inner hyphens)
    /// ending in a 2+ letter extension. No quotes, commas, angle brackets or spaces, so a
    /// single address only, never "a@b.com, other@c.com" or a display name.
    let private emailPattern =
        Regex(
            @"^[\p{L}\p{N}](?:[\p{L}\p{N}._%+'-]{0,62}[\p{L}\p{N}_%+'-])?@(?:[\p{L}\p{N}](?:[\p{L}\p{N}-]{0,61}[\p{L}\p{N}])?\.)+\p{L}{2,24}$",
            RegexOptions.Compiled ||| RegexOptions.CultureInvariant
        )

    /// Phone as people type it: digits, spaces, + ( ) . - and an optional extension
    /// ("poste 12", "ext. 12", "x12"); between 7 and 15 digits before the extension.
    let private phonePattern =
        Regex(
            @"^\+?[\d\s().-]{7,25}(?:\s*(?:poste|ext\.?|x)\s*\d{1,6})?$",
            RegexOptions.Compiled ||| RegexOptions.CultureInvariant ||| RegexOptions.IgnoreCase
        )

    let private phoneDigits (value: string) =
        let main = Regex.Split(value, @"(?i)poste|ext|x").[0]
        main |> Seq.filter Char.IsDigit |> Seq.length

    /// Web links, in fields that are copied into the acknowledgement e-mail: without this,
    /// the form could be used to send a link to any address in the site's name.
    let private linkPattern =
        Regex(@"https?:|www\.|://|\b[\w-]+\.(?:com|net|org|ru|cn|xyz|top|info|biz|io|ly|me|ca|fr)\b", RegexOptions.Compiled ||| RegexOptions.IgnoreCase)

    /// Control characters (line breaks included) have no place in a one-line field.
    let private hasControl (value: string) = value |> Seq.exists Char.IsControl

    /// Same, but line breaks and tabs are allowed (message).
    let private hasControlExceptLines (value: string) =
        value |> Seq.exists (fun c -> Char.IsControl c && c <> '\n' && c <> '\r' && c <> '\t')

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

        let phone = clean form.Phone
        let peopleCount = clean form.PeopleCount
        let locationDetail = clean form.LocationDetail

        // One-line text copied into the acknowledgement e-mail: no control characters, no links.
        let plainLine field (value: string) =
            if hasControl value then [ { Field = field; Key = "invalid_text" } ]
            elif linkPattern.IsMatch value then [ { Field = field; Key = "no_links" } ]
            else []

        let errors =
            [ if name = "" then { Field = "fullName"; Key = "required" }
              elif not (name |> Seq.exists Char.IsLetter) then { Field = "fullName"; Key = "invalid_name" }
              else yield! plainLine "fullName" name
              yield! tooLong "fullName" maxNameLength name
              if email = "" then { Field = "email"; Key = "required" }
              elif email.Length > 254 || not (emailPattern.IsMatch email) || email.Contains ".." then
                  { Field = "email"; Key = "invalid_email" }
              if sessionType.IsNone then { Field = "sessionType"; Key = "required" }
              if period = "" then { Field = "preferredPeriod"; Key = "required" }
              else yield! plainLine "preferredPeriod" period
              yield! tooLong "preferredPeriod" maxShortText period
              if message = "" then { Field = "message"; Key = "required" }
              elif hasControlExceptLines message then { Field = "message"; Key = "invalid_text" }
              yield! tooLong "message" maxMessageLength message
              if phone <> "" then
                  let digits = phoneDigits phone
                  if phone.Length > 40 then { Field = "phone"; Key = "too_long" }
                  elif not (phonePattern.IsMatch phone) || digits < 7 || digits > 15 then { Field = "phone"; Key = "invalid_phone" }
              yield! plainLine "locationDetail" locationDetail
              yield! tooLong "locationDetail" maxShortText locationDetail
              yield! plainLine "peopleCount" peopleCount
              yield! tooLong "peopleCount" maxShortText peopleCount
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
