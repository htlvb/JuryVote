/// Wire format of the API (JSON, camelCase).
module JuryVote.Api.Dtos

open System
open JuryVote.Core

type TeamDto =
    { Id: int64
      Title: string
      Subtitle: string }

type CriterionDto =
    { Id: int64
      Name: string
      Description: string
      Weight: float
      MinScore: int
      MaxScore: int }

type JurorDto =
    { Id: int64
      Name: string
      CreatedAt: DateTimeOffset }

type ContestSummaryDto =
    { Id: int64
      Name: string
      CreatedAt: DateTimeOffset
      EndedAt: DateTimeOffset option
      IsOpen: bool
      TeamCount: int
      JurorCount: int }

type ContestDto =
    { Id: int64
      Name: string
      CreatedAt: DateTimeOffset
      EndedAt: DateTimeOffset option
      IsOpen: bool
      CurrentTeamId: int64 option
      /// Teams, the set of criteria and score ranges can't change any more.
      StructureLocked: bool
      Teams: TeamDto array
      Criteria: CriterionDto array
      Jurors: JurorDto array }

type VoteDto =
    { JurorId: int64
      TeamId: int64
      CriterionId: int64
      Score: int }

type CriterionAverageDto =
    { CriterionId: int64
      Average: float option
      VoteCount: int }

type TeamScoreDto =
    { TeamId: int64
      Title: string
      Subtitle: string
      Rank: int
      Total: float
      Percent: float
      JurorsVoted: int
      JurorsComplete: int
      Criteria: CriterionAverageDto array }

type CellDto =
    { JurorId: int64
      TeamId: int64
      WeightedSum: float
      Scored: int
      Missing: int }

type ResultsDto =
    { Contest: ContestDto
      MaxTotal: float
      MissingVotes: int
      Ranking: TeamScoreDto array
      Cells: CellDto array
      Votes: VoteDto array }

type BallotVoteDto =
    { TeamId: int64
      CriterionId: int64
      Score: int }

type BallotDto =
    { ContestName: string
      JurorName: string
      CurrentTeamId: int64 option
      Teams: TeamDto array
      Criteria: CriterionDto array
      Votes: BallotVoteDto array }

type SlideDto =
    { Rank: int
      Title: string
      Subtitle: string
      Total: float
      Percent: float }

type PresentationDto =
    { ContestName: string
      MaxTotal: float
      /// From last rank to first.
      Slides: SlideDto array }

// ---- Requests --------------------------------------------------------------------------------

[<CLIMutable>]
type TeamInputDto =
    { Id: int64 option
      Title: string
      Subtitle: string }

[<CLIMutable>]
type CriterionInputDto =
    { Id: int64 option
      Name: string
      Description: string
      Weight: float
      MinScore: int
      MaxScore: int }

[<CLIMutable>]
type CreateContestRequest =
    { Name: string
      Criteria: CriterionInputDto array
      Teams: TeamInputDto array }

[<CLIMutable>]
type NameRequest = { Name: string }

[<CLIMutable>]
type TeamsRequest = { Teams: TeamInputDto array }

[<CLIMutable>]
type CriteriaRequest = { Criteria: CriterionInputDto array }

[<CLIMutable>]
type CurrentTeamRequest = { TeamId: int64 option }

[<CLIMutable>]
type VoteRequest =
    { TeamId: int64
      CriterionId: int64
      Score: int }

[<CLIMutable>]
type RedeemPairingRequest = { ContestId: int64; Name: string }

// ---- Mapping ---------------------------------------------------------------------------------

