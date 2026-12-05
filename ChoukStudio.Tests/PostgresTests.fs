/// PostgreSQL integration tests (Agent Testeur). Run only when TEST_PG holds a
/// connection string to a THROW-AWAY database, e.g.
///   TEST_PG="Host=127.0.0.1;Port=5432;Username=postgres;Database=chouk_test" dotnet test
/// Without TEST_PG they are skipped (reported as ignored).
module ChoukStudio.Tests.PostgresTests

open System
open System.Threading
open Expecto
open ChoukStudio.Domain
open ChoukStudio.Data

let private ct = CancellationToken.None

let private pg () =
    match Environment.GetEnvironmentVariable "TEST_PG" with
    | null
    | "" -> None
    | cs -> Some { Provider = Postgres; ConnectionString = cs }

let private request: ValidBookingRequest =
    { FullName = "Léa O'Neil'); DROP TABLE booking_request;--"
      Email = "lea@example.com"
      Phone = None
      SessionType = CategorySession Couple
      PeopleCount = None
      PreferredPeriod = "été 2027"
      PreferredMoment = Some Weekend
      LocationType = Some Outdoor
      LocationDetail = None
      BudgetRange = None
      Source = None
      Message = "Bonjour"
      Lang = En }

[<Tests>]
let tests =
    testSequenced
    <| testList "PostgreSQL (TEST_PG)" [
        testTask "migrations apply once, seed categories, booking round-trip with SQL payload" {
            match pg () with
            | None -> skiptest "TEST_PG not set"
            | Some settings ->
                let first = Migrations.run settings
                Expect.isTrue first.Succeeded (defaultArg first.Error "")
                Expect.isEmpty (Migrations.run settings).AppliedScripts "idempotent"
                let db = ConnectionFactory settings
                let! (cats: CategoryRow list) = Categories.listAll db ct
                Expect.equal (cats |> List.map (fun c -> c.Code)) [ "family"; "couple"; "portrait" ] "seed"
                let! (id: int64) = BookingRequests.insert db ct DateTimeOffset.UtcNow "2026-11-27" request
                let! (row: BookingRequestRow option) = BookingRequests.get db ct id
                Expect.equal (Option.get row).FullName request.FullName "payload stored verbatim"
                Expect.equal (Option.get row).Lang "en" "lang"
                let! _ = BookingRequests.updateStatusAndNotes db ct id Confirmed "ok" DateTimeOffset.UtcNow
                let! (filtered: BookingRequestRow list) = BookingRequests.list db ct (Some Confirmed)
                Expect.isTrue (filtered |> List.exists (fun r -> r.Id = id)) "status filter"
                let! _ = BookingRequests.delete db ct id
                ()
        }
    ]
