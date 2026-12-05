namespace ChoukStudio.Domain

open System
open System.IO
open System.Threading
open System.Threading.Tasks

/// Binary storage for image files (originals and generated variants).
/// Dev: local disk (wwwroot/uploads). Prod: replaceable by S3 / Azure Blob.
type IImageStore =
    /// Stores a file under a storage key such as "img/2f1c.../800.webp".
    abstract SaveAsync: key: string * content: Stream * contentType: string * ct: CancellationToken -> Task
    abstract DeleteAsync: key: string * ct: CancellationToken -> Task
    /// Public URL used in <img src/srcset>.
    abstract PublicUrl: key: string -> string

type EmailMessage =
    { To: string list
      ReplyTo: string option
      Subject: string
      TextBody: string
      HtmlBody: string option }

/// Outgoing e-mail. Dev: writes .eml files; prod: SMTP.
type IEmailSender =
    abstract SendAsync: message: EmailMessage * ct: CancellationToken -> Task

/// Testable clock.
type IClock =
    abstract UtcNow: DateTimeOffset

type SystemClock() =
    interface IClock with
        member _.UtcNow = DateTimeOffset.UtcNow
