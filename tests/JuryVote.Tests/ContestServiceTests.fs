module JuryVote.Tests.ContestServiceTests

open System
open Expecto
open JuryVote.Core
open JuryVote.Data
open JuryVote.Tests.TestDb

[<Tests>]
let tests =
    testList
        "ContestService"
        [ testEnv "creates an open contest whose first stage is open with all teams" (fun env ->
              task {
                  let! s =
                      createWith env [ team "Alpha"; team "Beta" ] [ juryStage "Pre" pitchCriteria; juryStage "Final" [] ]

                  Expect.isTrue s.Contest.IsOpen "contest open"
                  Expect.equal s.Stage.Status Open "first stage open"
                  Expect.equal s.Stage.OpenedAt (Some(env.Clock.GetUtcNow())) "opened with the contest"
                  Expect.equal (s.Teams |> List.map _.Title) [ "Alpha"; "Beta" ] "all teams in pitch order"
                  Expect.equal (s.Criteria |> List.map _.Name) [ "Innovation"; "Fit" ] "criteria"
                  Expect.equal s.Contest.CreatedAt (env.Clock.GetUtcNow()) "created at uses the clock"

                  let! c = getContest env s.Contest.Id
                  Expect.equal (c.Stages |> List.map (fun o -> o.Stage.Name, o.Stage.Position, o.Stage.Status))
                      [ "Pre", 1, Open; "Final", 2, Planned ] "stages in order"
                  Expect.equal (c.Stages |> List.map _.TeamCount) [ 2; 0 ] "later stages get teams when they open"
              })

          testEnv "a contest can start without stages; the first stage added opens with all teams" (fun env ->
              task {
                  let! id = env.Contests.Create("Empty", [ team "A" ], [])
                  let cid = expectOk id
                  let! c = getContest env cid
                  Expect.isEmpty c.Stages "no stages"
                  Expect.isTrue c.Contest.IsOpen "open"
                  let! all = env.Contests.List()
                  let summary = all |> List.find (fun x -> x.Id = cid)
                  Expect.equal (summary.StageCount, summary.CurrentStageId) (0, None) "listed without a current stage"
                  let! saved = env.Contests.SaveTeams(cid, (c.Teams |> List.map (fun t -> { Id = Some t.Id; Title = t.Title; Subtitle = t.Subtitle })) @ [ team "B" ])
                  expectOk saved
                  let! copy = env.Contests.Duplicate cid
                  let! copy = getContest env (expectOk copy)
                  Expect.isEmpty copy.Stages "the copy has no stages either"

                  let! first = env.Contests.AddStage(cid, "Publikum", Public)
                  let! second = env.Contests.AddStage(cid, "Finale", Jury)
                  let first, second = expectOk first, expectOk second
                  let! c = getContest env cid
                  Expect.equal (c.Stages |> List.map (fun o -> o.Stage.Id, o.Stage.Position, o.Stage.Status, o.TeamCount))
                      [ first, 1, Open, 2; second, 2, Planned, 0 ] "the first opens with all teams, the next waits"
                  let! s = reload env first
                  Expect.isNonEmpty s.Options "public stage with default options"
              })

          testEnv "rejects invalid input" (fun env ->
              task {
                  let! noName = env.Contests.Create("  ", [], [])
                  Expect.isTrue (expectError noName |> isInvalid) "empty name"

                  let! badRange = env.Contests.Create("X", [], [ juryStage "J" [ criterion "C" 1.0 3 3 ] ])
                  Expect.isTrue (expectError badRange |> isInvalid) "min = max"

                  let! badWeight = env.Contests.Create("X", [], [ juryStage "J" [ criterion "C" 0.0 0 3 ] ])
                  Expect.isTrue (expectError badWeight |> isInvalid) "weight 0"

                  let! noTitle = env.Contests.Create("X", [ team "" ], [])
                  Expect.isTrue (expectError noTitle |> isInvalid) "empty team title"

                  let! noStageName = env.Contests.Create("X", [], [ juryStage " " [] ])
                  Expect.isTrue (expectError noStageName |> isInvalid) "empty stage name"

                  let! badRule = env.Contests.Create("X", [], [ { juryStage "J" [] with Advancement = TopN 0 } ])
                  Expect.isTrue (expectError badRule |> isInvalid) "top 0"

                  let badOption: VoteOptionInput = { Id = None; Name = "Favorit"; Points = 0; Count = 3 }
                  let! zeroPoints = env.Contests.Create("X", [], [ { publicStage "P" with Options = [ badOption ] } ])
                  Expect.isTrue (expectError zeroPoints |> isInvalid) "an option needs at least 1 point"
              })

          testEnv "lists open contests before ended ones, with their current stage" (fun env ->
              task {
                  let! first = createContest env
                  env.Clock.Advance(TimeSpan.FromMinutes 1.0)
                  let! second = createContest env
                  let! _ = addJuror env second.Stage.Id "Ann"
                  let! _ = env.Stages.Close first.Stage.Id
                  let! all = env.Contests.List()
                  Expect.equal (all |> List.map _.Id) [ second.Contest.Id; first.Contest.Id ] "order"
                  Expect.equal (all |> List.map _.TeamCount) [ 2; 2 ] "team counts"
                  Expect.equal (all |> List.map _.CurrentStageId) [ Some second.Stage.Id; Some first.Stage.Id ] "current stage"
                  Expect.equal (all |> List.map _.JurorCount) [ 1; 0 ] "jurors of the current stage"
                  Expect.isSome all[1].EndedAt "closing the only stage ended the contest"
              })

          testEnv "teams can change until the first stage has a juror, and its team list follows" (fun env ->
              task {
                  let! s = createContest env
                  let id = s.Contest.Id

                  let reordered = [ teamAsInput s.Teams[1]; team "Gamma" ] // Alpha removed, Beta first
                  let! saved = env.Contests.SaveTeams(id, reordered)
                  expectOk saved
                  let! c = getContest env id
                  Expect.equal (c.Teams |> List.map _.Title) [ "Beta"; "Gamma" ] "teams replaced"
                  let! s = reload env s.Stage.Id
                  Expect.equal (s.Teams |> List.map _.Title) [ "Beta"; "Gamma" ] "first stage follows"

                  let! _ = addJuror env s.Stage.Id "Ann"
                  let! locked = env.Contests.SaveTeams(id, [ team "Delta" ])
                  Expect.isTrue (expectError locked |> isConflict) "locked once jurors exist"
              })

          testEnv "rejects team ids of another contest" (fun env ->
              task {
                  let! a = createContest env
                  let! b = createContest env
                  let! result = env.Contests.SaveTeams(a.Contest.Id, [ teamAsInput b.Teams[0] ])
                  Expect.isTrue (expectError result |> isInvalid) "unknown team"
              })

          testEnv "an ended contest can't be renamed or get new teams" (fun env ->
              task {
                  let! s = createContest env
                  let! _ = env.Stages.Close s.Stage.Id
                  let! rename = env.Contests.Rename(s.Contest.Id, "New")
                  Expect.isTrue (expectError rename |> isConflict) "rename"
                  let! teams = env.Contests.SaveTeams(s.Contest.Id, [])
                  Expect.isTrue (expectError teams |> isConflict) "teams"
              })

          testEnv "duplicate copies the name and the stages with criteria and rules, and starts open" (fun env ->
              task {
                  let! s =
                      createWith
                          env
                          [ team "Alpha" ]
                          [ { juryStage "Pre" pitchCriteria with Advancement = TopN 3 }
                            juryStage "Final" [ criterion "Pitch" 1.0 1 10 ] ]

                  let! _ = addJuror env s.Stage.Id "Ann"
                  let! copyId = env.Contests.Duplicate s.Contest.Id
                  let! copy = getContest env (expectOk copyId)
                  Expect.equal copy.Contest.Name "Pitch Night (Kopie)" "name"
                  Expect.isTrue copy.Contest.IsOpen "open"
                  Expect.isEmpty copy.Teams "no teams"

                  Expect.equal (copy.Stages |> List.map (fun o -> o.Stage.Name, o.Stage.Advancement, o.Stage.Status))
                      [ "Pre", TopN 3, Open; "Final", AllTeams, Planned ] "stages"

                  let! first = reload env copy.Stages[0].Stage.Id
                  Expect.isEmpty first.Jurors "no jurors"

                  Expect.equal
                      (first.Criteria |> List.map (fun c -> c.Name, c.Weight, c.MinScore, c.MaxScore))
                      (s.Criteria |> List.map (fun c -> c.Name, c.Weight, c.MinScore, c.MaxScore))
                      "criteria"

                  Expect.notEqual (first.Criteria |> List.map _.Id) (s.Criteria |> List.map _.Id) "new ids"
                  let! second = reload env copy.Stages[1].Stage.Id
                  Expect.equal (second.Criteria |> List.map _.Name) [ "Pitch" ] "criteria of later stages"
              })

          testEnv "deleting a contest removes everything in it and ends its jurors' sessions" (fun env ->
              task {
                  let! d = createContest env
                  let! other = createContest env
                  let! ann = addJuror env d.Stage.Id "Ann"
                  let! bob = addJuror env other.Stage.Id "Bob"
                  let! _ = env.Voting.Vote(ann, d.Teams[0].Id, d.Criteria[0].Id, 3)
                  let! _ = env.Voting.Vote(bob, other.Teams[0].Id, other.Criteria[0].Id, 4)
                  let! _ = env.Stages.SetCurrentTeam(d.Stage.Id, Some d.Teams[0].Id)
                  let! deleted = env.Contests.Delete d.Contest.Id
                  expectOk deleted

                  let! gone = env.Contests.Get d.Contest.Id
                  Expect.isTrue (expectError gone |> isNotFound) "contest gone"
                  let! stageGone = env.Stages.Get d.Stage.Id
                  Expect.isTrue (expectError stageGone |> isNotFound) "stage gone"
                  let! annActive = env.Sessions.IsActive ann
                  Expect.isFalse annActive "juror of the deleted contest"
                  let! all = env.Contests.List()
                  Expect.equal (all |> List.map _.Id) [ other.Contest.Id ] "other contest stays"
                  let! bobActive = env.Sessions.IsActive bob
                  Expect.isTrue bobActive "juror of the other contest"
                  let! r = env.Stages.Results other.Stage.Id
                  let votes = (expectOk r).Votes
                  Expect.equal votes.Length 1 "other contest's votes stay"

                  let! again = env.Contests.Delete d.Contest.Id
                  Expect.isTrue (expectError again |> isNotFound) "unknown contest"
              })

          testEnv "ids of deleted jurors and contests are never reused" (fun env ->
              task {
                  let! d = createContest env
                  let! ann = addJuror env d.Stage.Id "Ann"
                  let! _ = env.Contests.Delete d.Contest.Id
                  let! next = createContest env
                  let! bob = addJuror env next.Stage.Id "Bob"
                  Expect.isGreaterThan next.Contest.Id d.Contest.Id "new contest id"
                  Expect.isGreaterThan next.Stage.Id d.Stage.Id "new stage id"
                  Expect.isGreaterThan bob ann "new juror id, so Ann's old cookie can't match Bob"
              })

          testEnv "migrations are applied only once" (fun env ->
              task {
                  let! applied = Migrations.run env.Db (env.Clock.GetUtcNow())
                  Expect.isEmpty applied "nothing left to apply"
                  Expect.isNonEmpty (Migrations.scripts ()) "scripts are embedded"
              }) ]
