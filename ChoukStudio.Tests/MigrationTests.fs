module ChoukStudio.Tests.MigrationTests

open System
open System.IO
open System.Threading
open Expecto
open ChoukStudio.Data

[<Tests>]
let tests =
    testList "Migrations" [
        test "every migration exists in both dialects" {
            Expect.isNonEmpty (Migrations.scriptNames Postgres) "postgres scripts"
            Expect.equal (Migrations.scriptNames Sqlite) (Migrations.scriptNames Postgres) "same file names"
        }

        testTask "SQLite: migrations apply once and seed the three categories" {
            let file = Path.Combine(Path.GetTempPath(), sprintf "chouk-test-%s.db" (Guid.NewGuid().ToString "N"))
            let settings = { Provider = Sqlite; ConnectionString = sprintf "Data Source=%s;Foreign Keys=True;Pooling=False" file }

            try
                let first = Migrations.run settings
                Expect.isTrue first.Succeeded (defaultArg first.Error "")
                Expect.equal
                    first.AppliedScripts
                    [ "ChoukStudio.Data.Scripts.Sqlite.0001_initial_schema.sql"
                      "ChoukStudio.Data.Scripts.Sqlite.0002_image_avif.sql"
                      "ChoukStudio.Data.Scripts.Sqlite.0003_image_focal_points.sql" ]
                    "applied"

                let second = Migrations.run settings
                Expect.isEmpty second.AppliedScripts "idempotent"

                let! categories = Categories.listAll (ConnectionFactory settings) CancellationToken.None
                Expect.equal (categories |> List.map (fun c -> c.Code)) [ "family"; "couple"; "portrait" ] "seed"
            finally
                if File.Exists file then File.Delete file
        }
    ]
