/// Wire format of the API (JSON, camelCase).
module JuryVote.Api.Dtos

open System
open FsToolkit.ErrorHandling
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
      StageCount: int
      /// The open stage, or the last one once the contest has ended.
      CurrentStageId: int64 option
      CurrentStageName: string option
      /// Jurors of the current stage.
      JurorCount: int }

/// rule: "all" | "top" | "minPoints" | "minPercent"; value: N, points or percent.
type AdvancementDto = { Rule: string; Value: float option }

type StageOverviewDto =
    { Id: int64
      Position: int
      Name: string
      /// "jury" | "public"
      Kind: string
      /// "planned" | "open" | "closed"
      Status: string
      OpenedAt: DateTimeOffset option
      ClosedAt: DateTimeOffset option
      ClosesAt: DateTimeOffset option
      Advancement: AdvancementDto
      TeamCount: int
      JurorCount: int }

type ContestDto =
    { Id: int64
      Name: string
      CreatedAt: DateTimeOffset
      EndedAt: DateTimeOffset option
      IsOpen: bool
      /// The contest's teams can't change any more.
      TeamsLocked: bool
      Teams: TeamDto array
      Stages: StageOverviewDto array }

type WeightDto = { StageId: int64; Weight: float }

type StageRefDto =
    { Id: int64
      Position: int
      Name: string }

type StageDto =
    { Id: int64
      ContestId: int64
      ContestName: string
      ContestIsOpen: bool
      Position: int
      StageCount: int
      IsLast: bool
      Name: string
      Kind: string
      Status: string
      OpenedAt: DateTimeOffset option
      ClosedAt: DateTimeOffset option
      ClosesAt: DateTimeOffset option
      Advancement: AdvancementDto
      CurrentTeamId: int64 option
      /// Teams, the set of criteria and score ranges can't change any more.
      StructureLocked: bool
      Teams: TeamDto array
      Criteria: CriterionDto array
      Jurors: JurorDto array
      /// Effective weights (at least the stage itself), in stage order.
      Weights: WeightDto array
      EarlierStages: StageRefDto array
      PreviousStage: StageRefDto option
      NextStage: StageRefDto option
      /// Teams of the previous stage: the ones an opened later stage can be given.
      PreviousTeams: TeamDto array }

/// An open jury stage that devices can be paired with.
type PairingTargetDto =
    { StageId: int64
      StageName: string
      ContestId: int64
      ContestName: string }

type VoteDto =
    { JurorId: int64
      TeamId: int64
      CriterionId: int64
      Score: int }

type CriterionAverageDto =
    { CriterionId: int64
      Average: float option
      VoteCount: int }

type StagePartDto = { StageId: int64; Percent: float }

