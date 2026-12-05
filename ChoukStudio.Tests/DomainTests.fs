module ChoukStudio.Tests.DomainTests

open System
open Expecto
open ChoukStudio.Domain

[<Tests>]
let tests =
    testList "Domain rules" [
        test "retention: unconverted after 12 months, confirmed after 36 (Loi 25)" {
            let policy = { UnconvertedMonths = 12; ConfirmedMonths = 36 }
            let changed = DateTimeOffset(2025, 1, 10, 12, 0, 0, TimeSpan.Zero)
            let now = DateTimeOffset(2026, 1, 11, 0, 0, 0, TimeSpan.Zero)
            Expect.isTrue (Retention.isDue policy now Declined changed) "declined, 12 months"
            Expect.isTrue (Retention.isDue policy now New changed) "never answered"
            Expect.isFalse (Retention.isDue policy now Confirmed changed) "confirmed kept 36 months"
            Expect.isTrue (Retention.isDue policy (changed.AddMonths 36) Confirmed changed) "confirmed, 36 months"
            Expect.isFalse (Retention.isDue policy (changed.AddMonths 11) Archived changed) "archived, 11 months"
        }

        test "mosaic: one landscape full width after each pair of portraits" {
            // P = portrait, L = landscape
            let images = [ "P1"; "L1"; "P2"; "P3"; "P4"; "L2"; "P5"; "L3" ]
            let layout = Mosaic.layout (fun (s: string) -> s.StartsWith "L") images
            Expect.equal layout [ Pair("P1", "P2"); Full "L1"; Pair("P3", "P4"); Full "L2"; Single "P5"; Full "L3" ] "layout"
            Expect.equal (Mosaic.layout (fun _ -> false) [ 1; 2; 3 ]) [ Pair(1, 2); Single 3 ] "portraits only"
        }

        test "slugs are generated from French titles" {
            Expect.equal (Slug.fromText "Une soirée aux Carrières !") "une-soiree-aux-carrieres" "accents and punctuation"
            Expect.equal (Slug.fromText "  Cœur  d’été ") "coeur-d-ete" "ligature and apostrophe"
            Expect.isTrue (Slug.isValid "portrait-d-atelier") "valid"
            Expect.isFalse (Slug.isValid "Pas Valide") "invalid"
        }

        test "prices are formatted per language (style R.4)" {
            Expect.equal (Money.formatFrom Fr 27500) "275 $" "fr-CA"
            Expect.equal (Money.formatFrom En 27500) "$275" "en-CA"
            Expect.equal (Money.formatFrom Fr 120000) "1 200 $" "thousands"
        }

        test "French typography adds narrow no-break spaces" {
            Expect.equal (Typography.french "Une séance vous tente ?") "Une séance vous tente ?" "question mark"
            Expect.equal (Typography.french "« Photo »") "« Photo »" "guillemets"
        }
    ]
