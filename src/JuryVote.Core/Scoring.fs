/// Pure scoring logic: no I/O, no dependencies.
module JuryVote.Core.Scoring

open System

type CriterionAverage =
    { CriterionId: int64
      /// Average over the jurors who scored this criterion; None if nobody did.
      Average: float option
      VoteCount: int }

type OptionCount = { OptionId: int64; Count: int }

type TeamScore =
    { Team: Team
      Rank: int
      /// Jury: Σ weight × criterion average (unscored criteria count as 0). Public: Σ points of the options given.
      Total: float
      /// Jury: % of the maximum possible points. Public: % of the best team.
      Percent: float
      /// Jury only.
      Criteria: CriterionAverage list
      /// Public only: how often each option was given to the team.
      Options: OptionCount list
      /// Jurors (public: voters) with at least one vote for this team.
      JurorsVoted: int
      /// Jurors who scored every criterion for this team (public: 0).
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
          Options = []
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

/// Public stage: points per team = Σ points of the options voters gave it; percent = % of the best team.
/// MaxTotal is the best team's points (0 without votes).
let calculatePublic (teams: Team list) (options: VoteOption list) (votes: PublicVote list) : Results =
    let teamIds = teams |> List.map _.Id |> set
    let optionsById = options |> List.map (fun o -> o.Id, o) |> Map.ofList

    let votes =
        votes |> List.filter (fun v -> teamIds.Contains v.TeamId && optionsById.ContainsKey v.OptionId)

    let votesOf teamId = votes |> List.filter (fun v -> v.TeamId = teamId)

    let pointsOf teamId =
        votesOf teamId |> List.sumBy (fun v -> float optionsById[v.OptionId].Points)

    let best =
        match teams with
        | [] -> 0.0
        | _ -> teams |> List.map (fun t -> pointsOf t.Id) |> List.max

    let ranking =
        teams
        |> List.map (fun team ->
            let teamVotes = votesOf team.Id
            let total = pointsOf team.Id

            { Team = team
              Rank = 0
              Total = total
              Percent = if best > 0.0 then total / best * 100.0 else 0.0
              Criteria = []
              Options =
                options
                |> List.map (fun o ->
                    { OptionId = o.Id
                      Count = teamVotes |> List.filter (fun v -> v.OptionId = o.Id) |> List.length })
              JurorsVoted = teamVotes |> List.map _.VoterId |> List.distinct |> List.length
              JurorsComplete = 0 })
        |> rank (fun t -> t.Total)
        |> List.map (fun (t, r) -> { t with Rank = r })

    { MaxTotal = best
      Ranking = ranking
      Cells = []
      MissingVotes = 0 }

/// A team's place in a stage's ranking, which may combine the results of earlier stages.
type Standing =
    { Team: Team
      Rank: int
      /// Points in this stage.
      Points: float
      /// Ranking value: Σ weight × result in % of each counted stage; without earlier stages, this stage's %.
      Percent: float
      /// (stage id, result in %) of each counted stage.
      Parts: (int64 * float) list }

/// Ranks the teams of a stage. `parts`: (stage id, weight in %, result in % per team id) of each counted stage.
let standings (ranking: TeamScore list) (parts: (int64 * float * Map<int64, float>) list) : Standing list =
    ranking
    |> List.map (fun t ->
        let results =
            parts |> List.map (fun (stageId, weight, percents) -> stageId, weight, percents |> Map.tryFind t.Team.Id |> Option.defaultValue 0.0)

        { Team = t.Team
          Rank = 0
          Points = t.Total
          Percent = results |> List.sumBy (fun (_, weight, percent) -> weight * percent / 100.0)
          Parts = results |> List.map (fun (stageId, _, percent) -> stageId, percent) })
    |> rank (fun s -> s.Percent)
    |> List.map (fun (s, r) -> { s with Rank = r })

/// The teams that go on to the next stage. Teams tied at the cut-off all advance.
/// Top N uses the rank, minimum points this stage's points, minimum % the ranking value.
let advancing (rule: Advancement) (standings: Standing list) : Team list =
    let eps = 1e-9

    standings
    |> List.filter (fun s ->
        match rule with
        | AllTeams -> true
        | TopN n -> s.Rank <= n
        | MinPoints p -> s.Points >= p - eps
        | MinPercent p -> s.Percent >= p - eps)
    |> List.map _.Team

/// Teams that only advance because they are tied at the cut-off of a top-N rule.
let tiedAtCutoff (rule: Advancement) (standings: Standing list) : Set<int64> =
    match rule with
    | TopN n ->
        let advancing = standings |> List.filter (fun s -> s.Rank <= n)

        if advancing.Length > n then
            let lastRank = advancing |> List.map _.Rank |> List.max
            advancing |> List.filter (fun s -> s.Rank = lastRank) |> List.map _.Team.Id |> set
        else
            Set.empty
    | _ -> Set.empty
