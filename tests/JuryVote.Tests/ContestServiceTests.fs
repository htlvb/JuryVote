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
        [ testEnv "creates an open contest with teams and criteria in order" (fun env ->
              task {
                  let! d = createContest env
                  Expect.isTrue d.Contest.IsOpen "open"
                  Expect.equal (d.Teams |> List.map _.Title) [ "Alpha"; "Beta" ] "teams"
                  Expect.equal (d.Criteria |> List.map _.Name) [ "Innovation"; "Fit" ] "criteria"
                  Expect.equal d.Contest.CreatedAt (env.Clock.GetUtcNow()) "created at uses the clock"
              })

          testEnv "rejects invalid input" (fun env ->
              task {
                  let! noName = env.Contests.Create("  ", [], [])
                  Expect.isTrue (expectError noName |> isInvalid) "empty name"

                  let! badRange = env.Contests.Create("X", [ criterion "C" 1.0 3 3 ], [])
                  Expect.isTrue (expectError badRange |> isInvalid) "min = max"

                  let! badWeight = env.Contests.Create("X", [ criterion "C" 0.0 0 3 ], [])
                  Expect.isTrue (expectError badWeight |> isInvalid) "weight 0"

                  let! noTitle = env.Contests.Create("X", [], [ team "" ])
                  Expect.isTrue (expectError noTitle |> isInvalid) "empty team title"
              })

          testEnv "lists open contests before ended ones" (fun env ->
              task {
                  let! first = createContest env
                  env.Clock.Advance(TimeSpan.FromMinutes 1.0)
                  let! second = createContest env
                  let! _ = env.Contests.End first.Contest.Id
                  let! all = env.Contests.List()
                  Expect.equal (all |> List.map _.Id) [ second.Contest.Id; first.Contest.Id ] "order"
                  Expect.equal (all |> List.map _.TeamCount) [ 2; 2 ] "team counts"
              })

          testEnv "teams can change until the first juror is added" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Contest.Id

                  let reordered = [ teamAsInput d.Teams[1]; team "Gamma" ] // Alpha removed, Beta first
                  let! saved = env.Contests.SaveTeams(id, reordered)
                  expectOk saved
                  let! d = reload env id
                  Expect.equal (d.Teams |> List.map _.Title) [ "Beta"; "Gamma" ] "teams replaced"

                  let! _ = addJuror env id "Ann"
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

          testEnv "criteria text and weight stay editable, structure is locked once jurors exist" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Contest.Id
                  let! _ = addJuror env id "Ann"

                  let edited =
                      d.Criteria
                      |> List.map asInput
                      |> List.map (fun c -> { c with Name = c.Name + "!"; Weight = 3.0; Description = "Help" })

                  let! ok = env.Contests.SaveCriteria(id, edited)
                  expectOk ok
                  let! d = reload env id
                  Expect.equal (d.Criteria |> List.map _.Name) [ "Innovation!"; "Fit!" ] "renamed"
                  Expect.equal (d.Criteria |> List.map _.Weight) [ 3.0; 3.0 ] "reweighted"

                  let rangeChanged = d.Criteria |> List.map asInput |> List.mapi (fun i c -> if i = 0 then { c with MaxScore = 9 } else c)
                  let! r1 = env.Contests.SaveCriteria(id, rangeChanged)
                  Expect.isTrue (expectError r1 |> isConflict) "range change"

                  let added = (d.Criteria |> List.map asInput) @ [ criterion "New" 1.0 0 3 ]
                  let! r2 = env.Contests.SaveCriteria(id, added)
                  Expect.isTrue (expectError r2 |> isConflict) "adding"

                  let removed = [ asInput d.Criteria[0] ]
                  let! r3 = env.Contests.SaveCriteria(id, removed)
                  Expect.isTrue (expectError r3 |> isConflict) "removing"
              })

          testEnv "a changed weight is reflected in the results" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Contest.Id
                  let! jurorId = addJuror env id "Ann"
                  let! _ = env.Voting.Vote(jurorId, d.Teams[0].Id, d.Criteria[0].Id, 4)
                  let! r = env.Contests.Results id
                  let _, _, before = expectOk r
                  Expect.equal before.Ranking[0].Total 8.0 "2 × 4"

                  let! _ = env.Contests.SaveCriteria(id, d.Criteria |> List.map asInput |> List.map (fun c -> { c with Weight = 0.5 }))
                  let! r = env.Contests.Results id
                  let _, _, after = expectOk r
                  Expect.equal after.Ranking[0].Total 2.0 "0.5 × 4"
              })

          testEnv "now pitching must be a team of the contest and resets when the team is removed" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Contest.Id
                  let! bad = env.Contests.SetCurrentTeam(id, Some 999L)
                  Expect.isTrue (expectError bad |> isInvalid) "unknown team"

                  let! ok = env.Contests.SetCurrentTeam(id, Some d.Teams[1].Id)
                  expectOk ok
                  let! d2 = reload env id
                  Expect.equal d2.Contest.CurrentTeamId (Some d.Teams[1].Id) "set"

                  let! _ = env.Contests.SaveTeams(id, [ teamAsInput d.Teams[0] ])
                  let! d3 = reload env id
                  Expect.equal d3.Contest.CurrentTeamId None "reset with the removed team"
              })

          testEnv "an ended contest is read-only and can't be ended again" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Contest.Id
                  env.Clock.Advance(TimeSpan.FromHours 2.0)
                  let! ended = env.Contests.End id
                  expectOk ended
                  let! d = reload env id
                  Expect.equal d.Contest.EndedAt (Some(env.Clock.GetUtcNow())) "ended at uses the clock"

                  let! again = env.Contests.End id
                  Expect.isTrue (expectError again |> isConflict) "end twice"
                  let! rename = env.Contests.Rename(id, "New")
                  Expect.isTrue (expectError rename |> isConflict) "rename"
                  let! criteria = env.Contests.SaveCriteria(id, d.Criteria |> List.map asInput)
                  Expect.isTrue (expectError criteria |> isConflict) "criteria"
              })

          testEnv "duplicate copies name and criteria only and starts open" (fun env ->
              task {
                  let! d = createContest env
                  let! _ = addJuror env d.Contest.Id "Ann"
                  let! _ = env.Contests.End d.Contest.Id
                  let! copyId = env.Contests.Duplicate d.Contest.Id
                  let! copy = reload env (expectOk copyId)
                  Expect.equal copy.Contest.Name "Pitch Night (copy)" "name"
                  Expect.isTrue copy.Contest.IsOpen "open"
                  Expect.isEmpty copy.Teams "no teams"
                  Expect.isEmpty copy.Jurors "no jurors"

                  Expect.equal
                      (copy.Criteria |> List.map (fun c -> c.Name, c.Weight, c.MinScore, c.MaxScore))
                      (d.Criteria |> List.map (fun c -> c.Name, c.Weight, c.MinScore, c.MaxScore))
                      "criteria"

                  Expect.notEqual (copy.Criteria |> List.map _.Id) (d.Criteria |> List.map _.Id) "new ids"
              })

          testEnv "removing a juror removes their votes" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Contest.Id
                  let! ann = addJuror env id "Ann"
                  let! _ = env.Voting.Vote(ann, d.Teams[0].Id, d.Criteria[0].Id, 5)
                  let! removed = env.Contests.RemoveJuror(id, ann)
                  expectOk removed
                  let! r = env.Contests.Results id
                  let details, votes, results = expectOk r
                  Expect.isEmpty details.Jurors "juror gone"
                  Expect.isEmpty votes "votes gone"
                  Expect.equal results.Ranking[0].Total 0.0 "no score"
              })

          testEnv "jurors of another contest can't be renamed through this contest" (fun env ->
              task {
                  let! a = createContest env
                  let! b = createContest env
                  let! annInB = addJuror env b.Contest.Id "Ann"
                  let! result = env.Contests.RenameJuror(a.Contest.Id, annInB, "Bob")
                  Expect.isTrue (expectError result |> isNotFound) "not in contest"
              })

          testEnv "presentation is only available for ended contests, from last to first" (fun env ->
              task {
                  let! d = createContest env
                  let id = d.Contest.Id
                  let! ann = addJuror env id "Ann"
                  let! _ = env.Voting.Vote(ann, d.Teams[1].Id, d.Criteria[0].Id, 5) // Beta = 10
                  let! _ = env.Voting.Vote(ann, d.Teams[0].Id, d.Criteria[0].Id, 1) // Alpha = 2

                  let! whileOpen = env.Contests.Presentation id
                  Expect.isTrue (expectError whileOpen |> isConflict) "still open"

                  let! _ = env.Contests.End id
                  let! p = env.Contests.Presentation id
                  let _, maxTotal, slides = expectOk p
                  Expect.equal maxTotal 20.0 "2×5 + 1×10"
                  Expect.equal (slides |> List.map (fun s -> s.Rank, s.Team.Title)) [ 2, "Alpha"; 1, "Beta" ] "last first"
              })

          testEnv "deleting a contest removes everything in it and ends its jurors' sessions" (fun env ->
              task {
                  let! d = createContest env
                  let! other = createContest env
                  let id = d.Contest.Id
                  let! ann = addJuror env id "Ann"
                  let! bob = addJuror env other.Contest.Id "Bob"
                  let! _ = env.Voting.Vote(ann, d.Teams[0].Id, d.Criteria[0].Id, 3)
                  let! _ = env.Voting.Vote(bob, other.Teams[0].Id, other.Criteria[0].Id, 4)
                  let! _ = env.Contests.SetCurrentTeam(id, Some d.Teams[0].Id)
                  let! pending = env.Pairing.Start "dev-x"
                  let! deleted = env.Contests.Delete id
                  expectOk deleted

                  let! gone = env.Contests.Get id
                  Expect.isTrue (expectError gone |> isNotFound) "contest gone"
                  let! annActive = env.Sessions.IsActive ann
                  Expect.isFalse annActive "juror of the deleted contest"
                  let! all = env.Contests.List()
                  Expect.equal (all |> List.map _.Id) [ other.Contest.Id ] "other contest stays"
                  let! bobActive = env.Sessions.IsActive bob
                  Expect.isTrue bobActive "juror of the other contest"
                  let! r = env.Contests.Results other.Contest.Id
                  let _, votes, _ = expectOk r
                  Expect.equal votes.Length 1 "other contest's votes stay"
                  let! check = env.Pairing.Check pending
                  expectOk check // pending codes aren't tied to a contest

                  let! again = env.Contests.Delete id
                  Expect.isTrue (expectError again |> isNotFound) "unknown contest"
              })

          testEnv "ids of deleted jurors and contests are never reused" (fun env ->
              task {
                  let! d = createContest env
                  let! ann = addJuror env d.Contest.Id "Ann"
                  let! _ = env.Contests.Delete d.Contest.Id
                  let! next = createContest env
                  let! bob = addJuror env next.Contest.Id "Bob"
                  Expect.isGreaterThan next.Contest.Id d.Contest.Id "new contest id"
                  Expect.isGreaterThan bob ann "new juror id, so Ann's old cookie can't match Bob"
              })

          testEnv "migrations are applied only once" (fun env ->
              task {
                  let! applied = Migrations.run env.Db (env.Clock.GetUtcNow())
                  Expect.isEmpty applied "nothing left to apply"
                  Expect.isNonEmpty (Migrations.scripts ()) "scripts are embedded"
              }) ]
