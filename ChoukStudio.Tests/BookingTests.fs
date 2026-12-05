module ChoukStudio.Tests.BookingTests

open Expecto
open ChoukStudio.Domain

let private validForm: BookingForm =
    { FullName = "Maude Tremblay"
      Email = "maude@example.com"
      Phone = ""
      SessionType = "family"
      PeopleCount = "4 (2 enfants, 3 et 6 ans)"
      PreferredPeriod = "Fin mai, flexible"
      PreferredMoment = "weekend"
      LocationType = "outdoor"
      LocationDetail = "Parc Maisonneuve"
      BudgetRange = ""
      Source = "instagram"
      Message = "Des photos naturelles de notre famille."
      Consent = true }

[<Tests>]
let tests =
    testList "Booking validation" [
        test "a complete form is accepted and keeps the page language" {
            match Booking.validate En validForm with
            | Ok request ->
                Expect.equal request.Lang En "language"
                Expect.equal request.SessionType (CategorySession Family) "type"
                Expect.isNone request.Phone "empty phone becomes None"
            | Error errors -> failtestf "unexpected errors %A" errors
        }

        test "consent (Loi 25) is mandatory" {
            let result = Booking.validate Fr { validForm with Consent = false }
            Expect.equal result (Error [ { Field = "consent"; Key = "consent_required" } ]) "consent"
        }

        test "required fields and e-mail format are checked" {
            match Booking.validate Fr { validForm with FullName = " "; Email = "pas-un-courriel"; Message = "" } with
            | Ok _ -> failtest "should fail"
            | Error errors ->
                let fields = errors |> List.map (fun e -> e.Field) |> Set.ofList
                Expect.equal fields (set [ "fullName"; "email"; "message" ]) "fields"
        }
    ]

[<Tests>]
let storyTests =
    testList "Story publication" [
        test "publication is blocked while an image lacks alt text in one language" {
            let image: ImageInfo =
                { Id = 1L; StorageKey = "img/x"; Width = 800; Height = 1000; DominantColor = "#ECEBE7"
                  Alt = { Fr = "Un père soulève sa fille"; En = "" }; SortOrder = 0 }

            let story: Story =
                { Id = 1L; Number = None; Category = Family
                  Slug = { Fr = "parc"; En = "park" }; Title = { Fr = "Au parc"; En = "At the park" }
                  Body = { Fr = ""; En = "" }; Location = "Montréal"; SessionDate = None
                  ClientConsentOn = Some(System.DateOnly(2026, 11, 1))
                  IsPublished = false; IsFeatured = false; SortOrder = 0; CoverImageId = Some 1L; Images = [ image ] }

            Expect.equal (Story.canPublish story) (Error [ ImageWithoutAltText 1L ]) "alt text"
            Expect.equal (Story.canPublish { story with ClientConsentOn = None })
                         (Error [ MissingClientConsent; ImageWithoutAltText 1L ]) "client consent"
        }

        test "story numbers are formatted on two digits minimum" {
            let n = StoryNumber.create 7 |> Result.defaultWith failwith
            Expect.equal (StoryNumber.format n) "07" "N° 07"
        }
    ]
