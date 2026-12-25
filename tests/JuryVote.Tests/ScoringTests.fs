module JuryVote.Tests.ScoringTests

open System
open Expecto
open JuryVote.Core
open JuryVote.Core.Scoring

let private teamA: Team = { Id = 1L; Title = "A"; Subtitle = "" }
let private teamB: Team = { Id = 2L; Title = "B"; Subtitle = "" }
let private teamC: Team = { Id = 3L; Title = "C"; Subtitle = "" }

let private innovation: Criterion =
    { Id = 10L
      Name = "Innovation"
      Description = ""
      Weight = 2.0
      MinScore = 0
      MaxScore = 4 }

let private fit: Criterion =
    { Id = 11L
      Name = "Fit"
      Description = ""
      Weight = 1.0
      MinScore = 0
      MaxScore = 10 }

let private juror id : Juror =
    { Id = id
      StageId = 1L
      Name = $"J{id}"
      CreatedAt = DateTimeOffset.UnixEpoch }

let private vote jurorId teamId criterionId score : Vote =
    { JurorId = jurorId
      TeamId = teamId
      CriterionId = criterionId
      Score = score }

let private scoreOf (results: Scoring.Results) (team: Team) =
    results.Ranking |> List.find (fun t -> t.Team.Id = team.Id)