type TeamScoreDto =
    { TeamId: int64
      Title: string
      Subtitle: string
      /// Rank in the stage's ranking (combined with earlier stages if weights are set).
      Rank: int
      /// This stage's points and % of the maximum.
      Total: float
      Percent: float
      /// Ranking value in %: only differs from Percent if earlier stages count.
      RankingPercent: float
      /// Result in % of each counted stage.
      Parts: StagePartDto array
      /// None for the last stage. Open stage: would advance if the stage closed now. Closed: advanced.
      Advances: bool option
      /// Only advances because of a tie at the cut-off.
      Tied: bool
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
    { Stage: StageDto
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
      StageName: string
      StageCount: int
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
      Percent: float
      Advances: bool }

type PresentationDto =
    { ContestId: int64
      ContestName: string
      StageId: int64
      StageName: string
      StageCount: int
      IsLast: bool
      /// Earlier stages count towards the ranking: Percent is the combined value.
      IsCombined: bool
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
type AdvancementInputDto = { Rule: string; Value: float option }

[<CLIMutable>]
type StageInputDto =
    { Name: string
      Kind: string
      ClosesAt: DateTimeOffset option
      Advancement: AdvancementInputDto
      Criteria: CriterionInputDto array }

/// Without stages, the contest gets a single jury stage.
[<CLIMutable>]
type CreateContestRequest =
    { Name: string
      Teams: TeamInputDto array
      Stages: StageInputDto array }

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
type WeightInputDto = { StageId: int64; Weight: float }

[<CLIMutable>]
type StageSettingsRequest =
    { Name: string
      ClosesAt: DateTimeOffset option
      Advancement: AdvancementInputDto
      Weights: WeightInputDto array }

[<CLIMutable>]
type StageTeamsRequest = { TeamIds: int64 array }

[<CLIMutable>]
type MoveRequest = { Offset: int }

[<CLIMutable>]
type RedeemPairingRequest = { StageId: int64; Name: string }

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

let kind =
    function
    | Jury -> "jury"
    | Public -> "public"

let advancement (a: Advancement) : AdvancementDto =
    match a with
    | AllTeams -> { Rule = "all"; Value = None }
    | TopN n -> { Rule = "top"; Value = Some(float n) }
    | MinPoints p -> { Rule = "minPoints"; Value = Some p }
    | MinPercent p -> { Rule = "minPercent"; Value = Some p }

/// Unknown rules or a missing value are passed on as invalid values, so validation reports them.
let advancementInput (a: AdvancementInputDto) : Advancement =
    if isNull (box a) then
        AllTeams
    else
        let value = a.Value |> Option.defaultValue nan

        match a.Rule with
        | "top" -> TopN(if Double.IsNaN value then 0 else int value)
        | "minPoints" -> MinPoints value
        | "minPercent" -> MinPercent value
        | _ -> AllTeams

let stageInputs (xs: StageInputDto array) : Result<StageInput list, AppError> =
    xs
    |> arrayOrEmpty
    |> List.traverseResultM (fun s ->
        match s.Kind with
        | "jury"
        | null ->
            Ok
                { Name = s.Name
                  Kind = Jury
                  ClosesAt = s.ClosesAt
                  Advancement = advancementInput s.Advancement
                  Criteria = criterionInputs s.Criteria
                  Weights = [] }
        | "public" ->
            Ok
                { Name = s.Name
                  Kind = Public
                  ClosesAt = s.ClosesAt
                  Advancement = advancementInput s.Advancement
                  Criteria = []
                  Weights = [] }
        | other -> Error(Invalid $"Unknown stage kind '{other}'."))

let status (s: Stage) =
    match s.Status with
    | Planned -> "planned"
    | Open -> "open"
    | Running -> "running"
    | Closed -> "closed"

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
      StageCount = s.StageCount
      CurrentStageId = s.CurrentStageId
      CurrentStageName = s.CurrentStageName
      JurorCount = s.JurorCount }

let contest (d: ContestDetails) : ContestDto =
    { Id = d.Contest.Id
      Name = d.Contest.Name
      CreatedAt = d.Contest.CreatedAt
      EndedAt = d.Contest.EndedAt
      IsOpen = d.Contest.IsOpen
      TeamsLocked = d.AreTeamsLocked
      Teams = d.Teams |> List.map team |> Array.ofList
      Stages =
        d.Stages
        |> List.map (fun o ->
            { Id = o.Stage.Id
              Position = o.Stage.Position
              Name = o.Stage.Name
              Kind = kind o.Stage.Kind
              Status = status o.Stage
              OpenedAt = o.Stage.OpenedAt
              ClosedAt = o.Stage.ClosedAt
              ClosesAt = o.Stage.ClosesAt
              Advancement = advancement o.Stage.Advancement
              TeamCount = o.TeamCount
              JurorCount = o.JurorCount })
        |> Array.ofList }

let stageRef (s: Stage) : StageRefDto =
    { Id = s.Id
      Position = s.Position
      Name = s.Name }

let stage (d: StageDetails) : StageDto =
    { Id = d.Stage.Id
      ContestId = d.Contest.Id
      ContestName = d.Contest.Name
      ContestIsOpen = d.Contest.IsOpen
      Position = d.Stage.Position
      StageCount = d.StageCount
      IsLast = d.IsLast
      Name = d.Stage.Name
      Kind = kind d.Stage.Kind
      Status = status d.Stage
      OpenedAt = d.Stage.OpenedAt
      ClosedAt = d.Stage.ClosedAt
      ClosesAt = d.Stage.ClosesAt
      Advancement = advancement d.Stage.Advancement
      CurrentTeamId = d.Stage.CurrentTeamId
      StructureLocked = d.IsStructureLocked
      Teams = d.Teams |> List.map team |> Array.ofList
      Criteria = d.Criteria |> List.map criterion |> Array.ofList
      Jurors =
        d.Jurors
        |> List.map (fun j ->
            { Id = j.Id
              Name = j.Name
              CreatedAt = j.CreatedAt })
        |> Array.ofList
      Weights =
        d.EffectiveWeights
        |> List.map (fun w ->
            let dto: WeightDto = { StageId = w.SourceStageId; Weight = w.Weight }
            dto)
        |> Array.ofList
      EarlierStages = d.EarlierStages |> List.map stageRef |> Array.ofList
      PreviousStage = d.EarlierStages |> List.tryLast |> Option.map stageRef
      NextStage = d.NextStage |> Option.map stageRef
      PreviousTeams = d.PreviousTeams |> List.map team |> Array.ofList }

let stageSettings (r: StageSettingsRequest) : StageSettings =
    { Name = r.Name
      ClosesAt = r.ClosesAt
      Advancement = advancementInput r.Advancement
      Weights =
        r.Weights
        |> arrayOrEmpty
        |> List.map (fun w -> { SourceStageId = w.StageId; Weight = w.Weight }) }

let pairingTarget (c: Contest, s: Stage) : PairingTargetDto =
    { StageId = s.Id
      StageName = s.Name
      ContestId = c.Id
      ContestName = c.Name }

let results (res: StageResults) : ResultsDto =
    let d, votes, r = res.Details, res.Votes, res.Scores
    let scores = r.Ranking |> List.map (fun t -> t.Team.Id, t) |> Map.ofList

    { Stage = stage d
      MaxTotal = r.MaxTotal
      MissingVotes = r.MissingVotes
      Ranking =
        res.Standings
        |> List.map (fun s ->
            let t = scores[s.Team.Id]

            { TeamId = t.Team.Id
              Title = t.Team.Title
              Subtitle = t.Team.Subtitle
              Rank = s.Rank
              Total = t.Total
              Percent = t.Percent
              RankingPercent = s.Percent
              Parts = s.Parts |> List.map (fun (stageId, percent) -> { StageId = stageId; Percent = percent }) |> Array.ofList
              Advances = if d.IsLast then None else Some(res.Advancing.Contains t.Team.Id)
              Tied = res.Tied.Contains t.Team.Id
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
      StageName = b.Stage.Name
      StageCount = b.StageCount
      JurorName = b.Juror.Name
      CurrentTeamId = b.Stage.CurrentTeamId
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

let presentation (d: StageDetails, maxTotal: float, slides: PresentationSlide list) : PresentationDto =
    { ContestId = d.Contest.Id
      ContestName = d.Contest.Name
      StageId = d.Stage.Id
      StageName = d.Stage.Name
      StageCount = d.StageCount
      IsLast = d.IsLast
      IsCombined = d.IsCombined
      MaxTotal = maxTotal
      Slides =
        slides
        |> List.map (fun s ->
            { Rank = s.Rank
              Title = s.Team.Title
              Subtitle = s.Team.Subtitle
              Total = s.Points
              Percent = s.Percent
              Advances = s.Advances })
        |> Array.ofList }
