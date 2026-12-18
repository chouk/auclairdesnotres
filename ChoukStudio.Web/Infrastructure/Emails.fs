/// E-mail templates (architecture §9). Plain text + simple HTML, values always
/// HTML-encoded. Message contents are never written to the logs.
module ChoukStudio.Web.Infrastructure.Emails

open System.Net
open ChoukStudio.Domain
open ChoukStudio.Web
open ChoukStudio.Web.I18n

let private enc (s: string) = WebUtility.HtmlEncode s

let private sessionCode (request: ValidBookingRequest) =
    match request.SessionType with
    | CategorySession c -> SessionCategory.code c
    | OtherSession -> "other"

let private summary lang (request: ValidBookingRequest) =
    let opt = Option.defaultValue "—"

    [ fieldLabel lang "fullName", request.FullName
      fieldLabel lang "email", request.Email
      fieldLabel lang "phone", opt request.Phone
      fieldLabel lang "sessionType", labelOf (sessionTypeOptions lang) (Some(sessionCode request))
      fieldLabel lang "peopleCount", opt request.PeopleCount
      fieldLabel lang "preferredPeriod", request.PreferredPeriod
      tr lang "Moment préféré" "Preferred time",
      labelOf (momentOptions lang) (request.PreferredMoment |> Option.map ChoukStudio.Data.BookingRequests.momentCode)
      tr lang "Lieu envisagé" "Location",
      labelOf (locationOptions lang) (request.LocationType |> Option.map ChoukStudio.Data.BookingRequests.locationCode)
      fieldLabel lang "locationDetail", opt request.LocationDetail
      tr lang "Budget approximatif" "Approximate budget", labelOf (budgetOptions lang) request.BudgetRange
      tr lang "Source" "Source", labelOf (sourceOptions lang) request.Source ]

let private textTable lang rows =
    let sep = match lang with Fr -> "\u202F: " | En -> ": "
    rows |> List.map (fun (k, v) -> k + sep + v) |> String.concat "\n"

let private htmlTable rows =
    rows
    |> List.map (fun (k, v) ->
        sprintf "<tr><th align=\"left\" style=\"padding:4px 12px 4px 0\">%s</th><td style=\"padding:4px 0\">%s</td></tr>" (enc k) (enc v))
    |> String.concat ""
    |> sprintf "<table role=\"presentation\" style=\"border-collapse:collapse\">%s</table>"

let private wrapHtml (lang: Lang) (inner: string) =
    sprintf
        "<!DOCTYPE html><html lang=\"%s\"><body style=\"font-family:Arial,Helvetica,sans-serif;color:#1C1A18;background:#FBF9F1;line-height:1.6;padding:24px\">%s<p style=\"color:#5E5B56;font-size:14px;margin-top:32px\">Au Clair des Nôtres · Montréal</p></body></html>"
        (texts lang).HtmlLang
        inner

/// 1) Notification to the photographer (French), Reply-To = client.
let photographerNotice (baseUrl: string) (notifyTo: string) (requestId: int64) (request: ValidBookingRequest) : EmailMessage =
    let rows = summary Fr request
    let link = sprintf "%s/admin/demandes/%d" baseUrl requestId
    let langLabel = if request.Lang = Fr then "français" else "anglais"

    { To = [ notifyTo ]
      ReplyTo = Some request.Email
      Subject = sprintf "Nouvelle demande de séance n° %d — %s" requestId request.FullName
      TextBody =
        sprintf
            "Nouvelle demande reçue (langue du client : %s).\n\n%s\n\nMessage :\n%s\n\nOuvrir dans l'admin : %s\n\nRépondre à ce courriel écrit directement au client."
            langLabel
            (textTable Fr rows)
            request.Message
            link
      HtmlBody =
        Some(
            wrapHtml
                Fr
                (sprintf
                    "<p>Nouvelle demande reçue (langue du client : %s).</p>%s<h2 style=\"font-size:16px\">Message</h2><p style=\"white-space:pre-line\">%s</p><p><a href=\"%s\" style=\"color:#2F3D33\">Ouvrir la demande dans l’admin</a></p><p>Répondre à ce courriel écrit directement au client.</p>"
                    langLabel
                    (htmlTable rows)
                    (enc request.Message)
                    (enc link))
        ) }

/// 2) Acknowledgement to the client, in the language of the form (M4).
/// No date is ever promised (D2): the session is confirmed by hand.
let clientAcknowledgement (baseUrl: string) (request: ValidBookingRequest) : EmailMessage =
    let lang = request.Lang
    let rows = summary lang request
    let privacy = baseUrl + Routes.path lang Routes.Privacy
    let firstName = request.FullName.Split(' ').[0]

    let intro =
        tr
            lang
            (sprintf "Bonjour %s,\n\nMerci pour votre demande de séance. Je l'ai bien reçue et je vous réponds personnellement sous 48 h, en général en soirée. Rien n'est réservé pour l'instant : nous confirmerons ensemble la date et le lieu par écrit." firstName)
            (sprintf "Hello %s,\n\nThank you for your session request. I have received it and will reply personally within 48 hours, usually in the evening. Nothing is booked yet: we will confirm the date and location together in writing." firstName)

    let recap = tr lang "Voici le récapitulatif de vos choix :" "Here is a summary of your choices:"

    let privacyNote =
        tr
            lang
            "Vos renseignements servent uniquement à répondre à votre demande et à organiser la séance. Politique de confidentialité :"
            "Your information is used only to answer your request and organize the session. Privacy policy:"

    let closing = tr lang "À bientôt,\nAu Clair des Nôtres" "Talk soon,\nAu Clair des Nôtres"

    { To = [ request.Email ]
      ReplyTo = None
      Subject = tr lang "Votre demande de séance — Au Clair des Nôtres" "Your session request — Au Clair des Nôtres"
      TextBody = sprintf "%s\n\n%s\n%s\n\n%s %s\n\n%s" intro recap (textTable lang rows) privacyNote privacy closing
      HtmlBody =
        Some(
            wrapHtml
                lang
                (sprintf
                    "<p style=\"white-space:pre-line\">%s</p><p>%s</p>%s<p style=\"font-size:14px\">%s <a href=\"%s\" style=\"color:#2F3D33\">%s</a></p><p style=\"white-space:pre-line\">%s</p>"
                    (enc intro)
                    (enc recap)
                    (htmlTable rows)
                    (enc privacyNote)
                    (enc privacy)
                    (enc privacy)
                    (enc closing))
        ) }
