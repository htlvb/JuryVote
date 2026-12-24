module JuryVote.Tests.StageServiceTests

open System
open Expecto
open JuryVote.Core
open JuryVote.Tests.TestDb

/// Votes Innovation (w2) for each team, so the totals are 2 × score.
let private voteInnovation (env: Env) (stage: StageDetails) jurorId (scores: int list) =
    task {
        for t, score in List.zip stage.Teams scores do
            let! r = env.Voting.Vote(jurorId, t.Id, stage.Criteria[0].Id, score)
            expectOk r
    }

[<Tests>]
let tests =
    testList
        "StageService"
        [ testEnv "criteria text and weight stay editable, structure is locked once jurors exist" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Stage.Id
                  let! _ = addJuror env id "Ann"

                  let edited =
                      d.Criteria
                      |> List.map asInput
                      |> List.map (fun c -> { c with Name = c.Name + "!"; Weight = 3.0; Description = "Help" })

                  let! ok = env.Stages.SaveCriteria(id, edited)
                  expectOk ok
                  let! d = reload env id
                  Expect.equal (d.Criteria |> List.map _.Name) [ "Innovation!"; "Fit!" ] "renamed"
                  Expect.equal (d.Criteria |> List.map _.Weight) [ 3.0; 3.0 ] "reweighted"

                  let rangeChanged = d.Criteria |> List.map asInput |> List.mapi (fun i c -> if i = 0 then { c with MaxScore = 9 } else c)
                  let! r1 = env.Stages.SaveCriteria(id, rangeChanged)
                  Expect.isTrue (expectError r1 |> isConflict) "range change"

                  let added = (d.Criteria |> List.map asInput) @ [ criterion "New" 1.0 0 3 ]
                  let! r2 = env.Stages.SaveCriteria(id, added)
                  Expect.isTrue (expectError r2 |> isConflict) "adding"

                  let removed = [ asInput d.Criteria[0] ]
                  let! r3 = env.Stages.SaveCriteria(id, removed)
                  Expect.isTrue (expectError r3 |> isConflict) "removing"
              })

          testEnv "criteria of a later stage can be prepared before it opens" (fun env ->
              task {
                  let! s = createWith env [ team "A" ] [ juryStage "Pre" pitchCriteria; juryStage "Final" [] ]
                  let! c = getContest env s.Contest.Id
                  let finalId = c.Stages[1].Stage.Id
                  let! saved = env.Stages.SaveCriteria(finalId, [ criterion "Pitch" 1.0 1 10 ])
                  expectOk saved
                  let! final = reload env finalId
                  Expect.equal (final.Criteria |> List.map _.Name) [ "Pitch" ] "saved"
                  let! pitching = env.Stages.SetCurrentTeam(finalId, None)
                  Expect.isTrue (expectError pitching |> isConflict) "now pitching only in the open stage"
              })

          testEnv "a changed weight is reflected in the results" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Stage.Id
                  let! jurorId = addJuror env id "Ann"
                  let! _ = env.Voting.Vote(jurorId, d.Teams[0].Id, d.Criteria[0].Id, 4)
                  let! r = env.Stages.Results id
                  let _, _, before = expectOk r
                  Expect.equal before.Ranking[0].Total 8.0 "2 × 4"

                  let! _ = env.Stages.SaveCriteria(id, d.Criteria |> List.map asInput |> List.map (fun c -> { c with Weight = 0.5 }))
                  let! r = env.Stages.Results id
                  let _, _, after = expectOk r
                  Expect.equal after.Ranking[0].Total 2.0 "0.5 × 4"
              })

          testEnv "now pitching must be a team of the stage and resets when the team is removed" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Stage.Id
                  let! bad = env.Stages.SetCurrentTeam(id, Some 999L)
                  Expect.isTrue (expectError bad |> isInvalid) "unknown team"

                  let! ok = env.Stages.SetCurrentTeam(id, Some d.Teams[1].Id)
                  expectOk ok
                  let! d2 = reload env id
                  Expect.equal d2.Stage.CurrentTeamId (Some d.Teams[1].Id) "set"

                  let! _ = env.Contests.SaveTeams(d.Contest.Id, [ teamAsInput d.Teams[0] ])
                  let! d3 = reload env id
                  Expect.equal d3.Stage.CurrentTeamId None "reset with the removed team"
              })

          testEnv "closing the last stage ends the contest; the stage is read-only afterwards" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Stage.Id
                  env.Clock.Advance(TimeSpan.FromHours 2.0)
                  let! closed = env.Stages.Close id
                  expectOk closed
                  let! d = reload env id
                  Expect.equal d.Stage.ClosedAt (Some(env.Clock.GetUtcNow())) "closed at uses the clock"
                  Expect.equal d.Contest.EndedAt (Some(env.Clock.GetUtcNow())) "contest ended"

                  let! again = env.Stages.Close id
                  Expect.isTrue (expectError again |> isConflict) "close twice"
                  let! criteria = env.Stages.SaveCriteria(id, d.Criteria |> List.map asInput)
                  Expect.isTrue (expectError criteria |> isConflict) "criteria"
                  let! pitching = env.Stages.SetCurrentTeam(id, Some d.Teams[0].Id)
                  Expect.isTrue (expectError pitching |> isConflict) "now pitching"
              })

          testEnv "closing a stage opens the next one with the advancing teams; ties at the cut-off advance" (fun env ->
              task {
                  let! pre =
                      createWith
                          env
                          [ team "A"; team "B"; team "C"; team "D" ]
                          [ { juryStage "Pre" pitchCriteria with Advancement = TopN 2 }; juryStage "Final" pitchCriteria ]

                  let! ann = addJuror env pre.Stage.Id "Ann"
                  do! voteInnovation env pre ann [ 5; 3; 3; 1 ] // A 10, B 6, C 6, D 2: B and C share 2nd place
                  let! _ = env.Stages.SetCurrentTeam(pre.Stage.Id, Some pre.Teams[0].Id)
                  env.Clock.Advance(TimeSpan.FromHours 1.0)
                  let! closed = env.Stages.Close pre.Stage.Id
                  expectOk closed

                  let! c = getContest env pre.Contest.Id
                  Expect.isTrue c.Contest.IsOpen "contest still open"
                  let! final = reload env c.Stages[1].Stage.Id
                  Expect.equal final.Stage.Status Open "next stage open"
                  Expect.equal final.Stage.OpenedAt (Some(env.Clock.GetUtcNow())) "opened when the previous closed"
                  Expect.equal (final.Teams |> List.map _.Title) [ "A"; "B"; "C" ] "top 2 plus the tie, in pitch order"
                  Expect.isEmpty final.Jurors "jurors are per stage"

                  let! pre = reload env pre.Stage.Id
                  Expect.equal pre.Stage.CurrentTeamId None "now pitching cleared"
                  let! annActive = env.Sessions.IsActive ann
                  Expect.isFalse annActive "jurors of the closed stage are signed out"
                  let! vote = env.Voting.Vote(ann, pre.Teams[0].Id, pre.Criteria[0].Id, 1)
                  Expect.isTrue (expectError vote |> isConflict) "no more votes in the closed stage"

                  let! bob = addJuror env final.Stage.Id "Bob"
                  let! dropped = env.Voting.Vote(bob, pre.Teams[3].Id, final.Criteria[0].Id, 5)
                  Expect.isTrue (expectError dropped |> isInvalid) "eliminated team"
              })

          testEnv "removing a juror removes their votes" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Stage.Id
                  let! ann = addJuror env id "Ann"
                  let! _ = env.Voting.Vote(ann, d.Teams[0].Id, d.Criteria[0].Id, 5)
                  let! removed = env.Stages.RemoveJuror(id, ann)
                  expectOk removed
                  let! r = env.Stages.Results id
                  let details, votes, results = expectOk r
                  Expect.isEmpty details.Jurors "juror gone"
                  Expect.isEmpty votes "votes gone"
                  Expect.equal results.Ranking[0].Total 0.0 "no score"
              })

          testEnv "jurors of another stage can't be renamed through this stage" (fun env ->
              task {
                  let! a = createContest env
                  let! b = createContest env
                  let! annInB = addJuror env b.Stage.Id "Ann"
                  let! result = env.Stages.RenameJuror(a.Stage.Id, annInB, "Bob")
                  Expect.isTrue (expectError result |> isNotFound) "not in stage"
              })

          testEnv "presentation is only available for closed stages, from last to first" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Stage.Id
                  let! ann = addJuror env id "Ann"
                  let! _ = env.Voting.Vote(ann, d.Teams[1].Id, d.Criteria[0].Id, 5) // Beta = 10
                  let! _ = env.Voting.Vote(ann, d.Teams[0].Id, d.Criteria[0].Id, 1) // Alpha = 2

                  let! whileOpen = env.Stages.Presentation id
                  Expect.isTrue (expectError whileOpen |> isConflict) "still open"

                  let! _ = env.Stages.Close id
                  let! p = env.Stages.Presentation id
                  let _, maxTotal, slides = expectOk p
                  Expect.equal maxTotal 20.0 "2×5 + 1×10"
                  Expect.equal (slides |> List.map (fun s -> s.Rank, s.Team.Title)) [ 2, "Alpha"; 1, "Beta" ] "last first"
              }) ]
