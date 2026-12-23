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
      EndedAt: DateTimeOffset option
      CurrentTeamId: int64 option }

    member c.IsOpen = c.EndedAt.IsNone

type Juror =
    { Id: int64
      ContestId: int64
      Name: string
      CreatedAt: DateTimeOffset }

type Vote =
    { JurorId: int64
      TeamId: int64
      CriterionId: int64
      Score: int }

/// A contest with its teams (pitch order), criteria (display order) and jurors.
type ContestDetails =
    { Contest: Contest
      Teams: Team list
      Criteria: Criterion list
      Jurors: Juror list }

    /// Teams, criteria ranges and the set of criteria are fixed once jurors exist.
    member d.IsStructureLocked = not d.Jurors.IsEmpty

type ContestSummary =
    { Id: int64
      Name: string
      CreatedAt: DateTimeOffset
      EndedAt: DateTimeOffset option
      TeamCount: int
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

type AppError =
    | NotFound of string
    | Invalid of string
    | Conflict of string
