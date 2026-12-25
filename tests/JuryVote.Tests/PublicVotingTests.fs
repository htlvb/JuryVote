module JuryVote.Tests.PublicVotingTests

open System
open Expecto
open JuryVote.Core
open JuryVote.Tests.TestDb

/// A contest whose first stage is public (Favorit 1 point × 3 teams, Topfavorit 2 points × 1 team),
/// followed by a jury final. Returns the public stage.
let private createPublic (env: Env) (teams: string list) (publicStage: StageInput) =
    createWith env (teams |> List.map team) [ publicStage; juryStage "Final" pitchCriteria ]

let private issueOne (env: Env) (stageId: int64) =
    task {
        let! issued = env.Public.Issue(stageId, "screen-a", 1, "issuer")
        let slots, _ = expectOk issued
        return slots.Head.Code
    }

let private newVoter (env: Env) (stageId: int64) =
    task {
        let! code = issueOne env stageId
        let! session = env.Public.Redeem(code, None)
        return (expectOk session).VoterId
    }

let private optionNamed (stage: StageDetails) name =
    stage.Options |> List.find (fun o -> o.Name = name) |> _.Id

[<Tests>]
let tests =
    testList
        "PublicVoting"
        [ testEnv "a public stage starts with the default options" (fun env ->
              task {
                  let! s = createPublic env [ "A" ] (publicStage "Audience")
                  Expect.equal s.Stage.Kind Public "public"
                  Expect.equal (s.Options |> List.map (fun o -> o.Name, o.Points, o.Count)) [ "Favorit", 1, 3; "Topfavorit", 2, 1 ] "defaults"
                  Expect.equal s.Stage.Status Open "open without voters"
              })

          testEnv "a screen keeps one code per tile; redeemed codes are replaced, dropped tiles expire" (fun env ->
              task {
                  let! s = createPublic env [ "A"; "B" ] (publicStage "Audience")
                  for tiles in [ 3; 6; 9 ] do
                      let! badLayout = env.Public.Issue(s.Stage.Id, "screen-a", tiles, "issuer")
                      Expect.isTrue (expectError badLayout |> isInvalid) $"{tiles} tiles isn't a layout"

                  let! four = env.Public.Issue(s.Stage.Id, "screen-a", 4, "issuer")
                  let four, issued = expectOk four
                  Expect.equal (four |> List.map _.Slot) [ 0; 1; 2; 3 ] "four tiles"
                  Expect.equal issued 0 "nothing redeemed yet"
                  let! again = env.Public.Issue(s.Stage.Id, "screen-a", 4, "issuer")
                  Expect.equal (fst (expectOk again)) four "polling keeps the codes"

                  let! other = env.Public.Issue(s.Stage.Id, "screen-b", 1, "issuer")
                  Expect.notEqual (fst (expectOk other)).Head.Code four.Head.Code "screens have their own codes"

                  let! redeemed = env.Public.Redeem(four[1].Code, None)
                  expectOk redeemed |> ignore
                  let! afterRedeem = env.Public.Issue(s.Stage.Id, "screen-a", 4, "issuer")
                  let afterRedeem, issued = expectOk afterRedeem
                  Expect.notEqual afterRedeem[1].Code four[1].Code "the redeemed tile shows a new code"
                  Expect.equal afterRedeem[0].Code four[0].Code "other tiles keep theirs"
                  Expect.equal issued 1 "one code redeemed on this screen"

                  let! two = env.Public.Issue(s.Stage.Id, "screen-a", 2, "issuer")
                  Expect.equal (fst (expectOk two) |> List.map _.Code) [ four[0].Code; afterRedeem[1].Code ] "joined: first tiles stay"
                  let! dropped = env.Public.Redeem(four[3].Code, None)
                  Expect.isTrue (expectError dropped |> isNotFound) "a dropped tile's code expired"
              })

          testEnv "codes can only be issued for an open public stage with teams" (fun env ->
              task {
                  let! jury = createContest env
                  let! notPublic = env.Public.Issue(jury.Stage.Id, "screen-a", 1, "issuer")
                  Expect.isTrue (expectError notPublic |> isNotFound) "jury stage"

                  let! noTeams = createPublic env [] (publicStage "Audience")
                  let! empty = env.Public.Issue(noTeams.Stage.Id, "screen-a", 1, "issuer")
                  Expect.isTrue (expectError empty |> isConflict) "no teams"

                  let! s = createPublic env [ "A" ] (publicStage "Audience")
                  let! code = issueOne env s.Stage.Id
                  let! _ = env.Stages.Close s.Stage.Id
                  let! closed = env.Public.Issue(s.Stage.Id, "screen-a", 1, "issuer")
                  Expect.isTrue (expectError closed |> isConflict) "closed"
                  let! late = env.Public.Redeem(code, None)
                  Expect.isTrue (expectError late |> isNotFound) "closing drops unredeemed codes"
              })

          testEnv "a code is single use; the voter cookie lasts until closing + 1 h or 1 day" (fun env ->
              task {
                  let! s = createPublic env [ "A" ] (publicStage "Audience")
                  let! code = issueOne env s.Stage.Id
                  let! first = env.Public.Redeem(code, None)
                  let session = expectOk first
                  Expect.equal session.ExpiresAt (env.Clock.GetUtcNow().AddDays 1.0) "manual closing: 1 day"
                  let! again = env.Public.Redeem(code, None)
                  Expect.isTrue (expectError again |> isNotFound) "used"
                  let! unknown = env.Public.Redeem("nope", None)
                  Expect.isTrue (expectError unknown |> isNotFound) "unknown"

                  let! running = reload env s.Stage.Id
                  Expect.equal running.Stage.Status Running "the first voter makes the stage running"
                  Expect.equal running.VoterCount 1 "one voter"

                  // Same phone scans a second code of the same stage: keeps its voter, the code stays unused.
                  let! second = issueOne env s.Stage.Id
                  let! same = env.Public.Redeem(second, Some session.VoterId)
                  Expect.equal (expectOk same).VoterId session.VoterId "same voter"
                  let! stillValid = env.Public.Redeem(second, None)
                  Expect.notEqual (expectOk stillValid).VoterId session.VoterId "the code was still unused"

                  let closesAt = env.Clock.GetUtcNow().AddHours 2.0
                  let! timed = createPublic env [ "A" ] { publicStage "Timed" with ClosesAt = Some closesAt }
                  let! code = issueOne env timed.Stage.Id
                  let! t = env.Public.Redeem(code, None)
                  Expect.equal (expectOk t).ExpiresAt (closesAt.AddHours 1.0) "closing time + 1 h"
              })

          testEnv "votes respect the option counts; a team gets one option per voter" (fun env ->
              task {
                  let! s = createPublic env [ "A"; "B"; "C"; "D" ] (publicStage "Audience")
                  let! voter = newVoter env s.Stage.Id
                  let fav, top = optionNamed s "Favorit", optionNamed s "Topfavorit"
                  let a, b, c, d = s.Teams[0].Id, s.Teams[1].Id, s.Teams[2].Id, s.Teams[3].Id

                  for teamId in [ a; b; c ] do
                      let! r = env.Public.Vote(voter, teamId, Some fav)
                      expectOk r

                  let! fourth = env.Public.Vote(voter, d, Some fav)
                  Expect.isTrue (expectError fourth |> isConflict) "only 3 Favorit"
                  let! topD = env.Public.Vote(voter, d, Some top)
                  expectOk topD
                  let! topA = env.Public.Vote(voter, a, Some top)
                  Expect.isTrue (expectError topA |> isConflict) "only 1 Topfavorit"

                  let! switch = env.Public.Vote(voter, d, Some top)
                  expectOk switch
                  let! remove = env.Public.Vote(voter, a, None)
                  expectOk remove
                  let! nowD = env.Public.Vote(voter, d, Some fav)
                  expectOk nowD // D: Topfavorit → Favorit (A's Favorit was removed)

                  let! ballot = env.Public.Ballot voter
                  let votes = (expectOk ballot).Votes |> List.map (fun v -> v.TeamId, v.OptionId) |> List.sort
                  Expect.equal votes (List.sort [ b, fav; c, fav; d, fav ]) "one option per team"

                  let! unknownTeam = env.Public.Vote(voter, 999L, Some fav)
                  Expect.isTrue (expectError unknownTeam |> isInvalid) "unknown team"
                  let! unknownOption = env.Public.Vote(voter, a, Some 999L)
                  Expect.isTrue (expectError unknownOption |> isInvalid) "unknown option"
              })

          testEnv "results: points per team, % of the best; closing applies the rule; voters see the result if public" (fun env ->
              task {
                  let! s = createPublic env [ "A"; "B"; "C" ] { publicStage "Audience" with Advancement = TopN 1 }
                  let fav, top = optionNamed s "Favorit", optionNamed s "Topfavorit"
                  let a, b = s.Teams[0].Id, s.Teams[1].Id
                  let! v1 = newVoter env s.Stage.Id
                  let! v2 = newVoter env s.Stage.Id
                  let! _ = newVoter env s.Stage.Id // didn't vote
                  let! _ = env.Public.Vote(v1, a, Some top)
                  let! _ = env.Public.Vote(v1, b, Some fav)
                  let! _ = env.Public.Vote(v2, a, Some fav)
                  let! _ = env.Public.Vote(v2, b, Some fav)

                  let! r = env.Stages.Results s.Stage.Id
                  let res = expectOk r

                  Expect.equal
                      (res.Scores.Ranking |> List.map (fun t -> t.Team.Title, t.Rank, t.Total, Math.Round(t.Percent, 6)))
                      [ "A", 1, 3.0, 100.0; "B", 2, 2.0, 66.666667; "C", 3, 0.0, 0.0 ]
                      "points and % of the best"

                  Expect.equal (res.Scores.Ranking[0].Options |> List.map (fun o -> o.Count)) [ 1; 1 ] "A: 1 Favorit, 1 Topfavorit"
                  Expect.equal res.VotersVoted 2 "two of three voters voted"
                  Expect.equal res.Advancing (set [ a ]) "preview: top 1"

                  let! stillOpen = env.Public.Result v1
                  Expect.isTrue (expectError stillOpen |> isConflict) "no result while open"
                  let! _ = env.Stages.Close s.Stage.Id
                  let! hidden = env.Public.Result v1

                  match expectOk hidden with
                  | Hidden _ -> ()
                  | other -> failtestf "Expected Hidden, got %A" other

                  let! late = env.Public.Vote(v1, b, Some top)
                  Expect.isTrue (expectError late |> isConflict) "closed"
                  let! contest = getContest env s.Contest.Id
                  let! final = reload env contest.Stages[1].Stage.Id
                  Expect.equal (final.Teams |> List.map _.Title) [ "A" ] "A advanced"

                  // Same again with a public result.
                  let! p = createPublic env [ "A"; "B" ] { publicStage "Audience" with PublicResults = true }
                  let! voter = newVoter env p.Stage.Id
                  let! _ = env.Public.Vote(voter, p.Teams[1].Id, Some(optionNamed p "Topfavorit"))
                  let! _ = env.Stages.Close p.Stage.Id
                  let! shown = env.Public.Result voter

                  match expectOk shown with
                  | Shown(_, ranking) ->
                      Expect.equal (ranking |> List.map (fun t -> t.Team.Title, t.Total)) [ "B", 2.0; "A", 0.0 ] "ranking"
                  | other -> failtestf "Expected Shown, got %A" other
              })

          testEnv "votes stop at the closing time, even before the stage is closed" (fun env ->
              task {
                  let closesAt = env.Clock.GetUtcNow().AddHours 1.0
                  let! s = createPublic env [ "A" ] { publicStage "Audience" with ClosesAt = Some closesAt }
                  let! voter = newVoter env s.Stage.Id
                  env.Clock.Advance(TimeSpan.FromHours 1.0)
                  let! late = env.Public.Vote(voter, s.Teams[0].Id, Some(optionNamed s "Favorit"))
                  Expect.isTrue (expectError late |> isConflict) "closing time reached"
                  let! ballot = env.Public.Ballot voter
                  Expect.isTrue (expectError ballot |> isConflict) "ballot says closed"
                  let! result = env.Public.Result voter
                  expectOk result |> ignore
              })

          testEnv "options: names can change until closing, points, counts and the set only until the first voter" (fun env ->
              task {
                  let! s = createPublic env [ "A" ] (publicStage "Audience")

                  let asInput (o: VoteOption) : VoteOptionInput =
                      { Id = Some o.Id
                        Name = o.Name
                        Points = o.Points
                        Count = o.Count }

                  let extra: VoteOptionInput = { Id = None; Name = "Superfavorit"; Points = 5; Count = 1 }
                  let! added = env.Stages.SaveOptions(s.Stage.Id, (s.Options |> List.map asInput) @ [ extra ])
                  expectOk added
                  let! s = reload env s.Stage.Id
                  Expect.equal s.Options.Length 3 "added before voters"
                  let! empty = env.Stages.SaveOptions(s.Stage.Id, [])
                  Expect.isTrue (expectError empty |> isInvalid) "at least one option"

                  let! _ = newVoter env s.Stage.Id
                  let renamed = s.Options |> List.map (fun o -> { asInput o with Name = o.Name + "!" })
                  let! rename = env.Stages.SaveOptions(s.Stage.Id, renamed)
                  expectOk rename
                  let morePoints = s.Options |> List.map (fun o -> { asInput o with Points = o.Points + 1 })
                  let! points = env.Stages.SaveOptions(s.Stage.Id, morePoints)
                  Expect.isTrue (expectError points |> isConflict) "points fixed once running"
                  let! fewer = env.Stages.SaveOptions(s.Stage.Id, renamed |> List.take 2)
                  Expect.isTrue (expectError fewer |> isConflict) "set fixed once running"
              })

          testEnv "the kind can change until the stage is running; becoming public adds the default options" (fun env ->
              task {
                  let! s = createContest env

                  let settings kind : StageSettings =
                      { Name = s.Stage.Name
                        Kind = kind
                        PublicResults = true
                        ClosesAt = None
                        Advancement = AllTeams
                        Weights = [] }

                  let! toPublic = env.Stages.SaveSettings(s.Stage.Id, settings Public)
                  expectOk toPublic
                  let! p = reload env s.Stage.Id
                  Expect.equal (p.Stage.Kind, p.Stage.PublicResults) (Public, true) "public with public results"
                  Expect.equal p.Options.Length 2 "default options"

                  let! _ = newVoter env s.Stage.Id
                  let! back = env.Stages.SaveSettings(s.Stage.Id, settings Jury)
                  Expect.isTrue (expectError back |> isConflict) "fixed once running"
              })

          testEnv "duplicating copies kind, options and result visibility" (fun env ->
              task {
                  let options: VoteOptionInput list = [ { Id = None; Name = "Like"; Points = 1; Count = 5 } ]
                  let! s = createPublic env [ "A" ] { publicStage "Audience" with Options = options; PublicResults = true }
                  let! copyId = env.Contests.Duplicate s.Contest.Id
                  let! copy = getContest env (expectOk copyId)
                  let! first = reload env copy.Stages[0].Stage.Id
                  Expect.equal (first.Stage.Kind, first.Stage.PublicResults) (Public, true) "kind and visibility"
                  Expect.equal (first.Options |> List.map (fun o -> o.Name, o.Points, o.Count)) [ "Like", 1, 5 ] "options"
              }) ]
