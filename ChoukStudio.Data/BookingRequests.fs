namespace ChoukStudio.Data

open System
open System.Threading
open ChoukStudio.Domain

[<CLIMutable>]
type BookingRequestRow =
    { Id: int64
      ReceivedAt: DateTimeOffset
      FullName: string
      Email: string
      Phone: string option
      SessionType: string
      PeopleCount: string option
      PreferredPeriod: string
      PreferredMoment: string option
      LocationType: string option
      LocationDetail: string option
      BudgetRange: string option
      Source: string option
      Message: string
      Lang: string
      ConsentAt: DateTimeOffset
      ConsentPolicyVersion: string
      Status: string
      InternalNotes: string
      StatusChangedAt: DateTimeOffset
      UpdatedAt: DateTimeOffset
      AnonymizedAt: DateTimeOffset option }

module BookingRequestRow =
    let lang (row: BookingRequestRow) =
        Lang.tryParse row.Lang |> Option.defaultValue Fr

    let status (row: BookingRequestRow) =
        RequestStatus.tryParse row.Status |> Option.defaultValue New

[<CLIMutable>]
type RetentionCandidate =
    { Id: int64
      Status: string
      StatusChangedAt: DateTimeOffset }

module BookingRequests =
    let sessionTypeCode =
        function
        | CategorySession c -> SessionCategory.code c
        | OtherSession -> "other"

    let momentCode =
        function
        | WeekdayEvening -> "weekday_evening"
        | Weekend -> "weekend"
        | NoPreference -> "any"

    let locationCode =
        function
        | Outdoor -> "outdoor"
        | AtHome -> "home"
        | Undecided -> "unknown"

    let private columns =
        """id, received_at AS ReceivedAt, full_name AS FullName, email, phone, session_type AS SessionType,
           people_count AS PeopleCount, preferred_period AS PreferredPeriod, preferred_moment AS PreferredMoment,
           location_type AS LocationType, location_detail AS LocationDetail, budget_range AS BudgetRange,
           source, message, lang, consent_at AS ConsentAt, consent_policy_version AS ConsentPolicyVersion,
           status, internal_notes AS InternalNotes, status_changed_at AS StatusChangedAt,
           updated_at AS UpdatedAt, anonymized_at AS AnonymizedAt"""

    /// Stores a validated request with the Loi 25 proof of consent. Returns the new id.
    let insert (db: ConnectionFactory) ct (now: DateTimeOffset) (policyVersion: string) (request: ValidBookingRequest) =
        let publicRef = Guid.NewGuid()

        Sql.scalar<int64>
            db
            ct
            """
            INSERT INTO booking_request (public_ref, received_at, full_name, email, phone, session_type, people_count,
                preferred_period, preferred_moment, location_type, location_detail, budget_range, source, message,
                lang, consent_at, consent_policy_version, status, internal_notes, status_changed_at, updated_at)
            VALUES (@Ref, @Now, @FullName, @Email, @Phone, @SessionType, @PeopleCount,
                @PreferredPeriod, @PreferredMoment, @LocationType, @LocationDetail, @BudgetRange, @Source, @Message,
                @Lang, @Now, @PolicyVersion, 'new', '', @Now, @Now)
            RETURNING id
            """
            {| Ref =
                (match db.Provider with
                 | Sqlite -> box (publicRef.ToString())
                 | Postgres -> box publicRef)
               Now = now
               FullName = request.FullName
               Email = request.Email
               Phone = request.Phone
               SessionType = sessionTypeCode request.SessionType
               PeopleCount = request.PeopleCount
               PreferredPeriod = request.PreferredPeriod
               PreferredMoment = request.PreferredMoment |> Option.map momentCode
               LocationType = request.LocationType |> Option.map locationCode
               LocationDetail = request.LocationDetail
               BudgetRange = request.BudgetRange
               Source = request.Source
               Message = request.Message
               Lang = Lang.code request.Lang
               PolicyVersion = policyVersion |}

    let list (db: ConnectionFactory) ct (status: RequestStatus option) =
        match status with
        | None -> Sql.query<BookingRequestRow> db ct (sprintf "SELECT %s FROM booking_request ORDER BY received_at DESC" columns) null
        | Some s ->
            Sql.query<BookingRequestRow>
                db
                ct
                (sprintf "SELECT %s FROM booking_request WHERE status = @S ORDER BY received_at DESC" columns)
                {| S = RequestStatus.code s |}

    let get (db: ConnectionFactory) ct (id: int64) =
        Sql.tryFirst<BookingRequestRow> db ct (sprintf "SELECT %s FROM booking_request WHERE id = @Id" columns) {| Id = id |}

    /// S6: "new" requests received more than N hours ago (no reply yet).
    let countUnansweredOlderThan (db: ConnectionFactory) (ct: CancellationToken) (now: DateTimeOffset) (hours: int) =
        task {
            let! rows = list db ct (Some New)
            return rows |> List.filter (fun r -> r.ReceivedAt < now.AddHours(float -hours)) |> List.length
        }

    let updateStatusAndNotes (db: ConnectionFactory) (ct: CancellationToken) (id: int64) (status: RequestStatus) (notes: string) (now: DateTimeOffset) =
        Sql.execute
            db
            ct
            """
            UPDATE booking_request
            SET status_changed_at = CASE WHEN status = @Status THEN status_changed_at ELSE @Now END,
                status = @Status, internal_notes = @Notes, updated_at = @Now
            WHERE id = @Id
            """
            {| Id = id; Status = RequestStatus.code status; Notes = notes; Now = now |}

    /// Right to erasure: permanent deletion.
    let delete (db: ConnectionFactory) ct (id: int64) =
        Sql.execute db ct "DELETE FROM booking_request WHERE id = @Id" {| Id = id |}

    let retentionCandidates (db: ConnectionFactory) ct =
        Sql.query<RetentionCandidate>
            db
            ct
            "SELECT id, status, status_changed_at AS StatusChangedAt FROM booking_request WHERE anonymized_at IS NULL"
            null

    /// Erases personal data, keeps type, language, source, status and dates for statistics.
    let anonymize (db: ConnectionFactory) ct (id: int64) (now: DateTimeOffset) =
        Sql.execute
            db
            ct
            """
            UPDATE booking_request
            SET full_name = '[anonymisé]', email = '', phone = NULL, people_count = NULL, preferred_period = '',
                location_detail = NULL, budget_range = NULL, message = '', internal_notes = '',
                anonymized_at = @Now, updated_at = @Now
            WHERE id = @Id AND anonymized_at IS NULL
            """
            {| Id = id; Now = now |}
