namespace JuryVote.Core

open System
open FsToolkit.ErrorHandling

type Ballot =
    { Juror: Juror
      Contest: Contest
      Stage: Stage
      StageCount: int
      Teams: Team list
      Criteria: Criterion list
      Votes: Vote list }

/// Juror use cases.
type VotingService(jurors: IJurorStore, stages: IStageStore, votes: IVoteStore, clock: TimeProvider) =

    let load jurorId =
        taskResult {
            let! juror = jurors.Get jurorId
            let! juror = juror |> Result.requireSome (NotFound "Jurymitglied nicht gefunden.")
            let! details = stages.Get juror.StageId
            let! details = details |> Result.requireSome (NotFound "Phase nicht gefunden.")
            // The closing time counts even if the periodic closing hasn't run yet.
            let due = details.Stage.ClosesAt |> Option.exists (fun at -> at <= clock.GetUtcNow())
            do! (details.Stage.IsCurrent && not due) |> Result.requireTrue (Conflict "Die Phase ist abgeschlossen.")
            return juror, details
        }

    member _.Ballot(jurorId: int64) =
        taskResult {
            let! juror, details = load jurorId
            let! own = votes.ForJuror jurorId

            return
                { Juror = juror
                  Contest = details.Contest
                  Stage = details.Stage
                  StageCount = details.StageCount
                  Teams = details.Teams
                  Criteria = details.Criteria
                  Votes = own }
        }

    member _.Vote(jurorId: int64, teamId: int64, criterionId: int64, score: int) =
        taskResult {
            let! _, details = load jurorId

            do!
                details.Teams
                |> List.exists (fun t -> t.Id = teamId)
                |> Result.requireTrue (Invalid "Unbekanntes Team.")

            let! criterion =
                details.Criteria
                |> List.tryFind (fun c -> c.Id = criterionId)
                |> Result.requireSome (Invalid "Unbekanntes Kriterium.")

            do!
                (score >= criterion.MinScore && score <= criterion.MaxScore)
                |> Result.requireTrue (
                    Invalid $"Die Bewertung muss zwischen {criterion.MinScore} und {criterion.MaxScore} liegen."
                )

            let! saved =
                votes.Save(
                    { JurorId = jurorId
                      TeamId = teamId
                      CriterionId = criterionId
                      Score = score },
                    clock.GetUtcNow()
                )

            // The stage closed between the check above and the save.
            do! saved |> Result.requireTrue (Conflict "Die Phase ist abgeschlossen.")
        }
