namespace JuryVote.Data

open System
open System.Globalization
open System.Threading.Tasks
open Dapper
open Microsoft.Data.Sqlite

/// Opens SQLite connections with foreign keys enabled. One connection per operation.
type SqliteConnectionFactory(connectionString: string) =
    static do DefaultTypeMap.MatchNamesWithUnderscores <- true

    member _.OpenAsync() : Task<SqliteConnection> =
        task {
            let conn = new SqliteConnection(connectionString)
            do! conn.OpenAsync()
            use cmd = conn.CreateCommand()
            cmd.CommandText <- "PRAGMA foreign_keys = ON;"
            let! _ = cmd.ExecuteNonQueryAsync()
            return conn
        }

module internal Time =
    let toDb (t: DateTimeOffset) =
        t.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)

    let fromDb (s: string) =
        DateTimeOffset.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)

    let optionFromDb (s: string) =
        if isNull s then None else Some(fromDb s)
