namespace JuryVote.Core

open System
open FsToolkit.ErrorHandling

/// Pairing a jury device with a jury stage: the device shows a code, an admin redeems it.
type PairingService(pairings: IPairingStore, stages: IStageStore, codes: ICodeGenerator, clock: TimeProvider) =

    let unknownCode = NotFound "Unknown, expired or already used code."

    /// Codes created at or before this have expired.
    let notBefore (now: DateTimeOffset) = now - Codes.PairingCodeLifetime

    member _.NewDeviceId() = codes.DeviceId()

    /// Creates a new code for the device. Any earlier code of the device stops working.
    member _.Start(deviceId: string) =
        task {
            let mutable code = None
            let mutable attempt = 0

            while code.IsNone do
                attempt <- attempt + 1

                if attempt > 5 then
                    failwith "Could not generate a unique pairing code."

                let candidate = codes.PairingCode()
                let now = clock.GetUtcNow()
                let! stored = pairings.TryStart(deviceId, candidate, now, notBefore now)

                if stored then
                    code <- Some candidate

            return code.Value
        }

    /// Current state for the device. A Paired result is returned once; afterwards the pairing is removed.
    member _.Poll(deviceId: string) =
        task {
            match! pairings.State(deviceId, notBefore (clock.GetUtcNow())) with
            | Paired jurorId ->
                do! pairings.Complete deviceId
                return Paired jurorId
            | state -> return state
        }

    member _.Check(code: string) =
        taskResult {
            let! pending = pairings.IsPending(Codes.normalize code, notBefore (clock.GetUtcNow()))
            do! pending |> Result.requireTrue unknownCode
        }

    /// Creates a new juror in the stage and links them to the device that shows the code.
    member _.Redeem(code: string, stageId: int64, name: string) =
        taskResult {
            let! name = Validation.jurorName name
            let! details = stages.Get stageId
            let! details = details |> Result.requireSome (NotFound "Stage not found.")
            do! details.Stage.IsCurrent |> Result.requireTrue (Conflict "The stage isn't open.")
            do! (details.Stage.Kind = Jury) |> Result.requireTrue (Invalid "Jury members can only join jury stages.")

            do!
                (not details.Teams.IsEmpty && not details.Criteria.IsEmpty)
                |> Result.requireTrue (Conflict "Add teams and criteria before adding jury members.")

            let now = clock.GetUtcNow()
            let! jurorId = pairings.Redeem(Codes.normalize code, stageId, name, now, notBefore now)
            return! jurorId |> Result.requireSome unknownCode
        }
