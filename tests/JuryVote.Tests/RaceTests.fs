/// Parallel requests on a database file (WAL, like production): vote limits, one vote per team, and votes racing
/// the closing of a stage.
module JuryVote.Tests.RaceTests

open System
open System.Threading.Tasks
open Expecto
open JuryVote.Core
open JuryVote.Data
open JuryVote.Tests.TestDb

let private teams n = [ for i in 1..n -> team $"T{i}" ]

let private createPublic (env: Env) n advancement =
    createWith env (teams n) [ { publicStage "Audience" with Advancement = advancement }; juryStage "Final" pitchCriteria ]

let private newVoter (env: Env) (stageId: int64) =
    task {
        let! issued = env.Public.Issue(stageId, $"screen-{Guid.NewGuid():N}", 1, "issuer")
        let slots, _ = expectOk issued
        let! session = env.Public.Redeem(slots.Head.Code, None)
        return (expectOk session).VoterId
    }

let private option (s: StageDetails) name =
    s.Options |> List.find (fun o -> o.Name = name)

/// Runs the actions at the same time, each on its own thread pool thread.
let private parallel (actions: (unit -> Task<'T>) list) =
    let start = new TaskCompletionSource()

    let tasks =
        actions
        |> List.map (fun action ->
            Task.Run<'T>(fun () ->
                task {
                    do! start.Task
                    return! action ()
                }))

    start.SetResult()
    Task.WhenAll tasks

let private okCount (results: Result<unit, AppError> array) =
    results |> Array.filter Result.isOk |> Array.length

/// The next stage's teams are exactly the ones the rule picks from the votes that were stored.
let private expectConsistentAdvancement (env: Env) (stageId: int64) =
    task {
        let! results = env.Stages.Results stageId
        let results = expectOk results
        Expect.equal results.Details.Stage.Status Closed "closed"
        let fromVotes = Scoring.advancing results.Details.Stage.Advancement results.Standings |> List.map _.Id |> set
        Expect.equal (set results.Details.NextTeamIds) fromVotes "next stage's teams match the stored votes"
    }

[<Tests>]
let tests =
    testList
        "Races"
        [ testFileEnv "parallel votes never give an option to more teams than allowed" (fun env ->
              task {
                  let! s = createPublic env 8 AllTeams
                  let top, fav = option s "Topfavorit", option s "Favorit"

                  for _ in 1..10 do
                      let! voter = newVoter env s.Stage.Id

                      let! topResults =
                          parallel [ for t in s.Teams -> fun () -> env.Public.Vote(voter, t.Id, Some top.Id) ]

                      Expect.equal (okCount topResults) top.Count "Topfavorit: exactly its count succeeds"

                      let! favResults =
                          parallel [ for t in s.Teams -> fun () -> env.Public.Vote(voter, t.Id, Some fav.Id) ]

                      // Favorit on the team that has Topfavorit replaces it, so Topfavorit may be gone now.
                      let! ballot = env.Public.Ballot voter
                      let votes = (expectOk ballot).Votes
                      let given id = votes |> List.filter (fun v -> v.OptionId = id) |> List.length
                      Expect.isLessThanOrEqual (given top.Id) top.Count "Topfavorit stored at most once"
                      Expect.equal (given fav.Id) fav.Count "Favorit stored exactly its count"
                      Expect.equal (okCount favResults) fav.Count "Favorit: exactly its count succeeds"
              })

          testFileEnv "parallel votes for one team leave one vote" (fun env ->
              task {
                  let! s = createPublic env 3 AllTeams
                  let top, fav = option s "Topfavorit", option s "Favorit"
                  let target = s.Teams.Head.Id

                  for _ in 1..10 do
                      let! voter = newVoter env s.Stage.Id

                      let! results =
                          parallel
                              [ for i in 1..12 ->
                                    fun () -> env.Public.Vote(voter, target, Some(if i % 2 = 0 then top.Id else fav.Id)) ]

                      Expect.equal (okCount results) 12 "replacing the team's own option is always allowed"
                      let! ballot = env.Public.Ballot voter
                      let votes = (expectOk ballot).Votes
                      Expect.equal (votes |> List.filter (fun v -> v.TeamId = target) |> List.length) 1 "one vote"
              })

          testFileEnv "public votes racing the close are counted or refused, never lost" (fun env ->
              task {
                  let mutable overlaps = 0

                  for _ in 1..5 do
                      let! s = createPublic env 6 (TopN 2)
                      let options = s.Options
                      let! voters = parallel [ for _ in 1..8 -> fun () -> newVoter env s.Stage.Id ]
                      let rnd = Random(42)

                      let votes =
                          [ for _ in 1..120 ->
                                let voter = voters[rnd.Next voters.Length]
                                let t = s.Teams[rnd.Next s.Teams.Length]
                                let o = options[rnd.Next options.Length]

                                fun () ->
                                    task {
                                        let! r = env.Public.Vote(voter, t.Id, Some o.Id)
                                        return Choice1Of2 r
                                    } ]

                      let close =
                          fun () ->
                              task {
                                  do! Task.Delay 5
                                  let! r = env.Stages.Close s.Stage.Id
                                  return Choice2Of2 r
                              }

                      let! results = parallel (close :: votes)
                      let accepted = results |> Array.filter (function Choice1Of2(Ok()) -> true | _ -> false) |> Array.length
                      overlaps <- overlaps + (if accepted > 0 && accepted < results.Length - 1 then 1 else 0)

                      for r in results do
                          match r with
                          | Choice2Of2 closed -> expectOk closed
                          | Choice1Of2(Error(Conflict _))
                          | Choice1Of2(Ok()) -> ()
                          | Choice1Of2(Error e) -> failtestf "unexpected %A" e

                      do! expectConsistentAdvancement env s.Stage.Id

                  // Otherwise the close didn't happen in the middle of the votes and the test proved nothing.
                  Expect.isGreaterThan overlaps 0 "some votes were accepted and some refused around the close"
              })

          testFileEnv "jury scores racing the close are counted or refused, never lost" (fun env ->
              task {
                  let mutable overlaps = 0

                  for _ in 1..5 do
                      let! s =
                          createWith env (teams 5) [ { juryStage "Jury" pitchCriteria with Advancement = TopN 2 }; juryStage "Final" pitchCriteria ]

                      let! jurors = parallel [ for i in 1..4 -> fun () -> addJuror env s.Stage.Id $"J{i}-{Guid.NewGuid():N}" ]
                      let rnd = Random(7)

                      let votes =
                          [ for _ in 1..120 ->
                                let juror = jurors[rnd.Next jurors.Length]
                                let t = s.Teams[rnd.Next s.Teams.Length]
                                let c = s.Criteria[rnd.Next s.Criteria.Length]
                                let score = rnd.Next(c.MinScore, c.MaxScore + 1)

                                fun () ->
                                    task {
                                        let! r = env.Voting.Vote(juror, t.Id, c.Id, score)
                                        return Choice1Of2 r
                                    } ]

                      let close =
                          fun () ->
                              task {
                                  do! Task.Delay 5
                                  let! r = env.Stages.Close s.Stage.Id
                                  return Choice2Of2 r
                              }

                      let! results = parallel (close :: votes)
                      let accepted = results |> Array.filter (function Choice1Of2(Ok()) -> true | _ -> false) |> Array.length
                      overlaps <- overlaps + (if accepted > 0 && accepted < results.Length - 1 then 1 else 0)

                      for r in results do
                          match r with
                          | Choice2Of2 closed -> expectOk closed
                          | Choice1Of2(Error(Conflict _))
                          | Choice1Of2(Ok()) -> ()
                          | Choice1Of2(Error e) -> failtestf "unexpected %A" e

                      do! expectConsistentAdvancement env s.Stage.Id

                  // Otherwise the close didn't happen in the middle of the votes and the test proved nothing.
                  Expect.isGreaterThan overlaps 0 "some votes were accepted and some refused around the close"
              })

          // The service checks first; these call the stores directly, as a request that passed the service's check
          // just before the stage closed would.
          testFileEnv "the stores refuse votes once the stage is closed or its closing time has come" (fun env ->
              task {
                  let publicVotes = PublicVoteStore env.Db :> IPublicVoteStore
                  let juryVotes = VoteStore env.Db :> IVoteStore
                  let now = env.Clock.GetUtcNow()

                  let closesAt = now.AddMinutes 10.0
                  let! timed = createWith env (teams 2) [ { publicStage "Timed" with ClosesAt = Some closesAt } ]
                  let! voter = newVoter env timed.Stage.Id
                  let fav = (option timed "Favorit").Id
                  let t = timed.Teams.Head.Id
                  let! before = publicVotes.Set(voter, t, Some fav, 3, closesAt.AddSeconds -1.0)
                  Expect.equal before Saved "before the closing time"
                  let! atTime = publicVotes.Set(voter, t, Some fav, 3, closesAt)
                  Expect.equal atTime NotTakingVotes "from the closing time on (not yet closed by the timer)"
                  let! removeLate = publicVotes.Set(voter, t, None, 3, closesAt)
                  Expect.equal removeLate NotTakingVotes "removing too"

                  let! s = createPublic env 2 AllTeams
                  let! voter = newVoter env s.Stage.Id
                  let fav = (option s "Favorit").Id
                  let! _ = env.Stages.Close s.Stage.Id
                  let! late = publicVotes.Set(voter, s.Teams.Head.Id, Some fav, 3, now)
                  Expect.equal late NotTakingVotes "public vote after closing"

                  let! jury = createContest env
                  let! juror = addJuror env jury.Stage.Id "Judy"
                  let! _ = env.Stages.Close jury.Stage.Id

                  let! saved =
                      juryVotes.Save(
                          { JurorId = juror
                            TeamId = jury.Teams.Head.Id
                            CriterionId = jury.Criteria.Head.Id
                            Score = 3 },
                          now
                      )

                  Expect.isFalse saved "jury score after closing"
              }) ]
