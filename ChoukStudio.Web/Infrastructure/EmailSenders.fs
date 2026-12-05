namespace ChoukStudio.Web.Infrastructure

open System
open System.IO
open System.Threading.Tasks
open MailKit.Net.Smtp
open MailKit.Security
open MimeKit
open ChoukStudio.Domain
open ChoukStudio.Web.Settings

module private Mime =
    let build (from: string) (message: EmailMessage) =
        let mime = new MimeMessage()
        mime.From.Add(MailboxAddress.Parse from)

        for recipient in message.To do
            mime.To.Add(MailboxAddress.Parse recipient)

        message.ReplyTo |> Option.iter (fun r -> mime.ReplyTo.Add(MailboxAddress.Parse r))
        mime.Subject <- message.Subject
        let body = BodyBuilder(TextBody = message.TextBody)
        message.HtmlBody |> Option.iter (fun html -> body.HtmlBody <- html)
        mime.Body <- body.ToMessageBody()
        // 7-bit safe transfer encoding (quoted-printable/base64): accents survive any relay or reader.
        mime.Prepare(EncodingConstraint.SevenBit)
        mime

/// Development: writes each message as an .eml file (open it with any mail client).
type FileDropEmailSender(settings: EmailSettings) =
    interface IEmailSender with
        member _.SendAsync(message, ct) =
            task {
                Directory.CreateDirectory settings.DropFolder |> ignore
                let mime = Mime.build settings.From message
                let name = sprintf "%s-%s.eml" (DateTime.UtcNow.ToString "yyyyMMdd-HHmmss") (Guid.NewGuid().ToString "N")
                do! mime.WriteToAsync(Path.Combine(settings.DropFolder, name), ct)
            }

/// Production: SMTP (STARTTLS). Credentials come from environment variables.
type SmtpEmailSender(settings: EmailSettings) =
    interface IEmailSender with
        member _.SendAsync(message, ct) =
            task {
                let mime = Mime.build settings.From message
                use client = new SmtpClient()

                let security =
                    if settings.Smtp.UseStartTls then SecureSocketOptions.StartTls else SecureSocketOptions.Auto

                do! client.ConnectAsync(settings.Smtp.Host, settings.Smtp.Port, security, ct)

                if not (String.IsNullOrEmpty settings.Smtp.User) then
                    do! client.AuthenticateAsync(settings.Smtp.User, settings.Smtp.Password, ct)

                let! _ = client.SendAsync(mime, ct)
                do! client.DisconnectAsync(true, ct)
            }
