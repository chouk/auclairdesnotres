namespace ChoukStudio.Data

open System
open System.IO
open System.Reflection
open DbUp
open DbUp.Engine

type MigrationOutcome =
    { Succeeded: bool
      AppliedScripts: string list
      Error: string option }

/// Versioned SQL migrations (DbUp). Scripts are embedded resources under
/// Scripts/<Provider>/NNNN_description.sql and run in name order, once each.
module Migrations =
    let private assembly = Assembly.GetExecutingAssembly()

    let private resourceMarker provider =
        sprintf ".Scripts.%s." (DbProvider.scriptFolder provider)

    /// Script names (e.g. "0001_initial_schema.sql") embedded for a provider.
    let scriptNames provider =
        let marker = resourceMarker provider

        assembly.GetManifestResourceNames()
        |> Array.filter (fun n -> n.Contains(marker, StringComparison.Ordinal) && n.EndsWith(".sql"))
        |> Array.map (fun n -> n.Substring(n.IndexOf(marker, StringComparison.Ordinal) + marker.Length))
        |> Array.sort
        |> List.ofArray

    let private ensureSqliteFolder (connectionString: string) =
        let builder = Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString)
        let dataSource = builder.DataSource

        if not (String.IsNullOrWhiteSpace dataSource) && dataSource <> ":memory:" then
            let folder = Path.GetDirectoryName(Path.GetFullPath dataSource)

            if not (String.IsNullOrEmpty folder) then
                Directory.CreateDirectory folder |> ignore

    let run (settings: DbSettings) : MigrationOutcome =
        let marker = resourceMarker settings.Provider

        let builder =
            match settings.Provider with
            | Postgres -> DeployChanges.To.PostgresqlDatabase(settings.ConnectionString)
            | Sqlite ->
                ensureSqliteFolder settings.ConnectionString
                DeployChanges.To.SqliteDatabase(settings.ConnectionString)

        let upgrader =
            builder
                .WithScriptsEmbeddedInAssembly(assembly, fun (name: string) -> name.Contains(marker, StringComparison.Ordinal))
                .WithTransactionPerScript()
                .LogToNowhere()
                .Build()

        let result: DatabaseUpgradeResult = upgrader.PerformUpgrade()

        { Succeeded = result.Successful
          AppliedScripts = result.Scripts |> Seq.map (fun s -> s.Name) |> List.ofSeq
          Error = if result.Successful then None else Some(string result.Error) }
