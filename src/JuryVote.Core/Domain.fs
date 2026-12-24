namespace JuryVote.Core

open System

type Team =
    { Id: int64
      Title: string
      Subtitle: string }

type Criterion =
    { Id: int64
      Name: string
      Description: string
      Weight: float
      MinScore: int
      MaxScore: int }

type Contest =
    { Id: int64
      Name: string
      CreatedAt: DateTimeOffset
      EndedAt: DateTimeOffset option }

    member c.IsOpen = c.EndedAt.IsNone

type StageKind =
    | Jury
    | Public

/// Which teams go on to the next stage when a stage closes.
type Advancement =
    | AllTeams
    | TopN of int
    | MinPoints of float
    | MinPercent of float

type StageStatus =
    | Planned
    | Open
    | Closed

type Stage =
    { Id: int64
      ContestId: int64
      /// 1-based order within the contest.
      Position: int
      Name: string
      Kind: StageKind
      /// None: closed manually.
      ClosesAt: DateTimeOffset option
      Advancement: Advancement
      OpenedAt: DateTimeOffset option
      ClosedAt: DateTimeOffset option
      CurrentTeamId: int64 option }

    member s.Status =
        match s.OpenedAt, s.ClosedAt with
        | None, _ -> Planned
        | Some _, None -> Open
        | Some _, Some _ -> Closed

    member s.IsOpen = s.Status = Open

type Juror =
    { Id: int64
      StageId: int64
      Name: string
      CreatedAt: DateTimeOffset }

type Vote =
    { JurorId: int64
      TeamId: int64
      CriterionId: int64
      Score: int }

/// A stage as listed on its contest's page.
type StageOverview =
    { Stage: Stage
      TeamCount: int
      JurorCount: int }

/// A contest with all its teams (pitch order) and its stages (in order).
type ContestDetails =
    { Contest: Contest
      Teams: Team list
      Stages: StageOverview list }

    /// The contest's teams are fixed once the first stage has participants or is closed.
    member d.AreTeamsLocked =
        match d.Stages with
        | first :: _ -> first.JurorCount > 0 || first.Stage.Status = Closed
        | [] -> false

/// A stage with its teams (pitch order), criteria (display order) and jurors.
type StageDetails =
    { Contest: Contest
      Stage: Stage
      /// Number of stages in the contest.
      StageCount: int
      Teams: Team list
      Criteria: Criterion list
      Jurors: Juror list }

    /// Teams, criteria ranges and the set of criteria are fixed once the stage has participants.
    member d.IsStructureLocked = not d.Jurors.IsEmpty

    member d.IsLast = d.Stage.Position = d.StageCount

type ContestSummary =
    { Id: int64
      Name: string
      CreatedAt: DateTimeOffset
      EndedAt: DateTimeOffset option
      TeamCount: int
      StageCount: int
      /// The open stage, or the last one once the contest has ended.
      CurrentStageId: int64 option
      CurrentStageName: string option
      /// Jurors of the current stage.
      JurorCount: int }

/// Input for creating or updating a team. Id = None means a new team.
type TeamInput =
    { Id: int64 option
      Title: string
      Subtitle: string }

/// Input for creating or updating a criterion. Id = None means a new criterion.
type CriterionInput =
    { Id: int64 option
      Name: string
      Description: string
      Weight: float
      MinScore: int
      MaxScore: int }

/// Input for creating a stage.
type StageInput =
    { Name: string
      Kind: StageKind
      ClosesAt: DateTimeOffset option
      Advancement: Advancement
      Criteria: CriterionInput list }

type AppError =
    | NotFound of string
    | Invalid of string
    | Conflict of string
