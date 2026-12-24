/// Pure scoring logic: no I/O, no dependencies.
module JuryVote.Core.Scoring

open System

type CriterionAverage =
    { CriterionId: int64
      /// Average over the jurors who scored this criterion; None if nobody did.
      Average: float option
      VoteCount: int }

type TeamScore =
    { Team: Team
      Rank: int
      /// Σ weight × criterion average (unscored criteria count as 0).
      Total: float
      Percent: float
      Criteria: CriterionAverage list
      /// Jurors with at least one score for this team.
      JurorsVoted: int
      /// Jurors who scored every criterion for this team.
      JurorsComplete: int }

type JurorTeamCell =
    { JurorId: int64
      TeamId: int64
      /// Σ weight × score over the criteria this juror scored.
      WeightedSum: float
      Scored: int
      Missing: int }

type Results =
    { MaxTotal: float
      /// Best team first.
      Ranking: TeamScore list
      Cells: JurorTeamCell list
      MissingVotes: int }

let maxTotal (criteria: Criterion list) =
    criteria |> List.sumBy (fun c -> c.Weight * float c.MaxScore)

/// Standard competition ranking ("1, 1, 3"). Keeps the input order among equal totals.
let rank (total: 'T -> float) (items: 'T list) : ('T * int) list =
    let key x = Math.Round(total x, 9)
    let sorted = items |> List.sortByDescending key
    sorted
    |> List.map (fun x -> x, 1 + (sorted |> List.filter (fun o -> key o > key x) |> List.length))

let calculate (teams: Team list) (criteria: Criterion list) (jurors: Juror list) (votes: Vote list) : Results =
    let teamIds = teams |> List.map (fun t -> t.Id) |> set
    let jurorIds = jurors |> List.map (fun j -> j.Id) |> set
    let criteriaById = criteria |> List.map (fun c -> c.Id, c) |> Map.ofList

    let votes =
        votes
        |> List.filter (fun v ->
            teamIds.Contains v.TeamId
            && jurorIds.Contains v.JurorId
            && criteriaById.ContainsKey v.CriterionId)

    let votesByTeam = votes |> List.groupBy (fun v -> v.TeamId) |> Map.ofList
    let votesOf teamId = votesByTeam |> Map.tryFind teamId |> Option.defaultValue []
    let max = maxTotal criteria

    let teamScore (team: Team) =
        let teamVotes = votesOf team.Id

        let averages =
            criteria
            |> List.map (fun c ->
                let scores =
                    teamVotes |> List.filter (fun v -> v.CriterionId = c.Id) |> List.map (fun v -> float v.Score)

                { CriterionId = c.Id
                  Average = if scores.IsEmpty then None else Some(List.average scores)
                  VoteCount = scores.Length })

        let total =
            List.zip criteria averages
            |> List.sumBy (fun (c, a) -> c.Weight * defaultArg a.Average 0.0)

        let perJuror = teamVotes |> List.countBy (fun v -> v.JurorId)

        { Team = team
          Rank = 0
          Total = total
          Percent = if max > 0.0 then total / max * 100.0 else 0.0
          Criteria = averages
          JurorsVoted = perJuror.Length
          JurorsComplete = perJuror |> List.filter (fun (_, n) -> n = criteria.Length) |> List.length }

    let ranking =
        teams
        |> List.map teamScore
        |> rank (fun t -> t.Total)
        |> List.map (fun (t, r) -> { t with Rank = r })

    let cells =
        [ for juror in jurors do
              for team in teams do
                  let own = votes |> List.filter (fun v -> v.JurorId = juror.Id && v.TeamId = team.Id)

                  { JurorId = juror.Id
                    TeamId = team.Id
                    WeightedSum = own |> List.sumBy (fun v -> criteriaById[v.CriterionId].Weight * float v.Score)
                    Scored = own.Length
                    Missing = criteria.Length - own.Length } ]

    { MaxTotal = max
      Ranking = ranking
      Cells = cells
      MissingVotes = cells |> List.sumBy (fun c -> c.Missing) }

/// The teams that go on to the next stage. Teams tied at the cut-off all advance.
let advancing (rule: Advancement) (ranking: TeamScore list) : Team list =
    let eps = 1e-9

    ranking
    |> List.filter (fun t ->
        match rule with
        | AllTeams -> true
        | TopN n -> t.Rank <= n
        | MinPoints p -> t.Total >= p - eps
        | MinPercent p -> t.Percent >= p - eps)
    |> List.map _.Team
