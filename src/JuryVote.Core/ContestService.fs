namespace JuryVote.Core

open System
open FsToolkit.ErrorHandling

/// Admin use cases around contests and their teams.
type ContestService(contests: IContestStore, stages: IStageStore, clock: TimeProvider) =

    let contestNotFound = NotFound "Contest not found."

    /// The stage a new contest gets when none is given.
    let defaultStage: StageInput =
        { Name = "Jury vote"
          Kind = Jury
          ClosesAt = None
          Advancement = AllTeams
          Criteria = [] }

    let getDetails contestId =
        taskResult {
            let! details = contests.Get contestId
            return! details |> Result.requireSome contestNotFound
        }

    let getOpen contestId =
        taskResult {
            let! details = getDetails contestId
            do! details.Contest.IsOpen |> Result.requireTrue (Conflict "The contest has ended.")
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
            let newTeams = teams |> List.map (fun t -> { t with Id = None })
            let! id = contests.Create(name, newTeams, stages, clock.GetUtcNow())
            return id
        }

    /// Copies the name and the stages with their criteria and rules. The copy is open and has no teams,
    /// jurors or votes; fixed closing times are dropped and have to be set again.
    member _.Duplicate(sourceId: int64) =
        taskResult {
            let! source = getDetails sourceId
            let name = source.Contest.Name + " (copy)"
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

                copies.Add
                    { Name = overview.Stage.Name
                      Kind = overview.Stage.Kind
                      ClosesAt = None
                      Advancement = overview.Stage.Advancement
                      Criteria = criteria }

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
                |> Result.requireTrue (Conflict "Teams are fixed once jury members have been added.")

            let! teams = teams |> List.traverseResultM Validation.team
            do! Validation.knownIds "team" (details.Teams |> List.map _.Id) (teams |> List.choose _.Id)
            do! contests.SaveTeams(contestId, teams)
        }

    /// Deletes the contest and everything in it. Its jurors' devices go back to the pairing screen.
    member _.Delete(contestId: int64) =
        taskResult {
            let! _ = getDetails contestId
            do! contests.Delete contestId
        }
