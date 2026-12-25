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

/// What a voter can give a team in a public stage, e.g. "Favorit": 1 point, to up to 3 teams.
type VoteOption =
    { Id: int64
      Name: string
      Points: int
      /// How many teams a voter can give this option.
      Count: int }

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

/// Planned → Open → Running → Closed.
type StageStatus =
    /// Waits for the stage before it to close.
    | Planned
    /// Current stage without participants yet: teams, criteria ranges and the closing mode can still change.
    | Open
    /// Current stage with at least one participant (juror; later also voters): its structure is fixed.
    | Running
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
      CurrentTeamId: int64 option
      /// Public stage: voters see the result after closing.
      PublicResults: bool
      /// At least one juror (jury stage) or voter (public stage) has joined.
      HasParticipants: bool }

    member s.Status =
        match s.OpenedAt, s.ClosedAt with
        | None, _ -> Planned
        | Some _, Some _ -> Closed
        | Some _, None when s.HasParticipants -> Running
        | Some _, None -> Open

    /// The contest's current stage (Open or Running): takes jurors and votes, can be closed.
    member s.IsCurrent =
        match s.Status with
        | Open
        | Running -> true
        | Planned
        | Closed -> false

/// Share (in %) of a stage's result in the ranking of the stage that owns the weight.
type StageWeight = { SourceStageId: int64; Weight: float }

type Juror =
    { Id: int64
      StageId: int64
      Name: string
      CreatedAt: DateTimeOffset }

module Jurors =
    /// The name a juror gets on joining: "Jurymitglied 1", "Jurymitglied 2", … (the first one not taken in the stage).
    /// Only admins see it, and they can change it.
    let defaultName (taken: string seq) =
        let taken = Set.ofSeq taken
        Seq.initInfinite (fun i -> $"Jurymitglied {i + 1}") |> Seq.find (fun name -> not (taken.Contains name))

type Vote =
    { JurorId: int64
      TeamId: int64
      CriterionId: int64
      Score: int }

/// An anonymous visitor of a public stage.
type Voter =
    { Id: int64
      StageId: int64
      CreatedAt: DateTimeOffset }

/// One option given to one team. A voter gives each team at most one option.
type PublicVote =
    { VoterId: int64
      TeamId: int64
      OptionId: int64 }

/// A stage as listed on its contest's page.
type StageOverview =
    { Stage: Stage
      TeamCount: int
      /// Jurors (jury stage) or voters (public stage).
      JurorCount: int }

/// A contest with all its teams (pitch order) and its stages (in order).
type ContestDetails =
    { Contest: Contest
      Teams: Team list
      Stages: StageOverview list }

    /// The contest's teams are fixed once the first stage is running (or closed).
    member d.AreTeamsLocked =
        match d.Stages with
        | first :: _ -> first.Stage.Status = Running || first.Stage.Status = Closed
        | [] -> false

/// A stage with its teams (pitch order), criteria (display order) and jurors.
type StageDetails =
    { Contest: Contest
      Stage: Stage
      /// Number of stages in the contest.
      StageCount: int
      Teams: Team list
      Criteria: Criterion list
      Jurors: Juror list
      /// Public stage: vote options (display order).
      Options: VoteOption list
      VoterCount: int
      /// Empty: only the stage itself counts.
      Weights: StageWeight list
      /// The stages before this one, in order.
      EarlierStages: Stage list
      /// Teams of the previous stage (empty for the first stage).
      PreviousTeams: Team list
      /// Teams of the next stage once it has opened (empty otherwise).
      NextTeamIds: int64 list
      /// The stage after this one, if any.
      NextStage: Stage option }

    /// Weights with the default (100 % for the stage itself) filled in.
    member d.EffectiveWeights =
        if d.Weights.IsEmpty then
            [ { SourceStageId = d.Stage.Id; Weight = 100.0 } ]
        else
            d.Weights

    /// True if earlier stages count towards this stage's ranking.
    member d.IsCombined =
        d.EffectiveWeights |> List.exists (fun w -> w.SourceStageId <> d.Stage.Id && w.Weight > 0.0)

    /// Teams, criteria ranges, the set of criteria and the closing mode are fixed once the stage is running.
    member d.IsStructureLocked = d.Stage.HasParticipants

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
      CurrentStageKind: StageKind option
      /// Jurors or voters of the current stage.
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

/// Input for creating or updating a vote option. Id = None means a new option.
type VoteOptionInput =
    { Id: int64 option
      Name: string
      Points: int
      Count: int }

/// Input for creating a stage.
type StageInput =
    { Name: string
      Kind: StageKind
      ClosesAt: DateTimeOffset option
      Advancement: Advancement
      Criteria: CriterionInput list
      Options: VoteOptionInput list
      PublicResults: bool
      /// (1-based position of a stage of the same contest, weight in %); empty: only the stage itself counts.
      Weights: (int * float) list }

/// Settings of an existing stage.
/// What can change after a stage was created. Its kind can't: it is chosen when the stage is created.
type StageSettings =
    { Name: string
      PublicResults: bool
      ClosesAt: DateTimeOffset option
      Advancement: Advancement
      /// Empty: only the stage itself counts.
      Weights: StageWeight list }

type AppError =
    | NotFound of string
    | Invalid of string
    | Conflict of string
