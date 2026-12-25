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
                  let before = (expectOk r).Scores
                  Expect.equal before.Ranking[0].Total 8.0 "2 × 4"

                  let! _ = env.Stages.SaveCriteria(id, d.Criteria |> List.map asInput |> List.map (fun c -> { c with Weight = 0.5 }))
                  let! r = env.Stages.Results id
                  let after = (expectOk r).Scores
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

                  Expect.equal pre.Stage.Status Open "open without jury"
                  let! ann = addJuror env pre.Stage.Id "Ann"
                  let! running = reload env pre.Stage.Id
                  Expect.equal running.Stage.Status Running "running with a juror"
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
                  let! closedPre = reload env pre.Stage.Id
                  Expect.equal closedPre.Stage.Status Closed "previous stage closed"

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
                  let res = expectOk r
                  let details, votes, results = res.Details, res.Votes, res.Scores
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
              })

          testEnv "stages can be added, reordered and deleted until they open" (fun env ->
              task {
                  let! s = createContest env
                  let cid = s.Contest.Id
                  let! b = env.Contests.AddStage(cid, "Semi", Jury)
                  let! c = env.Contests.AddStage(cid, "Final", Jury)
                  let b, c = expectOk b, expectOk c
                  let! moved = env.Contests.MoveStage(cid, c, -1)
                  expectOk moved
                  let! contest = getContest env cid
                  Expect.equal (contest.Stages |> List.map (fun o -> o.Stage.Name, o.Stage.Position)) [ "Jury", 1; "Final", 2; "Semi", 3 ] "moved"

                  let! openOne = env.Contests.MoveStage(cid, c, -1)
                  Expect.isTrue (expectError openOne |> isConflict) "can't move before the open stage"
                  let! deleteOpen = env.Contests.DeleteStage(cid, s.Stage.Id)
                  Expect.isTrue (expectError deleteOpen |> isConflict) "can't delete the open stage"

                  let! deleted = env.Contests.DeleteStage(cid, c)
                  expectOk deleted
                  let! contest = getContest env cid
                  Expect.equal (contest.Stages |> List.map (fun o -> o.Stage.Name, o.Stage.Position)) [ "Jury", 1; "Semi", 2 ] "renumbered"
                  ignore b
              })

          testEnv "settings: the closing time is fixed once the stage is running, weights add up to 100 and only count earlier stages" (fun env ->
              task {
                  let! s = createWith env [ team "A" ] [ juryStage "Pre" pitchCriteria; juryStage "Final" pitchCriteria ]
                  let! contest = getContest env s.Contest.Id
                  let finalId = contest.Stages[1].Stage.Id
                  let later = env.Clock.GetUtcNow().AddHours 2.0

                  let settings name closesAt weights : StageSettings =
                      { Name = name
                        Kind = Jury
                        PublicResults = false
                        ClosesAt = closesAt
                        Advancement = TopN 1
                        Weights = weights }

                  let! changeOpen = env.Stages.SaveSettings(s.Stage.Id, settings "Pre" (Some later) [])
                  expectOk changeOpen
                  let! pre = reload env s.Stage.Id
                  Expect.equal pre.Stage.ClosesAt (Some later) "an open stage (no jury yet) can still change its closing time"

                  let! _ = addJuror env s.Stage.Id "Ann"
                  let! pre = reload env s.Stage.Id
                  Expect.equal pre.Stage.Status Running "running once a juror joined"
                  let! changeRunning = env.Stages.SaveSettings(s.Stage.Id, settings "Pre" None [])
                  Expect.isTrue (expectError changeRunning |> isConflict) "closing time of a running stage"
                  let! renameRunning = env.Stages.SaveSettings(s.Stage.Id, settings "Pre-selection" (Some later) [])
                  expectOk renameRunning

                  let! past = env.Stages.SaveSettings(finalId, settings "Final" (Some(env.Clock.GetUtcNow().AddHours -1.0)) [])
                  Expect.isTrue (expectError past |> isInvalid) "closing time in the past"

                  let w id weight = { SourceStageId = id; Weight = weight }
                  let! badSum = env.Stages.SaveSettings(finalId, settings "Final" None [ w s.Stage.Id 30.0; w finalId 30.0 ])
                  Expect.isTrue (expectError badSum |> isInvalid) "weights must add up to 100"
                  let! forward = env.Stages.SaveSettings(s.Stage.Id, settings "Pre" (Some later) [ w s.Stage.Id 50.0; w finalId 50.0 ])
                  Expect.isTrue (expectError forward |> isInvalid) "can't count a later stage"

                  let! ok = env.Stages.SaveSettings(finalId, settings "Grand final" (Some later) [ w s.Stage.Id 30.0; w finalId 70.0 ])
                  expectOk ok
                  let! final = reload env finalId
                  Expect.equal (final.Stage.Name, final.Stage.ClosesAt, final.Stage.Advancement) ("Grand final", Some later, TopN 1) "saved"
                  Expect.equal final.Weights [ w s.Stage.Id 30.0; w finalId 70.0 ] "weights"
                  Expect.isTrue final.IsCombined "combined"

                  let! reset = env.Stages.SaveSettings(finalId, settings "Grand final" (Some later) [ w finalId 100.0 ])
                  expectOk reset
                  let! final = reload env finalId
                  Expect.isEmpty final.Weights "100 % for the stage itself is the default"
              })

          testEnv "a combined ranking decides who advances and is shown in the results" (fun env ->
              task {
                  let! pre =
                      createWith env [ team "A"; team "B" ] [ juryStage "Pre" pitchCriteria; juryStage "Semi" pitchCriteria; juryStage "Final" pitchCriteria ]

                  let! ann = addJuror env pre.Stage.Id "Ann"
                  do! voteInnovation env pre ann [ 1; 5 ] // pre: A 2/20 = 10 %, B 10/20 = 50 %
                  let! _ = env.Stages.Close pre.Stage.Id
                  let! contest = getContest env pre.Contest.Id
                  let semiId = contest.Stages[1].Stage.Id
                  let w id weight = { SourceStageId = id; Weight = weight }

                  let! _ =
                      env.Stages.SaveSettings(
                          semiId,
                          { Name = "Semi"; Kind = Jury; PublicResults = false; ClosesAt = None; Advancement = TopN 1; Weights = [ w pre.Stage.Id 50.0; w semiId 50.0 ] }
                      )

                  let! semi = reload env semiId
                  let! bob = addJuror env semiId "Bob"
                  do! voteInnovation env semi bob [ 5; 3 ] // semi: A 10/20 = 50 %, B 6/20 = 30 %

                  let! r = env.Stages.Results semiId
                  let res = expectOk r
                  Expect.equal (res.Standings |> List.map (fun s -> s.Team.Title, s.Rank, s.Percent)) [ "B", 1, 40.0; "A", 2, 30.0 ] "B leads overall"
                  Expect.equal (res.Scores.Ranking |> List.map (fun t -> t.Team.Title, t.Rank)) [ "A", 1; "B", 2 ] "A won this stage"
                  Expect.equal res.Advancing (set [ semi.Teams[1].Id ]) "preview: B advances"

                  let! _ = env.Stages.Close semiId
                  let! final = reload env contest.Stages[2].Stage.Id
                  Expect.equal (final.Teams |> List.map _.Title) [ "B" ] "B advanced"
                  let! p = env.Stages.Presentation semiId
                  let _, _, slides = expectOk p
                  Expect.equal (slides |> List.map (fun s -> s.Team.Title, s.Advances)) [ "A", false; "B", true ] "presentation marks who advanced"
              })

          testEnv "the team list of an opened later stage can change until its first juror" (fun env ->
              task {
                  let! pre =
                      createWith env [ team "A"; team "B"; team "C" ] [ { juryStage "Pre" pitchCriteria with Advancement = TopN 1 }; juryStage "Final" pitchCriteria ]

                  let! ann = addJuror env pre.Stage.Id "Ann"
                  do! voteInnovation env pre ann [ 5; 3; 1 ]
                  let! _ = env.Stages.Close pre.Stage.Id
                  let! contest = getContest env pre.Contest.Id
                  let! final = reload env contest.Stages[1].Stage.Id
                  Expect.equal (final.Teams |> List.map _.Title) [ "A" ] "rule: top 1"
                  Expect.equal (final.PreviousTeams |> List.map _.Title) [ "A"; "B"; "C" ] "candidates"

                  let a, b = pre.Teams[0].Id, pre.Teams[1].Id
                  let! wildcard = env.Stages.SaveTeams(final.Stage.Id, [ a; b ])
                  expectOk wildcard
                  let! final = reload env final.Stage.Id
                  Expect.equal (final.Teams |> List.map _.Title) [ "A"; "B" ] "wildcard added"

                  let! unknown = env.Stages.SaveTeams(final.Stage.Id, [ 999L ])
                  Expect.isTrue (expectError unknown |> isInvalid) "only teams of the previous stage"
                  let! firstStage = env.Stages.SaveTeams(pre.Stage.Id, [ a ])
                  Expect.isTrue (expectError firstStage |> isConflict) "the first stage is closed"

                  let! _ = addJuror env final.Stage.Id "Bob"
                  let! locked = env.Stages.SaveTeams(final.Stage.Id, [ a ])
                  Expect.isTrue (expectError locked |> isConflict) "fixed once a juror joined"
              })

          testEnv "a stage with a closing time stops taking votes then and is closed by CloseDue" (fun env ->
              task {
                  let! s = createWith env [ team "A"; team "B" ] [ juryStage "Pre" pitchCriteria; juryStage "Final" pitchCriteria ]
                  let! contest = getContest env s.Contest.Id
                  let finalId = contest.Stages[1].Stage.Id
                  let closesAt = env.Clock.GetUtcNow().AddHours 1.0

                  let! _ =
                      env.Stages.SaveSettings(finalId, { Name = "Final"; Kind = Jury; PublicResults = false; ClosesAt = Some closesAt; Advancement = AllTeams; Weights = [] })

                  let! _ = env.Stages.Close s.Stage.Id
                  let! final = reload env finalId
                  let! ann = addJuror env finalId "Ann"
                  let! before = env.Voting.Vote(ann, final.Teams[0].Id, final.Criteria[0].Id, 3)
                  expectOk before
                  let! nothingDue = env.Stages.CloseDue()
                  Expect.equal nothingDue 0 "not yet"

                  env.Clock.Advance(TimeSpan.FromHours 1.0)
                  let! late = env.Voting.Vote(ann, final.Teams[0].Id, final.Criteria[0].Id, 4)
                  Expect.isTrue (expectError late |> isConflict) "no votes at the closing time, even before CloseDue ran"

                  env.Clock.Advance(TimeSpan.FromSeconds 4.0) // the periodic check runs a little later
                  let! closed = env.Stages.CloseDue()
                  Expect.equal closed 1 "closed"
                  let! c = getContest env s.Contest.Id
                  Expect.equal c.Contest.EndedAt (Some closesAt) "last stage: contest ended at the closing time"
              }) ]
