namespace JuryVote.Core

open System
open System.Threading.Tasks

type IContestStore =
    abstract List: unit -> Task<ContestSummary list>
    abstract Get: contestId: int64 -> Task<ContestDetails option>
    abstract Create: name: string * criteria: CriterionInput list * teams: TeamInput list * createdAt: DateTimeOffset -> Task<int64>
    abstract Rename: contestId: int64 * name: string -> Task<unit>
    /// Replaces the teams: updates those with an id, inserts new ones, deletes missing ones. List order = pitch order.
    abstract SaveTeams: contestId: int64 * teams: TeamInput list -> Task<unit>
    /// Replaces the criteria like SaveTeams.
    abstract SaveCriteria: contestId: int64 * criteria: CriterionInput list -> Task<unit>
    abstract SetCurrentTeam: contestId: int64 * teamId: int64 option -> Task<unit>
    abstract End: contestId: int64 * endedAt: DateTimeOffset -> Task<unit>
    /// Deletes the contest with its teams, criteria, jurors, votes and pairings.
    abstract Delete: contestId: int64 -> Task<unit>

type IJurorStore =
    abstract Get: jurorId: int64 -> Task<Juror option>
    abstract Rename: jurorId: int64 * name: string -> Task<unit>
    /// Deletes the juror and their votes.
    abstract Delete: jurorId: int64 -> Task<unit>

/// Used by the authorization handler on every juror request.
type IJurorSessionCheck =
    /// True if the juror exists and their contest is open.
    abstract IsActive: jurorId: int64 -> Task<bool>

type IVoteStore =
    abstract ForContest: contestId: int64 -> Task<Vote list>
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
    /// Creates a juror and links it to the pending code in one transaction. None if the code isn't pending.
    abstract Redeem:
        code: string * contestId: int64 * jurorName: string * at: DateTimeOffset * notBefore: DateTimeOffset ->
            Task<int64 option>
    abstract State: deviceId: string * notBefore: DateTimeOffset -> Task<PairingState>
    /// Removes the device's redeemed pairing once the device has received its juror cookie.
    abstract Complete: deviceId: string -> Task<unit>

type ICodeGenerator =
    abstract PairingCode: unit -> string
    abstract DeviceId: unit -> string
