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
    /// Deletes the contest with its teams, stages, criteria, jurors, votes, codes and links.
    abstract Delete: contestId: int64 -> Task<unit>

type IStageStore =
    abstract Get: stageId: int64 -> Task<StageDetails option>
    /// Replaces the criteria like IContestStore.SaveTeams.
    abstract SaveCriteria: stageId: int64 * criteria: CriterionInput list -> Task<unit>
    /// Replaces the vote options like SaveCriteria.
    abstract SaveOptions: stageId: int64 * options: VoteOptionInput list -> Task<unit>
    abstract SetCurrentTeam: stageId: int64 * teamId: int64 option -> Task<unit>
    /// Closes the stage (unless it is already closed) and drops its unredeemed access codes. If a next stage exists
    /// it opens with the advancing teams; otherwise the contest ends. `advancing` is called while the store holds the
    /// database's write lock, before it writes: no vote can be saved between counting and closing. It may read
    /// through other connections but must not write.
    abstract Close: stageId: int64 * advancing: (unit -> Task<int64 list>) * at: DateTimeOffset -> Task<unit>
    /// Appends a (not yet opened) stage to the contest.
    /// Appends a stage; the contest's first stage opens at `at` with all its teams.
    abstract Add: contestId: int64 * stage: StageInput * at: DateTimeOffset -> Task<int64>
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
    /// Saves the score. Atomic with the check that the juror's stage takes votes (open, before its closing time):
    /// false if it doesn't.
    abstract Save: vote: Vote * at: DateTimeOffset -> Task<bool>

type PublicVoteWrite =
    | Saved
    /// The voter has already given the option to the maximum number of other teams.
    | LimitReached
    /// The stage is closed or its closing time has come.
    | NotTakingVotes

type IPublicVoteStore =
    abstract GetVoter: voterId: int64 -> Task<Voter option>
    abstract ForStage: stageId: int64 -> Task<PublicVote list>
    abstract ForVoter: voterId: int64 -> Task<PublicVote list>
    /// Gives the team the option (replacing the voter's earlier option for it), or removes the vote (None).
    /// One statement, so the checks (stage takes votes, fewer than `maxCount` other teams have the option) and the
    /// write can't interleave with a parallel request. A voter has at most one vote per team (primary key).
    abstract Set:
        voterId: int64 * teamId: int64 * optionId: int64 option * maxCount: int * at: DateTimeOffset ->
            Task<PublicVoteWrite>

/// The code a tile of an issuing screen currently shows.
type IssuedSlot = { Slot: int; Code: string }

type IAccessCodeStore =
    /// Makes slots 0 … slots − 1 of the screen show one unredeemed code each, creating codes with `newCode` where
    /// needed, and drops unredeemed codes of the screen's other slots. Returns the slots and how many of the
    /// screen's codes have been redeemed.
    abstract Sync:
        stageId: int64 * screenId: string * slots: int * newCode: (unit -> string) * issuedBy: string * at: DateTimeOffset ->
            Task<IssuedSlot list * int>
    /// The stage of an unredeemed code.
    abstract StageOf: code: string -> Task<int64 option>
    /// Marks an unredeemed code as redeemed and creates its voter, in one transaction. None if it isn't unredeemed.
    abstract Redeem: code: string * at: DateTimeOffset -> Task<int64 option>

/// A one-time link behind the QR code on a stage page: the device that opens it joins the stage (as an issuer of
/// access codes on a public stage, as a juror on a jury stage).
type JoinLink =
    { Id: int64
      Token: string
      StageId: int64
      CreatedAt: DateTimeOffset
      Redeemed: bool }

type IJoinLinkStore =
    /// The stage's unredeemed link created after `reuseAfter`; if there is none, deletes the stage's unredeemed links
    /// and stores a new one with `newToken`. Also returns how many of the stage's links were redeemed after
    /// `redeemedSince`.
    abstract Current:
        stageId: int64 * newToken: (unit -> string) * at: DateTimeOffset * reuseAfter: DateTimeOffset * redeemedSince: DateTimeOffset ->
            Task<JoinLink * int>
    abstract Find: token: string -> Task<JoinLink option>
    /// Marks the link as redeemed if it is unredeemed and was created after `notBefore`. False otherwise.
    abstract Redeem: token: string * at: DateTimeOffset * notBefore: DateTimeOffset -> Task<bool>
    /// Like Redeem, and in the same transaction creates a juror in the link's stage with the next free default name
    /// (Jurors.defaultName). The new juror's id, or None if the link can't be redeemed.
    abstract RedeemForJuror: token: string * at: DateTimeOffset * notBefore: DateTimeOffset -> Task<int64 option>
    abstract DeleteUnredeemed: stageId: int64 -> Task<unit>

type ICodeGenerator =
    /// Long random code (≥ 128 bit, URL-safe) for public voting and join links.
    abstract AccessCode: unit -> string
