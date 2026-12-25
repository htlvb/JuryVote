namespace JuryVote.Core

open System
open System.Threading.Tasks

type IContestStore =
    abstract List: unit -> Task<ContestSummary list>
    abstract Get: contestId: int64 -> Task<ContestDetails option>
    /// Creates the contest with its teams and stages; the first stage opens at `createdAt` with all teams.
    abstract Create:
        name: string * teams: TeamInput list * stages: StageInput list * createdAt: DateTimeOffset -> Task<int64>
    abstract Rename: contestId: int64 * name: string -> Task<unit>
    /// Replaces the teams: updates those with an id, inserts new ones, deletes missing ones. List order = pitch order.
    /// The first stage's team list follows.
    abstract SaveTeams: contestId: int64 * teams: TeamInput list -> Task<unit>
    /// Deletes the contest with its teams, stages, criteria, jurors, votes and pairings.
    abstract Delete: contestId: int64 -> Task<unit>

type IStageStore =
    abstract Get: stageId: int64 -> Task<StageDetails option>
    /// Open jury stages of open contests, for pairing devices.
    abstract OpenJuryStages: unit -> Task<(Contest * Stage) list>
    /// Replaces the criteria like IContestStore.SaveTeams.
    abstract SaveCriteria: stageId: int64 * criteria: CriterionInput list -> Task<unit>
    abstract SetCurrentTeam: stageId: int64 * teamId: int64 option -> Task<unit>
    /// Closes the stage. If a next stage exists it opens with `advancing` as its teams; otherwise the contest ends.
    abstract Close: stageId: int64 * advancing: int64 list * at: DateTimeOffset -> Task<unit>
    /// Appends a (not yet opened) stage to the contest.
    abstract Add: contestId: int64 * stage: StageInput -> Task<int64>
    abstract SaveSettings: stageId: int64 * settings: StageSettings -> Task<unit>
    /// Deletes the stage; later stages move up.
    abstract Delete: stageId: int64 -> Task<unit>
    /// Swaps the stage with the one at `position` in the same contest.
    abstract Move: stageId: int64 * position: int -> Task<unit>
    /// Replaces the teams of the stage.
    abstract SaveTeams: stageId: int64 * teamIds: int64 list -> Task<unit>
    /// Open stages whose closing time has come.
    abstract DueToClose: now: DateTimeOffset -> Task<int64 list>

type IJurorStore =
    abstract Get: jurorId: int64 -> Task<Juror option>
    abstract Rename: jurorId: int64 * name: string -> Task<unit>
    /// Deletes the juror and their votes.
    abstract Delete: jurorId: int64 -> Task<unit>

/// Used by the authorization handler on every juror request.
type IJurorSessionCheck =
    /// True if the juror exists and their stage is open.
    abstract IsActive: jurorId: int64 -> Task<bool>

type IVoteStore =
    abstract ForStage: stageId: int64 -> Task<Vote list>
    abstract ForJuror: jurorId: int64 -> Task<Vote list>
    abstract Save: vote: Vote * at: DateTimeOffset -> Task<unit>

type PairingState =
    | NoPairing
    | Pending of code: string
    | Paired of jurorId: int64

/// Pairings created at or before `notBefore` have expired: they are ignored and deleted on the next TryStart.
type IPairingStore =
    /// Deletes expired pairings and any earlier pairing of the device, then stores the new code.
    /// False if the code already exists.
    abstract TryStart: deviceId: string * code: string * at: DateTimeOffset * notBefore: DateTimeOffset -> Task<bool>
    abstract IsPending: code: string * notBefore: DateTimeOffset -> Task<bool>
    /// Creates a juror in the stage and links it to the pending code in one transaction. None if the code isn't pending.
    abstract Redeem:
        code: string * stageId: int64 * jurorName: string * at: DateTimeOffset * notBefore: DateTimeOffset ->
            Task<int64 option>
    abstract State: deviceId: string * notBefore: DateTimeOffset -> Task<PairingState>
    /// Removes the device's redeemed pairing once the device has received its juror cookie.
    abstract Complete: deviceId: string -> Task<unit>

type ICodeGenerator =
    abstract PairingCode: unit -> string
    abstract DeviceId: unit -> string
