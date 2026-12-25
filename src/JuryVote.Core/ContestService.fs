namespace JuryVote.Core

open System
open FsToolkit.ErrorHandling

/// Admin use cases around contests and their teams.
type ContestService(contests: IContestStore, stages: IStageStore, clock: TimeProvider) =

    let contestNotFound = NotFound "Wettbewerb nicht gefunden."

    /// The stage a new contest gets when none is given.
    let defaultStage: StageInput =
        { Name = "Jurybewertung"
          Kind = Jury
          ClosesAt = None
          Advancement = AllTeams
          Criteria = []
          Options = []
          PublicResults = false
          Weights = [] }

    let getDetails contestId =
        taskResult {
            let! details = contests.Get contestId
            return! details |> Result.requireSome contestNotFound
        }

    let getOpen contestId =
        taskResult {
            let! details = getDetails contestId
            do! details.Contest.IsOpen |> Result.requireTrue (Conflict "Der Wettbewerb ist beendet.")
            return details
        }

    member _.List() = contests.List()

    member _.Get(contestId: int64) = getDetails contestId

    /// Creates an open contest; its first stage opens immediately.
    member _.Create(name: string, teams: TeamInput list, stages: StageInput list) =
        taskResult {
            let! name = Validation.contestName name
            let! teams = teams |> List.traverseResultM Validation.team
            let stages = if stages.IsEmpty then [ defaultStage ] else stages
            let! stages = stages |> List.traverseResultM Validation.stage

            for i, s in List.indexed stages do
                do! Validation.weights (s.Weights |> List.map snd)

                do!
                    s.Weights
                    |> List.forall (fun (position, _) -> position >= 1 && position <= i + 1)
                    |> Result.requireTrue (Invalid "Eine Phase kann nur sich selbst und frühere Phasen einrechnen.")

            let newTeams = teams |> List.map (fun t -> { t with Id = None })
            let! id = contests.Create(name, newTeams, stages, clock.GetUtcNow())
            return id
        }

    /// Copies the name and the stages with their criteria and rules. The copy is open and has no teams,
    /// jurors or votes; fixed closing times are dropped and have to be set again.
    member _.Duplicate(sourceId: int64) =
        taskResult {
            let! source = getDetails sourceId
            let name = source.Contest.Name + " (Kopie)"
            let name = if name.Length > 200 then name.Substring(0, 200) else name

            let copies = ResizeArray<StageInput>()

            for overview in source.Stages do
                let! details = stages.Get overview.Stage.Id

                let criteria =
                    details
                    |> Option.map _.Criteria
                    |> Option.defaultValue []
                    |> List.map (fun c ->
                        { Id = None
                          Name = c.Name
                          Description = c.Description
                          Weight = c.Weight
                          MinScore = c.MinScore
                          MaxScore = c.MaxScore })

                let positionOf id =
                    source.Stages |> List.tryFind (fun o -> o.Stage.Id = id) |> Option.map _.Stage.Position

                copies.Add
                    { Name = overview.Stage.Name
                      Kind = overview.Stage.Kind
                      ClosesAt = None
                      Advancement = overview.Stage.Advancement
                      Criteria = criteria
                      Options =
                        details
                        |> Option.map _.Options
                        |> Option.defaultValue []
                        |> List.map (fun o ->
                            { Id = None
                              Name = o.Name
                              Points = o.Points
                              Count = o.Count })
                      PublicResults = overview.Stage.PublicResults
                      Weights =
                        details
                        |> Option.map _.Weights
                        |> Option.defaultValue []
                        |> List.choose (fun w -> positionOf w.SourceStageId |> Option.map (fun p -> p, w.Weight)) }

            let! id = contests.Create(name, [], List.ofSeq copies, clock.GetUtcNow())
            return id
        }

    member _.Rename(contestId: int64, name: string) =
        taskResult {
            let! _ = getOpen contestId
            let! name = Validation.contestName name
            do! contests.Rename(contestId, name)
        }

    member _.SaveTeams(contestId: int64, teams: TeamInput list) =
        taskResult {
            let! details = getOpen contestId

            do!
                not details.AreTeamsLocked
                |> Result.requireTrue (Conflict "Die Teams stehen fest, sobald jemand bewertet oder abstimmt.")

            let! teams = teams |> List.traverseResultM Validation.team
            do! Validation.knownIds "Team" (details.Teams |> List.map _.Id) (teams |> List.choose _.Id)
            do! contests.SaveTeams(contestId, teams)
        }

    /// Appends a stage. It opens when the stage before it closes. Public stages start with the default options.
    member _.AddStage(contestId: int64, name: string, kind: StageKind) =
        taskResult {
            let! _ = getOpen contestId

            let! stage =
                Validation.stage
                    { defaultStage with
                        Name = name
                        Kind = kind
                        Advancement = AllTeams }

            let! id = stages.Add(contestId, stage)
            return id
        }

    /// Deletes a stage that hasn't opened yet. A contest keeps at least one stage.
    member _.DeleteStage(contestId: int64, stageId: int64) =
        taskResult {
            let! details = getOpen contestId

            let! overview =
                details.Stages
                |> List.tryFind (fun o -> o.Stage.Id = stageId)
                |> Result.requireSome (NotFound "Phase nicht gefunden.")

            do! (overview.Stage.Status = Planned) |> Result.requireTrue (Conflict "Nur Phasen, die noch nicht begonnen haben, können gelöscht werden.")
            do! (details.Stages.Length > 1) |> Result.requireTrue (Conflict "Ein Wettbewerb braucht mindestens eine Phase.")
            do! stages.Delete stageId
        }

    /// Moves a stage that hasn't opened yet one place up (-1) or down (+1) among the stages that haven't opened.
    member _.MoveStage(contestId: int64, stageId: int64, offset: int) =
        taskResult {
            let! details = getOpen contestId

            let! overview =
                details.Stages
                |> List.tryFind (fun o -> o.Stage.Id = stageId)
                |> Result.requireSome (NotFound "Phase nicht gefunden.")

            let target = overview.Stage.Position + offset

            let! other =
                details.Stages
                |> List.tryFind (fun o -> o.Stage.Position = target)
                |> Result.requireSome (Invalid "Die Phase kann nicht weiter verschoben werden.")

            do!
                (overview.Stage.Status = Planned && other.Stage.Status = Planned)
                |> Result.requireTrue (Conflict "Nur Phasen, die noch nicht begonnen haben, können verschoben werden.")

            do! stages.Move(stageId, target)
        }

    /// Deletes the contest and everything in it. Its jurors' devices go back to the pairing screen.
    member _.Delete(contestId: int64) =
        taskResult {
            let! _ = getDetails contestId
            do! contests.Delete contestId
        }
