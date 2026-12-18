/// Additional unit tests (Agent Testeur): validation limits, Loi 25 retention
/// boundaries, slugs, typography, money, admin passwords.
module ChoukStudio.Tests.ValidationTests

open System
open Expecto
open ChoukStudio.Domain
open ChoukStudio.Web.Infrastructure

let private form: BookingForm =
    { FullName = "Sofia Rossi"
      Email = "sofia@example.com"
      Phone = ""
      SessionType = "portrait"
      PeopleCount = ""
      PreferredPeriod = "flexible"
      PreferredMoment = ""
      LocationType = ""
      LocationDetail = ""
      BudgetRange = ""
      Source = ""
      Message = "Un portrait pour mon projet."
      Consent = true }

let private errorsOf lang f =
    match Booking.validate lang f with
    | Ok _ -> []
    | Error es -> es |> List.map (fun e -> e.Field, e.Key)

[<Tests>]
let tests =
    testList "Validation (Testeur)" [
        test "every session type of the form is accepted, unknown types are refused" {
            for code in [ "family"; "couple"; "portrait"; "other" ] do
                Expect.isEmpty (errorsOf Fr { form with SessionType = code }) code
            Expect.contains (errorsOf Fr { form with SessionType = "headshot" }) ("sessionType", "required") "headshots removed (Q1)"
        }

        test "whitespace-only required fields are treated as empty" {
            let errs = errorsOf Fr { form with FullName = "   "; Message = "\t\n"; PreferredPeriod = " " }
            Expect.contains errs ("fullName", "required") "name"
            Expect.contains errs ("message", "required") "message"
            Expect.contains errs ("preferredPeriod", "required") "period"
        }

        test "length limits: exactly at the limit is accepted, one more is refused" {
            Expect.isEmpty (errorsOf Fr { form with FullName = String('a', Booking.maxNameLength) }) "120 ok"
            Expect.contains (errorsOf Fr { form with FullName = String('a', Booking.maxNameLength + 1) }) ("fullName", "too_long") "121"
            Expect.isEmpty (errorsOf Fr { form with Message = String('m', Booking.maxMessageLength) }) "4000 ok"
            Expect.contains (errorsOf Fr { form with Message = String('m', Booking.maxMessageLength + 1) }) ("message", "too_long") "4001"
            Expect.contains (errorsOf Fr { form with Phone = String('5', 41) }) ("phone", "too_long") "phone"
        }

        test "e-mail format" {
            for ok in [ "a@b.ca"; "prenom.nom+tag@exemple.quebec" ] do
                Expect.isEmpty (errorsOf En { form with Email = ok }) ok
            for bad in [ "a@b"; "a b@c.ca"; "@c.ca"; "a@.c"; "a@@c.ca" ] do
                Expect.contains (errorsOf En { form with Email = bad }) ("email", "invalid_email") bad
            Expect.contains (errorsOf En { form with Email = String('a', 250) + "@x.ca" }) ("email", "invalid_email") "> 254"
        }

        test "e-mail: one plain address only, no lists, names or odd characters" {
            for ok in [ "o'neil@exemple.ca"; "jose.garcia@correo.es"; "chloé@exemple.ca"; "a_b-c@sous.domaine.exemple.com" ] do
                Expect.isEmpty (errorsOf En { form with Email = ok }) ok
            for bad in
                [ "a@b.ca, c@d.ca"; "Nom <a@b.ca>"; "\"a\"@b.ca"; "a..b@c.ca"; ".a@b.ca"; "a.@b.ca"; "a@b.c"; "a@-b.ca"; "a@b.ca\nBcc: x@y.ca"; "a@b.123" ] do
                Expect.contains (errorsOf En { form with Email = bad }) ("email", "invalid_email") bad
        }

        test "phone: as people type it, 7 to 15 digits, optional extension" {
            for ok in [ "514 555-0123"; "(514) 555-0123"; "+1 514.555.0123"; "5145550123"; "+33 6 12 34 56 78"; "514 555-0123 poste 12"; "514-555-0123 ext. 4"; "514 555 0123 x12" ] do
                Expect.isEmpty (errorsOf Fr { form with Phone = ok }) ok
            for bad in [ "abc"; "123"; "555-0123-555-0123-5555"; "514 555 0123; DROP TABLE"; "<script>"; "+1 (514) 555-0123 appelle-moi" ] do
                Expect.contains (errorsOf Fr { form with Phone = bad }) ("phone", "invalid_phone") bad
        }

        test "fields echoed in the acknowledgement e-mail refuse links and control characters" {
            Expect.contains (errorsOf Fr { form with FullName = "Gagnez un prix sur http://spam.example" }) ("fullName", "no_links") "url in name"
            Expect.contains (errorsOf Fr { form with FullName = "Visitez www.spam" }) ("fullName", "no_links") "www in name"
            Expect.contains (errorsOf Fr { form with LocationDetail = "promo-gratuite.xyz" }) ("locationDetail", "no_links") "domain in location"
            Expect.contains (errorsOf Fr { form with FullName = "Sofia\r\nBcc: x@y.ca" }) ("fullName", "invalid_text") "line break in name"
            Expect.contains (errorsOf Fr { form with FullName = "12345" }) ("fullName", "invalid_name") "no letter"
            Expect.isEmpty (errorsOf Fr { form with FullName = "Marie-Ève O’Brien"; LocationDetail = "Parc Jean-Drapeau, Montréal"; PeopleCount = "2 adultes, 1 enfant (3 ans)" }) "ordinary text"
            // The message is never copied to the client: links and line breaks stay allowed there.
            Expect.isEmpty (errorsOf Fr { form with Message = "Bonjour,\nvoici mon Instagram : https://instagram.com/sofia" }) "message with link"
        }

        test "values are trimmed and empty optionals become None" {
            match Booking.validate En { form with FullName = "  Sofia  "; Phone = "  "; PreferredMoment = "weekend"; LocationType = "home" } with
            | Ok r ->
                Expect.equal r.FullName "Sofia" "trim"
                Expect.isNone r.Phone "phone"
                Expect.equal r.PreferredMoment (Some Weekend) "moment"
                Expect.equal r.LocationType (Some AtHome) "location"
                Expect.equal r.Lang En "lang"
            | Error e -> failtestf "%A" e
        }

        test "free-text optional fields (budget, source) have a length limit (BUG-04)" {
            Expect.isNonEmpty (errorsOf Fr { form with BudgetRange = String('b', 5000) }) "budget 5000 chars should be refused"
            Expect.isNonEmpty (errorsOf Fr { form with Source = String('s', 5000) }) "source 5000 chars should be refused"
        }

        test "budget and source accept only the offered codes, or nothing (BUG-04)" {
            for code in Booking.budgetCodes do
                Expect.isEmpty (errorsOf Fr { form with BudgetRange = code }) code
            for code in Booking.sourceCodes do
                Expect.isEmpty (errorsOf En { form with Source = " " + code + " " }) code
            Expect.isEmpty (errorsOf Fr { form with BudgetRange = ""; Source = "" }) "optional"
            Expect.contains (errorsOf Fr { form with BudgetRange = "1 million" }) ("budgetRange", "invalid_choice") "unknown budget"
            Expect.contains (errorsOf Fr { form with Source = "tiktok" }) ("source", "invalid_choice") "unknown source"
            match Booking.validate Fr { form with BudgetRange = "300_450"; Source = "instagram" } with
            | Ok r ->
                Expect.equal r.BudgetRange (Some "300_450") "stored code"
                Expect.equal r.Source (Some "instagram") "stored code"
            | Error e -> failtestf "%A" e
        }

        test "drop-down options of the form match the codes accepted by the server (BUG-04)" {
            for lang in [ Fr; En ] do
                let codes options = options |> List.map fst |> List.filter ((<>) "")
                Expect.equal (codes (ChoukStudio.Web.I18n.budgetOptions lang)) Booking.budgetCodes "budget"
                Expect.equal (codes (ChoukStudio.Web.I18n.sourceOptions lang)) Booking.sourceCodes "source"
        }

        test "retention boundaries (Loi 25): due exactly at the deadline, not one second before" {
            let policy = { UnconvertedMonths = 12; ConfirmedMonths = 36 }
            let changed = DateTimeOffset(2026, 1, 31, 12, 0, 0, TimeSpan.Zero)
            let deadline = Retention.deadline policy Declined changed
            Expect.equal deadline (DateTimeOffset(2027, 1, 31, 12, 0, 0, TimeSpan.Zero)) "12 months"
            Expect.isTrue (Retention.isDue policy deadline Declined changed) "due at deadline"
            Expect.isFalse (Retention.isDue policy (deadline.AddSeconds -1.0) Declined changed) "not before"
            Expect.isFalse (Retention.isDue policy deadline Confirmed changed) "confirmed kept 36 months"
            Expect.isTrue (Retention.isDue policy (changed.AddMonths 36) Confirmed changed) "confirmed due at 36"
        }

        test "slugs: accents, ligatures, punctuation, length; isValid" {
            Expect.equal (Slug.fromText "Œuvre d'été à Montréal !") "oeuvre-d-ete-a-montreal" "slug"
            Expect.equal (Slug.fromText "   ") "" "blank"
            Expect.isTrue ((Slug.fromText (String('a', 200))).Length <= 80) "max 80"
            Expect.isTrue (Slug.isValid "une-soiree") "valid"
            Expect.isFalse (Slug.isValid "../etc/passwd") "traversal is not a slug"
            Expect.isFalse (Slug.isValid "x' OR '1'='1") "SQL payload is not a slug"
        }

        test "French typography and prices" {
            Expect.equal (Typography.french "Prêts ? Oui !") "Prêts ? Oui !" "nnbsp"
            Expect.equal (Typography.french "« Merci »") "« Merci »" "guillemets"
            Expect.equal (Money.formatFrom Fr 32500) "325\u202F$" "fr"
            Expect.equal (Money.formatFrom En 32500) "$325" "en"
            Expect.equal (Money.formatFrom Fr 125050) "1\u202F250,50\u202F$" "fr thousands + decimals"
        }

        test "admin password hashing: verify ok, wrong refused" {
            let h = AdminAuth.hash "un-mot-de-passe-long"
            Expect.isOk (AdminAuth.verify h "un-mot-de-passe-long") "ok"
            Expect.isError (AdminAuth.verify h "mauvais") "wrong"
            Expect.isFalse (h.Contains "un-mot-de-passe-long") "not stored in clear"
        }
    ]
