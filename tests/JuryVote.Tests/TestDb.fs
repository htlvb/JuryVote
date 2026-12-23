/// Test environment: real stores on a private in-memory SQLite database, fake clock and codes.
module JuryVote.Tests.TestDb

open System
open System.Collections.Generic
open System.Threading.Tasks
open Expecto
open Microsoft.Data.Sqlite
open Microsoft.Extensions.Time.Testing
open JuryVote.Core
open JuryVote.Data

type FakeCodes() =
    let codes = Queue<string>()
    let mutable devices = 0

    member _.Enqueue(code: string) = codes.Enqueue code

    interface ICodeGenerator with
        member _.PairingCode() =
            if codes.Count > 0 then
                codes.Dequeue()
            else
                Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant()

        member _.DeviceId() =
            devices <- devices + 1
            $"device-{devices}"

type Env =
    { Db: SqliteConnectionFactory
      Clock: FakeTimeProvider
      Codes: FakeCodes
      Contests: ContestService
      Voting: VotingService
      Pairing: PairingService
      Sessions: IJurorSessionCheck
      KeepAlive: SqliteConnection }

    interface IDisposable with
        member e.Dispose() = e.KeepAlive.Dispose()

let create () =
    // A shared-cache in-memory database lives as long as one connection to it is open.
    let connectionString = $"Data Source=test-{Guid.NewGuid():N};Mode=Memory;Cache=Shared"
    let keepAlive = new SqliteConnection(connectionString)
    keepAlive.Open()
    let db = SqliteConnectionFactory connectionString
    let clock = FakeTimeProvider(DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero))
    Migrations.run db (clock.GetUtcNow()) |> _.GetAwaiter().GetResult() |> ignore
    let codes = FakeCodes()
    let contests = ContestStore db
    let jurors = JurorStore db
    let votes = VoteStore db

    { Db = db
      Clock = clock
      Codes = codes
      Contests = ContestService(contests, jurors, votes, clock)
      Voting = VotingService(jurors, contests, votes, clock)
      Pairing = PairingService(PairingStore db, contests, codes, clock)
      Sessions = jurors
      KeepAlive = keepAlive }

let expectOk (result: Result<'T, AppError>) =
    match result with
    | Ok value -> value
    | Error error -> failtestf "Expected Ok, got %A" error

let expectError (result: Result<'T, AppError>) =
    match result with
    | Ok value -> failtestf "Expected an error, got Ok %A" value
    | Error error -> error

let isInvalid =
    function
    | Invalid _ -> true
    | _ -> false

let isConflict =
    function
    | Conflict _ -> true
    | _ -> false

let isNotFound =
    function
    | NotFound _ -> true
    | _ -> false

let criterion name weight minScore maxScore : CriterionInput =
    { Id = None
      Name = name
      Description = ""
      Weight = weight
      MinScore = minScore
      MaxScore = maxScore }

let team title : TeamInput =
    { Id = None
      Title = title
      Subtitle = $"{title} members" }

/// Contest with criteria Innovation (w2, 1-5) and Fit (w1, 0-10), and teams Alpha, Beta.
let createContest (env: Env) =
    task {
        let! id =
            env.Contests.Create(
                "Pitch Night",
                [ criterion "Innovation" 2.0 1 5; criterion "Fit" 1.0 0 10 ],
                [ team "Alpha"; team "Beta" ]
            )

        let! details = env.Contests.Get(expectOk id)
        return expectOk details
    }

/// Pairs a fresh device and returns the new juror's id.
let addJuror (env: Env) (contestId: int64) (name: string) =
    task {
        let! code = env.Pairing.Start $"device-of-{name}"
        let! jurorId = env.Pairing.Redeem(code, contestId, name)
        return expectOk jurorId
    }

let reload (env: Env) (contestId: int64) =
    task {
        let! details = env.Contests.Get contestId
        return expectOk details
    }

let asInput (c: Criterion) : CriterionInput =
    { Id = Some c.Id
      Name = c.Name
      Description = c.Description
      Weight = c.Weight
      MinScore = c.MinScore
      MaxScore = c.MaxScore }

let teamAsInput (t: Team) : TeamInput =
    { Id = Some t.Id
      Title = t.Title
      Subtitle = t.Subtitle }

/// testTask with a fresh environment.
let testEnv name (body: Env -> Task<unit>) =
    testTask name {
        let env = create ()

        try
            do! body env
        finally
            (env :> IDisposable).Dispose()
    }
