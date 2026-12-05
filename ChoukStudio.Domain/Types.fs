namespace ChoukStudio.Domain

open System

/// Site language. French is the default (Charter of the French language, decision D4).
type Lang =
    | Fr
    | En

module Lang =
    let all = [ Fr; En ]

    let code =
        function
        | Fr -> "fr"
        | En -> "en"

    let tryParse (value: string) =
        match (if isNull value then "" else value.Trim().ToLowerInvariant()) with
        | "fr" -> Some Fr
        | "en" -> Some En
        | _ -> None

    let other =
        function
        | Fr -> En
        | En -> Fr

/// A text that exists in both site languages.
type Localized = { Fr: string; En: string }

module Localized =
    let get lang (text: Localized) =
        match lang with
        | Fr -> text.Fr
        | En -> text.En

    let isComplete (text: Localized) =
        not (String.IsNullOrWhiteSpace text.Fr) && not (String.IsNullOrWhiteSpace text.En)

/// The three portfolio categories (headshots removed, decision Q1).
type SessionCategory =
    | Family
    | Couple
    | ArtisticPortrait

module SessionCategory =
    let all = [ Family; Couple; ArtisticPortrait ]

    /// Stable code stored in the database (session_category.code).
    let code =
        function
        | Family -> "family"
        | Couple -> "couple"
        | ArtisticPortrait -> "portrait"

    let tryParseCode =
        function
        | "family" -> Some Family
        | "couple" -> Some Couple
        | "portrait" -> Some ArtisticPortrait
        | _ -> None

/// Session type chosen in the booking form ("Autre" is allowed).
type SessionType =
    | CategorySession of SessionCategory
    | OtherSession

type RequestStatus =
    | New
    | InProgress
    | Confirmed
    | Declined
    | Archived

module RequestStatus =
    let all = [ New; InProgress; Confirmed; Declined; Archived ]

    let code =
        function
        | New -> "new"
        | InProgress -> "in_progress"
        | Confirmed -> "confirmed"
        | Declined -> "declined"
        | Archived -> "archived"

    let tryParse (value: string) = all |> List.tryFind (fun s -> code s = value)

type PreferredMoment =
    | WeekdayEvening
    | Weekend
    | NoPreference

type LocationType =
    | Outdoor
    | AtHome
    | Undecided

/// Public story number shown as "N° 07". Assigned once at first publication,
/// global chronological order, never reused (style R.8 §6).
type StoryNumber = private StoryNumber of int

module StoryNumber =
    let create n =
        if n >= 1 then Ok(StoryNumber n) else Error "story number must be >= 1"

    let value (StoryNumber n) = n

    /// Two digits minimum: 7 -> "07", 123 -> "123".
    let format (StoryNumber n) = n.ToString("00")

type ImageInfo =
    { Id: int64
      StorageKey: string
      Width: int
      Height: int
      /// "#RRGGBB", computed at import, used as the immediate placeholder background.
      DominantColor: string
      Alt: Localized
      SortOrder: int }

module ImageInfo =
    let isLandscape (image: ImageInfo) = image.Width > image.Height

type Story =
    { Id: int64
      Number: StoryNumber option
      Category: SessionCategory
      Slug: Localized
      Title: Localized
      Body: Localized
      Location: string
      SessionDate: DateOnly option
      /// Date of the clients' written authorization to publish (required, esp. for children).
      ClientConsentOn: DateOnly option
      IsPublished: bool
      IsFeatured: bool
      SortOrder: int
      CoverImageId: int64 option
      Images: ImageInfo list }

type PublishError =
    | MissingTitle
    | MissingSlug
    | MissingCover
    | MissingClientConsent
    | NoImages
    | ImageWithoutAltText of imageId: int64

module Story =
    /// Publication is blocked while any image lacks FR and EN alt text (style R.9).
    let canPublish (story: Story) : Result<unit, PublishError list> =
        let errors =
            [ if not (Localized.isComplete story.Title) then MissingTitle
              if not (Localized.isComplete story.Slug) then MissingSlug
              if story.CoverImageId.IsNone then MissingCover
              if story.ClientConsentOn.IsNone then MissingClientConsent
              if List.isEmpty story.Images then NoImages
              for image in story.Images do
                  if not (Localized.isComplete image.Alt) then ImageWithoutAltText image.Id ]

        if List.isEmpty errors then Ok() else Error errors
