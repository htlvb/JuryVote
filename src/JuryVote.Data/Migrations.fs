/// Applies the embedded DDL scripts (Sql/NNNN_name.sql) that haven't been applied yet, in order.
module JuryVote.Data.Migrations

open System
open System.IO
open Dapper

type Script = { Version: int; ResourceName: string }

let scripts () =
    let assembly = typeof<SqliteConnectionFactory>.Assembly

    assembly.GetManifestResourceNames()
    |> Array.filter (fun n -> n.StartsWith "Sql." && n.EndsWith ".sql")
    |> Array.map (fun n ->
        let file = n.Substring(4, n.Length - 8) // "0001_init"

        match Int32.TryParse(file.Split('_')[0]) with
        | true, version -> { Version = version; ResourceName = n }
        | _ -> failwith $"DDL script '{n}' must start with a version number, e.g. 0002_add_x.sql.")
    |> Array.sortBy _.Version
    |> fun all ->
        match all |> Array.countBy _.Version |> Array.tryFind (fun (_, n) -> n > 1) with
        | Some(version, _) -> failwith $"Several DDL scripts have version {version}."
        | None -> all |> List.ofArray

let private read (resourceName: string) =
    use stream = typeof<SqliteConnectionFactory>.Assembly.GetManifestResourceStream resourceName
    use reader = new StreamReader(stream)
    reader.ReadToEnd()

/// Returns the versions that were applied.
let run (db: SqliteConnectionFactory) (now: DateTimeOffset) =
    task {
        use! conn = db.OpenAsync()
        let! _ = conn.ExecuteAsync "PRAGMA journal_mode = WAL;"

        let! _ =
            conn.ExecuteAsync
                "CREATE TABLE IF NOT EXISTS schema_version (version INTEGER PRIMARY KEY, applied_at TEXT NOT NULL);"

        let! current = conn.ExecuteScalarAsync<int64> "SELECT COALESCE(MAX(version), 0) FROM schema_version;"
        let mutable applied = []

        for script in scripts () |> List.filter (fun s -> int64 s.Version > current) do
            use tx = conn.BeginTransaction()
            let! _ = conn.ExecuteAsync(read script.ResourceName, null, tx)

            let! _ =
                conn.ExecuteAsync(
                    "INSERT INTO schema_version (version, applied_at) VALUES (@version, @appliedAt);",
                    {| version = script.Version
                       appliedAt = Time.toDb now |},
                    tx
                )

            tx.Commit()
            applied <- applied @ [ script.Version ]

        return applied
    }
