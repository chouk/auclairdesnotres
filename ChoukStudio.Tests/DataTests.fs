module ChoukStudio.Tests.DataTests

open System
open System.IO
open System.Threading
open Expecto
open ChoukStudio.Domain
open ChoukStudio.Data

let private ct = CancellationToken.None

/// Fresh migrated SQLite database per test.
let private withDb (f: ConnectionFactory -> System.Threading.Tasks.Task<unit>) =
    task {
        let file = Path.Combine(Path.GetTempPath(), sprintf "chouk-data-%s.db" (Guid.NewGuid().ToString "N"))
        let settings = { Provider = Sqlite; ConnectionString = sprintf "Data Source=%s;Foreign Keys=True;Pooling=False" file }

        try
            let outcome = Migrations.run settings
            Expect.isTrue outcome.Succeeded (defaultArg outcome.Error "")
            do! f (ConnectionFactory settings)
        finally
            if File.Exists file then File.Delete file
    }

let private storyInput code title : StoryInput =
    { CategoryCode = code
      SlugFr = Slug.fromText title
      SlugEn = Slug.fromText (title + " en")
      TitleFr = title
      TitleEn = title + " (EN)"
      BodyFr = "Texte"
      BodyEn = "Text"
      Location = "Mile End"
      SessionDate = Some(DateOnly(2026, 6, 7))
      ClientConsentOn = Some(DateOnly(2026, 6, 20))
      MetaTitleFr = None
      MetaTitleEn = None
      MetaDescriptionFr = None
      MetaDescriptionEn = None }

let private image storyId key : NewImage =
    { StoryId = Some storyId
      StorageKey = key
      Width = 1600
      Height = 2000
      DominantColor = "#A9A69F"
      BlurDataUri = None
      VariantWidths = [ 480; 800 ]
      AltFr = "Une main"
      AltEn = "A hand"
      IsBlackWhite = false
      HasAvif = false }