[<Tests>]
let tests =
    testList
        "Scoring"
        [ test "max total is the weighted sum of max scores" {
              Expect.floatClose Accuracy.high (Scoring.maxTotal [ innovation; fit ]) 18.0 "2×4 + 1×10"
          }

          test "total averages each criterion over the jurors who scored it" {
              let votes =
                  [ vote 1L 1L 10L 4
                    vote 1L 1L 11L 10
                    vote 2L 1L 10L 2 ] // juror 2 hasn't scored Fit yet

              let results = Scoring.calculate [ teamA ] [ innovation; fit ] [ juror 1L; juror 2L ] votes
              let a = scoreOf results teamA
              Expect.floatClose Accuracy.high a.Total 16.0 "2 × avg(4,2) + 1 × avg(10)"
              Expect.floatClose Accuracy.high a.Percent (16.0 / 18.0 * 100.0) "percent of max"
              Expect.equal a.JurorsVoted 2 "both jurors voted"
              Expect.equal a.JurorsComplete 1 "only juror 1 is complete"

              Expect.equal
                  (a.Criteria |> List.map (fun c -> c.Average, c.VoteCount))
                  [ Some 3.0, 2; Some 10.0, 1 ]
                  "criterion averages"
          }

          test "a team without votes has total 0 and no averages" {
              let results = Scoring.calculate [ teamA ] [ innovation; fit ] [ juror 1L ] []
              let a = scoreOf results teamA
              Expect.equal a.Total 0.0 "total"
              Expect.isTrue (a.Criteria |> List.forall (fun c -> c.Average.IsNone)) "no averages"
              Expect.equal results.MissingVotes 2 "two criteria missing"
          }

          test "equal totals share a rank and the next rank is skipped" {
              let votes =
                  [ vote 1L 1L 10L 2 // A = 4
                    vote 1L 2L 10L 2 // B = 4
                    vote 1L 3L 10L 4 ] // C = 8

              let results = Scoring.calculate [ teamA; teamB; teamC ] [ innovation ] [ juror 1L ] votes

              Expect.equal
                  (results.Ranking |> List.map (fun t -> t.Team.Title, t.Rank))
                  [ "C", 1; "A", 2; "B", 2 ]
                  "competition ranking, pitch order among equals"
          }

          test "rank handles floating point noise" {
              let ranked = Scoring.rank id [ 0.1 + 0.2; 0.3; 0.1 ]
              Expect.equal (ranked |> List.map snd) [ 1; 1; 3 ] "0.1+0.2 equals 0.3"
          }

          test "votes of unknown jurors, teams or criteria are ignored" {
              let votes =
                  [ vote 1L 1L 10L 4
                    vote 99L 1L 10L 0 // removed juror
                    vote 1L 99L 10L 1 // unknown team
                    vote 1L 1L 99L 1 ] // removed criterion

              let results = Scoring.calculate [ teamA ] [ innovation ] [ juror 1L ] votes
              Expect.floatClose Accuracy.high (scoreOf results teamA).Total 8.0 "only the valid vote counts"
          }

          test "cells hold the weighted sum and missing count per juror and team" {
              let votes = [ vote 1L 1L 10L 3; vote 1L 1L 11L 5; vote 2L 1L 11L 7 ]
              let results = Scoring.calculate [ teamA; teamB ] [ innovation; fit ] [ juror 1L; juror 2L ] votes
              let cell j t = results.Cells |> List.find (fun c -> c.JurorId = j && c.TeamId = t)
              Expect.equal (cell 1L 1L).WeightedSum 11.0 "2×3 + 1×5"
              Expect.equal (cell 1L 1L).Missing 0 "complete"
              Expect.equal (cell 2L 1L).WeightedSum 7.0 "1×7"
              Expect.equal (cell 2L 1L).Missing 1 "innovation missing"
              Expect.equal (cell 1L 2L).Missing 2 "nothing scored"
              Expect.equal results.MissingVotes 5 "0 + 2 + 1 + 2"
          }
          test "advancing teams follow the rule; ties at the cut-off all advance" {
              let score title points percent rank : Standing =
                  { Team = { Id = int64 (int (char title) - 64); Title = title; Subtitle = "" }
                    Rank = rank
                    Points = points
                    Percent = percent
                    Parts = [] }

              let ranking = [ score "A" 10.0 100.0 1; score "B" 6.0 60.0 2; score "C" 6.0 60.0 2; score "D" 2.0 20.0 4 ]
              let titles rule = Scoring.advancing rule ranking |> List.map _.Title
              Expect.equal (titles AllTeams) [ "A"; "B"; "C"; "D" ] "all"
              Expect.equal (titles (TopN 1)) [ "A" ] "top 1"
              Expect.equal (titles (TopN 2)) [ "A"; "B"; "C" ] "top 2 with tie"
              Expect.equal (titles (TopN 10)) [ "A"; "B"; "C"; "D" ] "more than there are"
              Expect.equal (titles (MinPoints 6.0)) [ "A"; "B"; "C" ] "at least 6 points"
              Expect.equal (titles (MinPercent 61.0)) [ "A" ] "at least 61 %"
              Expect.equal (Scoring.tiedAtCutoff (TopN 2) ranking) (set [ 2L; 3L ]) "B and C share the cut-off"
              Expect.isEmpty (Scoring.tiedAtCutoff (TopN 1) ranking) "no tie at the top"
          }

          test "standings combine weighted stage results; without weights they follow this stage's percent" {
              let team id : Team = { Id = id; Title = $"T{id}"; Subtitle = "" }

              let score id total percent : TeamScore =
                  { Team = team id
                    Rank = 0
                    Total = total
                    Percent = percent
                    Criteria = []
                    Options = []
                    JurorsVoted = 0
                    JurorsComplete = 0 }

              let own = [ score 1L 8.0 80.0; score 2L 6.0 60.0 ]
              let alone = Scoring.standings own [ 20L, 100.0, Map [ 1L, 80.0; 2L, 60.0 ] ]
              Expect.equal (alone |> List.map (fun s -> s.Team.Id, s.Rank, s.Percent)) [ 1L, 1, 80.0; 2L, 2, 60.0 ] "own %"

              // Earlier stage: team 2 was far better. 50/50 turns the ranking around.
              let combined = Scoring.standings own [ 10L, 50.0, Map [ 1L, 20.0; 2L, 100.0 ]; 20L, 50.0, Map [ 1L, 80.0; 2L, 60.0 ] ]
              Expect.equal (combined |> List.map (fun s -> s.Team.Id, s.Rank, s.Percent)) [ 2L, 1, 80.0; 1L, 2, 50.0 ] "combined"
              Expect.equal combined[0].Points 6.0 "points stay this stage's"
              Expect.equal combined[0].Parts [ 10L, 100.0; 20L, 60.0 ] "parts"
          } ]
