module JuryVote.Tests.VotingServiceTests

open Expecto
open JuryVote.Core
open JuryVote.Tests.TestDb

[<Tests>]
let tests =
    testList
        "VotingService"
        [ testEnv "a juror sees their stage and only their own votes" (fun env ->
              task {
                  let! d = createContest env
                  let! ann = addJuror env d.Stage.Id "Ann"
                  let! bob = addJuror env d.Stage.Id "Bob"
                  let! _ = env.Voting.Vote(ann, d.Teams[0].Id, d.Criteria[0].Id, 3)
                  let! _ = env.Voting.Vote(bob, d.Teams[0].Id, d.Criteria[0].Id, 5)
                  let! ballot = env.Voting.Ballot ann
                  let b = expectOk ballot
                  Expect.equal b.Juror.Name "Ann" "name"
                  Expect.equal (b.Teams |> List.map _.Title) [ "Alpha"; "Beta" ] "teams"
                  Expect.equal (b.Votes |> List.map _.Score) [ 3 ] "own votes only"
              })

          testEnv "voting again replaces the score" (fun env ->
              task {
                  let! d = createContest env
                  let! ann = addJuror env d.Stage.Id "Ann"
                  let! _ = env.Voting.Vote(ann, d.Teams[0].Id, d.Criteria[1].Id, 3)
                  let! _ = env.Voting.Vote(ann, d.Teams[0].Id, d.Criteria[1].Id, 7)
                  let! ballot = env.Voting.Ballot ann
                  Expect.equal ((expectOk ballot).Votes |> List.map _.Score) [ 7 ] "replaced"
              })

          testEnv "scores outside the criterion range are rejected" (fun env ->
              task {
                  let! d = createContest env
                  let! ann = addJuror env d.Stage.Id "Ann"
                  let! tooLow = env.Voting.Vote(ann, d.Teams[0].Id, d.Criteria[0].Id, 0) // range 1-5
                  Expect.isTrue (expectError tooLow |> isInvalid) "below min"
                  let! tooHigh = env.Voting.Vote(ann, d.Teams[0].Id, d.Criteria[0].Id, 6)
                  Expect.isTrue (expectError tooHigh |> isInvalid) "above max"
              })

          testEnv "teams and criteria of another stage are rejected" (fun env ->
              task {
                  let! a = createContest env
                  let! b = createContest env
                  let! ann = addJuror env a.Stage.Id "Ann"
                  let! otherTeam = env.Voting.Vote(ann, b.Teams[0].Id, a.Criteria[0].Id, 3)
                  Expect.isTrue (expectError otherTeam |> isInvalid) "team"
                  let! otherCriterion = env.Voting.Vote(ann, a.Teams[0].Id, b.Criteria[0].Id, 3)
                  Expect.isTrue (expectError otherCriterion |> isInvalid) "criterion"
              })

          testEnv "after the stage closed, votes are rejected and the session is inactive" (fun env ->
              task {
                  let! d = createContest env
                  let! ann = addJuror env d.Stage.Id "Ann"
                  let! active = env.Sessions.IsActive ann
                  Expect.isTrue active "active while open"

                  let! _ = env.Stages.Close d.Stage.Id
                  let! vote = env.Voting.Vote(ann, d.Teams[0].Id, d.Criteria[0].Id, 3)
                  Expect.isTrue (expectError vote |> isConflict) "vote"
                  let! ballot = env.Voting.Ballot ann
                  Expect.isTrue (expectError ballot |> isConflict) "ballot"
                  let! active = env.Sessions.IsActive ann
                  Expect.isFalse active "inactive"
              })

          testEnv "a removed juror has no session" (fun env ->
              task {
                  let! d = createContest env
                  let! ann = addJuror env d.Stage.Id "Ann"
                  let! _ = env.Stages.RemoveJuror(d.Stage.Id, ann)
                  let! active = env.Sessions.IsActive ann
                  Expect.isFalse active "inactive"
                  let! ballot = env.Voting.Ballot ann
                  Expect.isTrue (expectError ballot |> isNotFound) "ballot"
              }) ]