[<Tests>]
let tests =
    testList "Data (SQLite)" [
        testTask "story numbers are assigned at first publication and never reused" {
            do!
                withDb (fun db ->
                    task {
                        let! a = Stories.create db ct (storyInput "family" "Au parc")
                        let! b = Stories.create db ct (storyInput "couple" "Au canal")
                        do! Stories.publish db ct a
                        do! Stories.publish db ct b
                        let! _ = Stories.unpublish db ct a
                        do! Stories.publish db ct a // republication keeps N° 01
                        let! ra = Stories.get db ct a
                        let! rb = Stories.get db ct b
                        Expect.equal (ra |> Option.bind (fun s -> s.Numero)) (Some 1) "first"
                        Expect.equal (rb |> Option.bind (fun s -> s.Numero)) (Some 2) "second"
                        let! deleted = Stories.deleteIfNeverPublished db ct a
                        Expect.isFalse deleted "a numbered story cannot be deleted"
                        let! c = Stories.create db ct (storyInput "portrait" "Atelier")
                        do! Stories.publish db ct c
                        let! rc = Stories.get db ct c
                        Expect.equal (rc |> Option.bind (fun s -> s.Numero)) (Some 3) "third, no reuse"
                        Expect.isTrue (rc |> Option.exists (fun s -> s.IsPublished && s.CategoryCode = "portrait" && s.SessionDate = Some(DateOnly(2026, 6, 7)))) "booleans, codes and dates round-trip"
                    })
        }

        testTask "published stories, slugs, neighbours and images" {
            do!
                withDb (fun db ->
                    task {
                        let! a = Stories.create db ct (storyInput "family" "Premier")
                        let! b = Stories.create db ct (storyInput "family" "Deuxième")
                        let! imgId = Images.insert db ct (image a "img/test-a")
                        let! _ = Images.insert db ct (image a "img/test-b")
                        let! _ = Stories.setCover db ct a (Some imgId)
                        do! Stories.publish db ct a
                        do! Stories.publish db ct b
                        let! found = Stories.findPublishedBySlug db ct Fr "deuxieme"
                        Expect.isSome found "by FR slug"
                        let! list = Stories.listPublished db ct (Some Family)
                        Expect.equal list.Length 2 "family list"
                        let! prev, next = Stories.neighbours db ct 2
                        Expect.equal (prev |> Option.map (fun s -> s.Id)) (Some a) "previous"
                        Expect.isNone next "no next"
                        let! imgs = Images.forStory db ct a
                        Expect.equal (imgs |> List.map (fun i -> i.SortOrder)) [ 0; 1 ] "sort order"
                        Expect.equal (ImageRow.variants imgs.Head) [ 480; 800 ] "variants"
                        let! taken = Stories.slugExists db ct Fr "premier" 0L
                        Expect.isTrue taken "slug taken"
                    })
        }

        testTask "booking requests: insert with consent proof, status, anonymization" {
            do!
                withDb (fun db ->
                    task {
                        let request: ValidBookingRequest =
                            { FullName = "Maude Tremblay"; Email = "maude@example.com"; Phone = Some "514 555-0101"
                              SessionType = CategorySession Family; PeopleCount = Some "4"; PreferredPeriod = "Mai"
                              PreferredMoment = Some Weekend; LocationType = Some Outdoor; LocationDetail = Some "Parc"
                              BudgetRange = None; Source = Some "google"; Message = "Bonjour"; Lang = En }

                        let now = DateTimeOffset(2026, 11, 27, 18, 0, 0, TimeSpan.Zero)
                        let! id = BookingRequests.insert db ct now "2026-11-27" request
                        let! row = BookingRequests.get db ct id
                        Expect.equal (row |> Option.map (fun r -> r.Lang, r.Status, r.SessionType, r.ConsentPolicyVersion)) (Some("en", "new", "family", "2026-11-27")) "stored"
                        let! late = BookingRequests.countUnansweredOlderThan db ct (now.AddHours 49.0) 48
                        Expect.equal late 1 "unanswered > 48 h"
                        let! _ = BookingRequests.updateStatusAndNotes db ct id Confirmed "Appel prévu" (now.AddDays 1.0)
                        let! _ = BookingRequests.anonymize db ct id (now.AddMonths 40)
                        let! anon = BookingRequests.get db ct id
                        Expect.isTrue (anon |> Option.exists (fun r -> r.Email = "" && r.FullName = "[anonymisé]" && r.Phone.IsNone && r.AnonymizedAt.IsSome && r.SessionType = "family")) "anonymized"
                    })
        }

        testTask "prices upsert, admin users and settings" {
            do!
                withDb (fun db ->
                    task {
                        let price: PriceInput =
                            { CategoryCode = "couple"; PriceFromCents = 27500; DurationMinutes = Some 60; ImageCount = Some 30
                              DeliveryDays = Some 14; InclusionsFr = "A\nB"; InclusionsEn = "A\nB"; IsActive = true }

                        let! _ = Prices.upsert db ct price
                        let! _ = Prices.upsert db ct { price with PriceFromCents = 29500 }
                        let! active = Prices.listActive db ct
                        Expect.equal (active |> List.map (fun p -> p.CategoryCode, p.PriceFromCents)) [ "couple", Some 29500 ] "upsert"
                        Expect.equal (PriceRow.inclusions Fr active.Head) [ "A"; "B" ] "inclusions"
                        let! _ = AdminUsers.upsert db ct "Admin@Example.com" "hash"
                        let! user = AdminUsers.findByEmail db ct "admin@example.com"
                        Expect.isSome user "admin found (normalized e-mail)"
                        let! _ = SiteSettings.set db ct "k" "1"
                        let! _ = SiteSettings.set db ct "k" "2"
                        let! all = SiteSettings.getAll db ct
                        Expect.equal (SiteSettings.tryInt64 "k" all) (Some 2L) "setting upsert"
                    })
        }
    ]
