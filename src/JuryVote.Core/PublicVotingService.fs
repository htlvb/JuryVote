namespace JuryVote.Core

open System
open FsToolkit.ErrorHandling

/// What a voter sees while the stage is open.
type VoterBallot =
    { Voter: Voter
      Contest: Contest
      Stage: Stage
      Teams: Team list
      Options: VoteOption list
      Votes: PublicVote list }

/// What a voter sees once the stage has closed.
type VoterResult =
    /// The stage's own ranking (points of this stage), best first.
    | Shown of Stage * Scoring.TeamScore list
    | Hidden of Stage

/// A redeemed code: the voter and until when their cookie is valid.
type VoterSession =
    { VoterId: int64
      ExpiresAt: DateTimeOffset }

/// Public voting: issuing access codes, redeeming them, voting, results for voters.
type PublicVotingService
    (stages: IStageStore, publicVotes: IPublicVoteStore, codes: IAccessCodeStore, generator: ICodeGenerator, clock: TimeProvider)
    =

    static let layouts = set [ 1; 2; 4 ]

    /// The voter cookie lasts until the closing time plus this margin.
    static member CookieMargin = TimeSpan.FromHours 1.0

    /// Without a closing time, the voter cookie lasts this long.
    static member CookieLifetimeWithoutClosingTime = TimeSpan.FromDays 1.0

    member private _.Now = clock.GetUtcNow()

    /// Current and before its closing time (votes check the time even if the periodic closing hasn't run yet).
    member private this.TakesVotes(stage: Stage) =
        stage.IsCurrent && not (stage.ClosesAt |> Option.exists (fun at -> at <= this.Now))

    member private _.GetPublic(stageId: int64) =
        taskResult {
            let! details = stages.Get stageId
            let! details = details |> Result.requireSome (NotFound "Phase nicht gefunden.")
            do! (details.Stage.Kind = Public) |> Result.requireTrue (NotFound "Phase nicht gefunden.")
            return details
        }

    member private this.Load(voterId: int64) =
        taskResult {
            let! voter = publicVotes.GetVoter voterId
            let! voter = voter |> Result.requireSome (NotFound "Abstimmende Person nicht gefunden.")
            let! details = this.GetPublic voter.StageId
            return voter, details
        }

    member private this.SessionFor(stage: Stage, voterId: int64) =
        { VoterId = voterId
          ExpiresAt =
            match stage.ClosesAt with
            | Some at -> at + PublicVotingService.CookieMargin
            | None -> this.Now + PublicVotingService.CookieLifetimeWithoutClosingTime }

    /// Public stages that codes can be issued for.
    member _.IssuableStages() = stages.CurrentStages Public

    /// Name of a public stage for the issuing screen.
    member this.Stage(stageId: int64) =
        taskResult {
            let! details = this.GetPublic stageId
            return details.Contest, details.Stage
        }

    /// The codes the issuing screen shows: one per slot (tile). Redeemed codes are replaced, codes of slots the
    /// screen no longer shows expire. Polled by the screen.
    member this.Issue(stageId: int64, screenId: string, slots: int, issuedBy: string) =
        taskResult {
            do! layouts.Contains slots |> Result.requireTrue (Invalid "Ein Bildschirm zeigt 1, 2 oder 4 Codes.")

            do!
                (not (String.IsNullOrEmpty screenId)
                 && screenId.Length <= 64
                 && screenId |> Seq.forall (fun c -> Char.IsAsciiLetterOrDigit c || c = '-' || c = '_'))
                |> Result.requireTrue (Invalid "Ungültige Bildschirm-ID.")

            let! details = this.GetPublic stageId
            do! this.TakesVotes details.Stage |> Result.requireTrue (Conflict "Die Abstimmung ist beendet.")

            do!
                (not details.Teams.IsEmpty && not details.Options.IsEmpty)
                |> Result.requireTrue (Conflict "Die Phase braucht Teams und Stimmoptionen, bevor Codes ausgegeben werden können.")

            let! issued = codes.Sync(stageId, screenId, slots, generator.AccessCode, issuedBy, this.Now)
            return issued
        }

    /// Redeems a code: creates a voter. A visitor who already votes in the code's stage keeps their voter and the
    /// code stays unused.
    member this.Redeem(code: string, existingVoterId: int64 option) =
        taskResult {
            let invalid = NotFound "Der Code ist unbekannt oder wurde bereits verwendet."
            let code = if isNull code then "" else code.Trim()
            let! stageId = codes.StageOf code
            let! stageId = stageId |> Result.requireSome invalid
            let! details = this.GetPublic stageId
            do! this.TakesVotes details.Stage |> Result.requireTrue (Conflict "Die Abstimmung ist beendet.")

            let! existing =
                match existingVoterId with
                | Some id -> publicVotes.GetVoter id
                | None -> Threading.Tasks.Task.FromResult None

            match existing with
            | Some voter when voter.StageId = stageId -> return this.SessionFor(details.Stage, voter.Id)
            | _ ->
                let! voterId = codes.Redeem(code, this.Now)
                let! voterId = voterId |> Result.requireSome invalid
                return this.SessionFor(details.Stage, voterId)
        }

    member this.Ballot(voterId: int64) =
        taskResult {
            let! voter, details = this.Load voterId
            do! this.TakesVotes details.Stage |> Result.requireTrue (Conflict "Die Abstimmung ist beendet.")
            let! own = publicVotes.ForVoter voterId

            return
                { Voter = voter
                  Contest = details.Contest
                  Stage = details.Stage
                  Teams = details.Teams
                  Options = details.Options
                  Votes = own }
        }

    /// Gives a team an option, or removes the voter's vote for it (None).
    member this.Vote(voterId: int64, teamId: int64, optionId: int64 option) =
        taskResult {
            let! _, details = this.Load voterId
            do! this.TakesVotes details.Stage |> Result.requireTrue (Conflict "Die Abstimmung ist beendet.")
            do! details.Teams |> List.exists (fun t -> t.Id = teamId) |> Result.requireTrue (Invalid "Unbekanntes Team.")

            let! maxCount =
                match optionId with
                | Some id ->
                    details.Options
                    |> List.tryFind (fun o -> o.Id = id)
                    |> Option.map _.Count
                    |> Result.requireSome (Invalid "Unbekannte Stimmoption.")
                | None -> Ok 0

            match! publicVotes.Set(voterId, teamId, optionId, maxCount, this.Now) with
            | Saved -> return ()
            | LimitReached -> return! Error(Conflict "Keine Stimmen dieser Art mehr übrig.")
            | NotTakingVotes -> return! Error(Conflict "Die Abstimmung ist beendet.")
        }

    /// After closing: the ranking if the stage's result is public.
    member this.Result(voterId: int64) =
        taskResult {
            let! _, details = this.Load voterId
            do! (not (this.TakesVotes details.Stage)) |> Result.requireTrue (Conflict "Die Abstimmung läuft noch.")

            if details.Stage.PublicResults then
                let! stageVotes = publicVotes.ForStage details.Stage.Id
                let results = Scoring.calculatePublic details.Teams details.Options stageVotes
                return Shown(details.Stage, results.Ranking)
            else
                return Hidden details.Stage
        }
