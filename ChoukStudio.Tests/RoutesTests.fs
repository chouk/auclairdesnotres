module ChoukStudio.Tests.RoutesTests

open Expecto
open ChoukStudio.Domain
open ChoukStudio.Web.Routes

let private allPages =
    [ Home; Sessions; Experience; Pricing; About; Faq; Book; BookThanks; Privacy; LegalNotice; Journal ]
    @ (SessionCategory.all |> List.map Category)
    @ (SessionCategory.all |> List.map (fun c -> Story(c, "une-soiree-aux-carrieres")))

[<Tests>]
let tests =
    testList "Routes" [
        test "French is served at the root, English under /en" {
            Expect.equal (path Fr Home) "/" "FR home"
            Expect.equal (path En Home) "/en" "EN home"
            Expect.equal (path Fr (Category Family)) "/seances/famille" "FR category"
            Expect.equal (path En (Category ArtisticPortrait)) "/en/sessions/artistic-portrait" "EN category"
            Expect.equal (path Fr BookThanks) "/reserver/merci" "FR thanks"
        }

        test "parse is the inverse of path for every page and language" {
            for lang in Lang.all do
                for page in allPages do
                    Expect.equal (parse (path lang page)) (Some(lang, page)) (sprintf "%A %A" lang page)
        }

        test "trailing slash and case are tolerated, unknown paths are rejected" {
            Expect.equal (parse "/Tarifs/") (Some(Fr, Pricing)) "FR pricing"
            Expect.equal (parse "/en/") (Some(En, Home)) "EN home"
            Expect.isNone (parse "/en/tarifs") "FR slug under /en"
            Expect.isNone (parse "/seances/mariage") "unknown category"
        }

        test "language switch keeps the equivalent page" {
            let slugs = function Fr -> Some "soiree-carrieres" | En -> Some "evening-at-the-quarries"
            Expect.equal (translate En (Story(Couple, "soiree-carrieres")) slugs)
                         "/en/sessions/couple/evening-at-the-quarries" "story"
            Expect.equal (translate Fr Pricing slugs) "/tarifs" "pricing"
        }
    ]