let private arrayOrEmpty (xs: 'T array) = if isNull xs then [] else List.ofArray xs

let teamInputs (xs: TeamInputDto array) : TeamInput list =
    xs
    |> arrayOrEmpty
    |> List.map (fun t ->
        { Id = t.Id
          Title = t.Title
          Subtitle = t.Subtitle })

let criterionInputs (xs: CriterionInputDto array) : CriterionInput list =
    xs
    |> arrayOrEmpty
    |> List.map (fun c ->
        { Id = c.Id
          Name = c.Name
          Description = c.Description
          Weight = c.Weight
          MinScore = c.MinScore
          MaxScore = c.MaxScore })

let team (t: Team) : TeamDto =
    { Id = t.Id
      Title = t.Title
      Subtitle = t.Subtitle }

let criterion (c: Criterion) : CriterionDto =
    { Id = c.Id
      Name = c.Name
      Description = c.Description
      Weight = c.Weight
      MinScore = c.MinScore
      MaxScore = c.MaxScore }

let summary (s: ContestSummary) : ContestSummaryDto =
    { Id = s.Id
      Name = s.Name
      CreatedAt = s.CreatedAt
      EndedAt = s.EndedAt
      IsOpen = s.EndedAt.IsNone
      TeamCount = s.TeamCount
      JurorCount = s.JurorCount }

let contest (d: ContestDetails) : ContestDto =
    { Id = d.Contest.Id
      Name = d.Contest.Name
      CreatedAt = d.Contest.CreatedAt
      EndedAt = d.Contest.EndedAt
      IsOpen = d.Contest.IsOpen
      CurrentTeamId = d.Contest.CurrentTeamId
      StructureLocked = d.IsStructureLocked
      Teams = d.Teams |> List.map team |> Array.ofList
      Criteria = d.Criteria |> List.map criterion |> Array.ofList
      Jurors =
        d.Jurors
        |> List.map (fun j ->
            { Id = j.Id
              Name = j.Name
              CreatedAt = j.CreatedAt })
        |> Array.ofList }

let results (d: ContestDetails, votes: Vote list, r: Scoring.Results) : ResultsDto =
    { Contest = contest d
      MaxTotal = r.MaxTotal
      MissingVotes = r.MissingVotes
      Ranking =
        r.Ranking
        |> List.map (fun t ->
            { TeamId = t.Team.Id
              Title = t.Team.Title
              Subtitle = t.Team.Subtitle
              Rank = t.Rank
              Total = t.Total
              Percent = t.Percent
              JurorsVoted = t.JurorsVoted
              JurorsComplete = t.JurorsComplete
              Criteria =
                t.Criteria
                |> List.map (fun a ->
                    { CriterionId = a.CriterionId
                      Average = a.Average
                      VoteCount = a.VoteCount })
                |> Array.ofList })
        |> Array.ofList
      Cells =
        r.Cells
        |> List.map (fun c ->
            { JurorId = c.JurorId
              TeamId = c.TeamId
              WeightedSum = c.WeightedSum
              Scored = c.Scored
              Missing = c.Missing })
        |> Array.ofList
      Votes =
        votes
        |> List.map (fun v ->
            { JurorId = v.JurorId
              TeamId = v.TeamId
              CriterionId = v.CriterionId
              Score = v.Score })
        |> Array.ofList }

let ballot (b: Ballot) : BallotDto =
    { ContestName = b.Contest.Name
      JurorName = b.Juror.Name
      CurrentTeamId = b.Contest.CurrentTeamId
      Teams = b.Teams |> List.map team |> Array.ofList
      Criteria = b.Criteria |> List.map criterion |> Array.ofList
      Votes =
        b.Votes
        |> List.map (fun v ->
            let dto: BallotVoteDto =
                { TeamId = v.TeamId
                  CriterionId = v.CriterionId
                  Score = v.Score }

            dto)
        |> Array.ofList }

let presentation (c: Contest, maxTotal: float, slides: PresentationSlide list) : PresentationDto =
    { ContestName = c.Name
      MaxTotal = maxTotal
      Slides =
        slides
        |> List.map (fun s ->
            { Rank = s.Rank
              Title = s.Team.Title
              Subtitle = s.Team.Subtitle
              Total = s.Total
              Percent = s.Percent })
        |> Array.ofList }
