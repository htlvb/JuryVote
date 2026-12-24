namespace JuryVote.Core

open System
open FsToolkit.ErrorHandling

type PresentationSlide =
    { Rank: int
      Team: Team
      Total: float
      Percent: float }

/// Admin use cases around one stage: criteria, now pitching, jurors, closing, results.
type StageService(stages: IStageStore, jurors: IJurorStore, votes: IVoteStore, clock: TimeProvider) =

    let getDetails stageId =
        taskResult {
            let! details = stages.Get stageId
            return! details |> Result.requireSome (NotFound "Stage not found.")
        }

    let getOpen stageId =
        taskResult {
            let! details = getDetails stageId
            do! details.Stage.IsOpen |> Result.requireTrue (Conflict "The stage isn't open.")
            return details
        }

    let getJurorOf (details: StageDetails) jurorId =
        details.Jurors
        |> List.tryFind (fun j -> j.Id = jurorId)
        |> Result.requireSome (NotFound "Jury member not found.")

    let calculate (details: StageDetails) =
        task {
            let! stageVotes = votes.ForStage details.Stage.Id
            return stageVotes, Scoring.calculate details.Teams details.Criteria details.Jurors stageVotes
        }

    member _.Get(stageId: int64) = getDetails stageId

    member _.OpenJuryStages() = stages.OpenJuryStages()

    /// Criteria can be edited until the stage closes. Once it has jurors, only text and weights can change.
    member _.SaveCriteria(stageId: int64, criteria: CriterionInput list) =
        taskResult {
            let! details = getDetails stageId

            do!
                (details.Stage.Status <> Closed)
                |> Result.requireTrue (Conflict "The stage is closed.")

            let! criteria = criteria |> List.traverseResultM Validation.criterion
            do! Validation.knownIds "criterion" (details.Criteria |> List.map _.Id) (criteria |> List.choose _.Id)

            if details.IsStructureLocked then
                let existing = details.Criteria |> List.map (fun c -> c.Id, c) |> Map.ofList

                let unchangedStructure =
                    criteria.Length = existing.Count
                    && criteria
                       |> List.forall (fun c ->
                           match c.Id |> Option.bind existing.TryFind with
                           | Some old -> old.MinScore = c.MinScore && old.MaxScore = c.MaxScore
                           | None -> false)

                do!
                    unchangedStructure
                    |> Result.requireTrue (
                        Conflict
                            "Once jury members have been added, criteria can't be added or removed and their score ranges can't change."
                    )

            do! stages.SaveCriteria(stageId, criteria)
        }

    member _.SetCurrentTeam(stageId: int64, teamId: int64 option) =
        taskResult {
            let! details = getOpen stageId

            match teamId with
            | Some id ->
                do!
                    details.Teams
                    |> List.exists (fun t -> t.Id = id)
                    |> Result.requireTrue (Invalid "Unknown team.")
            | None -> ()

            do! stages.SetCurrentTeam(stageId, teamId)
        }

    /// Closes the open stage. The teams selected by its rule go on to the next stage, which opens;
    /// closing the last stage ends the contest. Can't be undone.
    member _.Close(stageId: int64) =
        taskResult {
            let! details = getOpen stageId
            let! _, results = calculate details
            let advancing = Scoring.advancing details.Stage.Advancement results.Ranking
            do! stages.Close(stageId, advancing |> List.map _.Id, clock.GetUtcNow())
        }

    member _.RenameJuror(stageId: int64, jurorId: int64, name: string) =
        taskResult {
            let! details = getOpen stageId
            let! _ = getJurorOf details jurorId
            let! name = Validation.jurorName name
            do! jurors.Rename(jurorId, name)
        }

    member _.RemoveJuror(stageId: int64, jurorId: int64) =
        taskResult {
            let! details = getOpen stageId
            let! _ = getJurorOf details jurorId
            do! jurors.Delete jurorId
        }

    member _.Results(stageId: int64) =
        taskResult {
            let! details = getDetails stageId
            let! stageVotes, results = calculate details
            return details, stageVotes, results
        }

    /// Slides from last rank to first. Only for closed stages.
    member _.Presentation(stageId: int64) =
        taskResult {
            let! details = getDetails stageId

            do!
                (details.Stage.Status = Closed)
                |> Result.requireTrue (Conflict "The presentation is only available once the stage has closed.")

            let! _, results = calculate details

            let slides =
                results.Ranking
                |> List.rev
                |> List.map (fun t ->
                    { Rank = t.Rank
                      Team = t.Team
                      Total = t.Total
                      Percent = t.Percent })

            return details, results.MaxTotal, slides
        }
