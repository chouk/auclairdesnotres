namespace ChoukStudio.Domain

open System

/// Loi 25 retention rules (architecture §12), kept pure for testing.
/// Unconverted requests (new, in progress, declined, archived) are anonymized
/// N months after their last status change; confirmed ones after M months.
type RetentionPolicy =
    { UnconvertedMonths: int
      ConfirmedMonths: int }

module Retention =
    let deadline (policy: RetentionPolicy) (status: RequestStatus) (statusChangedAt: DateTimeOffset) =
        match status with
        | Confirmed -> statusChangedAt.AddMonths policy.ConfirmedMonths
        | New
        | InProgress
        | Declined
        | Archived -> statusChangedAt.AddMonths policy.UnconvertedMonths

    /// True when the request must be anonymized now.
    let isDue policy (now: DateTimeOffset) status statusChangedAt =
        now >= deadline policy status statusChangedAt
