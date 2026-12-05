namespace ChoukStudio.Data

open System
open System.Data
open System.Data.Common
open System.Threading
open System.Threading.Tasks
open Dapper
open Microsoft.Data.Sqlite
open Npgsql

/// PostgreSQL in production, SQLite accepted for local development.
type DbProvider =
    | Postgres
    | Sqlite

module DbProvider =
    let tryParse (value: string) =
        match (if isNull value then "" else value.Trim().ToLowerInvariant()) with
        | "postgres"
        | "postgresql" -> Some Postgres
        | "sqlite" -> Some Sqlite
        | _ -> None

    /// Folder name of the migration scripts for this provider.
    let scriptFolder =
        function
        | Postgres -> "Postgres"
        | Sqlite -> "Sqlite"

type DbSettings =
    { Provider: DbProvider
      ConnectionString: string }

/// Stores every DateTimeOffset in UTC; reads SQLite TEXT and Npgsql DateTime alike.
type private DateTimeOffsetHandler() =
    inherit SqlMapper.TypeHandler<DateTimeOffset>()

    override _.SetValue(parameter: IDbDataParameter, value: DateTimeOffset) =
        parameter.Value <- value.ToUniversalTime()

    override _.Parse(value: obj) =
        match value with
        | :? DateTimeOffset as dto -> dto
        | :? DateTime as dt -> DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc))
        | :? string as s ->
            DateTimeOffset.Parse(
                s,
                Globalization.CultureInfo.InvariantCulture,
                Globalization.DateTimeStyles.AssumeUniversal
            )
        | other -> failwithf "Cannot convert %s to DateTimeOffset" (other.GetType().Name)

module private Convert =
    let dateTimeOffset (value: obj) =
        match value with
        | :? DateTimeOffset as dto -> dto
        | :? DateTime as dt -> DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc))
        | :? string as s ->
            DateTimeOffset.Parse(
                s,
                Globalization.CultureInfo.InvariantCulture,
                Globalization.DateTimeStyles.AssumeUniversal
            )
        | other -> failwithf "Cannot convert %s to DateTimeOffset" (other.GetType().Name)

    /// PostgreSQL "date" comes back as DateTime (or DateOnly), SQLite as "yyyy-MM-dd" text.
    let dateOnly (value: obj) =
        match value with
        | :? DateOnly as d -> d
        | :? DateTime as dt -> DateOnly.FromDateTime dt
        | :? string as s -> DateOnly.Parse(s.Substring(0, min 10 s.Length), Globalization.CultureInfo.InvariantCulture)
        | other -> failwithf "Cannot convert %s to DateOnly" (other.GetType().Name)

/// Stores DateOnly as a date (PostgreSQL) or ISO text (SQLite: Microsoft.Data.Sqlite binds DateOnly as text).
type private DateOnlyHandler() =
    inherit SqlMapper.TypeHandler<DateOnly>()
    override _.SetValue(parameter: IDbDataParameter, value: DateOnly) = parameter.Value <- value
    override _.Parse(value: obj) = Convert.dateOnly value

/// Maps F# option values to/from NULL, with a provider-tolerant converter.
type private OptionHandler<'T>(parse: obj -> 'T, toDb: 'T -> obj) =
    inherit SqlMapper.TypeHandler<option<'T>>()

    override _.SetValue(parameter: IDbDataParameter, value: option<'T>) =
        parameter.Value <-
            match value with
            | Some v -> toDb v
            | None -> box DBNull.Value

    override _.Parse(value: obj) =
        if isNull value || value = box DBNull.Value then None else Some(parse value)

module Dapper =
    let mutable private registered = false
    let private gate = obj ()

    let private changeType<'T> (value: obj) =
        System.Convert.ChangeType(value, typeof<'T>, Globalization.CultureInfo.InvariantCulture) :?> 'T

    /// Call once at startup (idempotent).
    let registerTypeHandlers () =
        lock gate (fun () ->
            if not registered then
                SqlMapper.AddTypeHandler(DateTimeOffsetHandler())
                SqlMapper.AddTypeHandler(DateOnlyHandler())
                SqlMapper.AddTypeHandler(OptionHandler<string>(changeType<string>, box))
                SqlMapper.AddTypeHandler(OptionHandler<int>(changeType<int>, box))
                SqlMapper.AddTypeHandler(OptionHandler<int64>(changeType<int64>, box))
                SqlMapper.AddTypeHandler(OptionHandler<bool>(changeType<bool>, box))
                SqlMapper.AddTypeHandler(OptionHandler<DateOnly>(Convert.dateOnly, box))

                SqlMapper.AddTypeHandler(
                    OptionHandler<DateTimeOffset>(Convert.dateTimeOffset, fun v -> box (v.ToUniversalTime()))
                )

                registered <- true)

/// Opens connections for the configured provider. Registered as a singleton.
type ConnectionFactory(settings: DbSettings) =
    do Dapper.registerTypeHandlers ()

    member _.Provider = settings.Provider

    member _.OpenAsync(ct: CancellationToken) : Task<DbConnection> =
        task {
            let connection: DbConnection =
                match settings.Provider with
                | Postgres -> new NpgsqlConnection(settings.ConnectionString)
                | Sqlite -> new SqliteConnection(settings.ConnectionString)

            do! connection.OpenAsync(ct)
            return connection
        }

/// Small Dapper helpers shared by the repositories (parameterized SQL only).
module Sql =
    let query<'T> (db: ConnectionFactory) (ct: CancellationToken) (sql: string) (param: obj) =
        task {
            use! connection = db.OpenAsync ct
            let! rows = connection.QueryAsync<'T>(CommandDefinition(sql, param, cancellationToken = ct))
            return List.ofSeq rows
        }

    let tryFirst<'T> (db: ConnectionFactory) (ct: CancellationToken) (sql: string) (param: obj) =
        task {
            let! rows = query<'T> db ct sql param
            return List.tryHead rows
        }

    let scalar<'T> (db: ConnectionFactory) (ct: CancellationToken) (sql: string) (param: obj) =
        task {
            use! connection = db.OpenAsync ct
            let! value = connection.ExecuteScalarAsync<'T>(CommandDefinition(sql, param, cancellationToken = ct))
            return value
        }

    let execute (db: ConnectionFactory) (ct: CancellationToken) (sql: string) (param: obj) =
        task {
            use! connection = db.OpenAsync ct
            let! count = connection.ExecuteAsync(CommandDefinition(sql, param, cancellationToken = ct))
            return count
        }
