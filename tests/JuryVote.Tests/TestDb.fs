/// Test environment: real stores on a private in-memory SQLite database (or a temporary file for concurrency
/// tests), fake clock and codes.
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

        member _.AccessCode() = Guid.NewGuid().ToString("N")

type Env =
    { Db: SqliteConnectionFactory
      Clock: FakeTimeProvider
      Codes: FakeCodes
      Contests: ContestService
      Stages: StageService
      Voting: VotingService
      Pairing: PairingService
      Public: PublicVotingService
      Sessions: IJurorSessionCheck
      KeepAlive: SqliteConnection
      /// The database file, if not in memory: deleted on Dispose.
      File: string option }

    interface IDisposable with
        member e.Dispose() =
            e.KeepAlive.Dispose()

            e.File
            |> Option.iter (fun file ->
                SqliteConnection.ClearAllPools()

                for f in [ file; file + "-wal"; file + "-shm" ] do
                    IO.File.Delete f)

let private createOn (connectionString: string) (file: string option) =
    let keepAlive = new SqliteConnection(connectionString)
    keepAlive.Open()
    let db = SqliteConnectionFactory connectionString
    let clock = FakeTimeProvider(DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero))
    Migrations.run db (clock.GetUtcNow()) |> _.GetAwaiter().GetResult() |> ignore
    let codes = FakeCodes()
    let contests = ContestStore db
    let stages = StageStore db
    let jurors = JurorStore db
    let votes = VoteStore db
    let publicVotes = PublicVoteStore db

    { Db = db
      Clock = clock
      Codes = codes
      Contests = ContestService(contests, stages, clock)
      Stages = StageService(stages, jurors, votes, publicVotes, clock)
      Voting = VotingService(jurors, stages, votes, clock)
      Pairing = PairingService(PairingStore db, stages, codes, clock)
      Public = PublicVotingService(stages, publicVotes, AccessCodeStore db, codes, clock)
      Sessions = jurors
      KeepAlive = keepAlive
      File = file }

let create () =
    // A shared-cache in-memory database lives as long as one connection to it is open.
    createOn $"Data Source=test-{Guid.NewGuid():N};Mode=Memory;Cache=Shared" None

/// A database file in WAL mode, like production: parallel connections really run in parallel (the in-memory shared
/// cache serializes them differently), so races show up.
let createOnFile () =
    let file = IO.Path.Combine(IO.Path.GetTempPath(), $"juryvote-test-{Guid.NewGuid():N}.db")
    createOn $"Data Source={file}" (Some file)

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

let juryStage name (criteria: CriterionInput list) : StageInput =
    { Name = name
      Kind = Jury
      ClosesAt = None
      Advancement = AllTeams
      Criteria = criteria
      Options = []
      PublicResults = false
      Weights = [] }

/// Public stage with the default options (Favorit 1 point × 3 teams, Topfavorit 2 points × 1 team).
let publicStage name : StageInput =
    { juryStage name [] with Kind = Public }

let pitchCriteria = [ criterion "Innovation" 2.0 1 5; criterion "Fit" 1.0 0 10 ]

let getContest (env: Env) (contestId: int64) =
    task {
        let! details = env.Contests.Get contestId
        return expectOk details
    }

let reload (env: Env) (stageId: int64) =
    task {
        let! details = env.Stages.Get stageId
        return expectOk details
    }

/// Creates a contest and returns its first (open) stage.
let createWith (env: Env) (teams: TeamInput list) (stages: StageInput list) =
    task {
        let! id = env.Contests.Create("Pitch Night", teams, stages)
        let! contest = getContest env (expectOk id)
        return! reload env contest.Stages.Head.Stage.Id
    }

/// Single-stage contest with criteria Innovation (w2, 1-5) and Fit (w1, 0-10), and teams Alpha, Beta.
/// Returns its stage.
let createContest (env: Env) =
    createWith env [ team "Alpha"; team "Beta" ] [ juryStage "Jury" pitchCriteria ]

/// Pairs a fresh device with the stage and returns the new juror's id.
let addJuror (env: Env) (stageId: int64) (name: string) =
    task {
        let! code = env.Pairing.Start $"device-of-{name}"
        let! jurorId = env.Pairing.Redeem(code, stageId, name)
        return expectOk jurorId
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
let private testOn (create: unit -> Env) name (body: Env -> Task<unit>) =
    testTask name {
        let env = create ()

        try
            do! body env
        finally
            (env :> IDisposable).Dispose()
    }

let testEnv name body = testOn create name body

/// Like testEnv, on a database file (see createOnFile).
let testFileEnv name body = testOn createOnFile name body
