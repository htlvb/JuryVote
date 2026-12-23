namespace JuryVote.Core

open System
open FsToolkit.ErrorHandling

type PresentationSlide =
    { Rank: int
      Team: Team
      Total: float
      Percent: float }

/// Admin use cases around contests, teams, criteria and jurors.
type ContestService(contests: IContestStore, jurors: IJurorStore, votes: IVoteStore, clock: TimeProvider) =

    let contestNotFound = NotFound "Contest not found."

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

    let getJurorOf (details: ContestDetails) jurorId =
        details.Jurors
        |> List.tryFind (fun j -> j.Id = jurorId)
        |> Result.requireSome (NotFound "Jury member not found.")

    member _.List() = contests.List()

    member _.Get(contestId: int64) = getDetails contestId

    member _.Create(name: string, criteria: CriterionInput list, teams: TeamInput list) =
        taskResult {
            let! name = Validation.contestName name
            let! criteria = criteria |> List.traverseResultM Validation.criterion
            let! teams = teams |> List.traverseResultM Validation.team
            let newCriteria = criteria |> List.map (fun c -> { c with Id = None })
            let newTeams = teams |> List.map (fun t -> { t with Id = None })
            let! id = contests.Create(name, newCriteria, newTeams, clock.GetUtcNow())
            return id
        }

    /// Copies name and criteria. The copy is open and has no teams, jurors or votes.
    member _.Duplicate(sourceId: int64) =
        taskResult {
            let! source = getDetails sourceId
            let name = source.Contest.Name + " (copy)"
            let name = if name.Length > 200 then name.Substring(0, 200) else name

            let criteria =
                source.Criteria
                |> List.map (fun c ->
                    { Id = None
                      Name = c.Name
                      Description = c.Description
                      Weight = c.Weight
                      MinScore = c.MinScore
                      MaxScore = c.MaxScore })

            let! id = contests.Create(name, criteria, [], clock.GetUtcNow())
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
                not details.IsStructureLocked
                |> Result.requireTrue (Conflict "Teams are fixed once jury members have been added.")

            let! teams = teams |> List.traverseResultM Validation.team
            do! Validation.knownIds "team" (details.Teams |> List.map _.Id) (teams |> List.choose _.Id)
            do! contests.SaveTeams(contestId, teams)
        }

    member _.SaveCriteria(contestId: int64, criteria: CriterionInput list) =
        taskResult {
            let! details = getOpen contestId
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

            do! contests.SaveCriteria(contestId, criteria)
        }

    member _.SetCurrentTeam(contestId: int64, teamId: int64 option) =
        taskResult {
            let! details = getOpen contestId

            match teamId with
            | Some id ->
                do!
                    details.Teams
                    |> List.exists (fun t -> t.Id = id)
                    |> Result.requireTrue (Invalid "Unknown team.")
            | None -> ()

            do! contests.SetCurrentTeam(contestId, teamId)
        }

    /// Ends (archives) the contest. Can't be undone.
    member _.End(contestId: int64) =
        taskResult {
            let! _ = getOpen contestId
            do! contests.End(contestId, clock.GetUtcNow())
        }

    /// Deletes the contest and everything in it. Its jurors' devices go back to the pairing screen.
    member _.Delete(contestId: int64) =
        taskResult {
            let! _ = getDetails contestId
            do! contests.Delete contestId
        }

    member _.RenameJuror(contestId: int64, jurorId: int64, name: string) =
        taskResult {
            let! details = getOpen contestId
            let! _ = getJurorOf details jurorId
            let! name = Validation.jurorName name
            do! jurors.Rename(jurorId, name)
        }

    member _.RemoveJuror(contestId: int64, jurorId: int64) =
        taskResult {
            let! details = getOpen contestId
            let! _ = getJurorOf details jurorId
            do! jurors.Delete jurorId
        }

    member _.Results(contestId: int64) =
        taskResult {
            let! details = getDetails contestId
            let! contestVotes = votes.ForContest contestId
            let results = Scoring.calculate details.Teams details.Criteria details.Jurors contestVotes
            return details, contestVotes, results
        }

    /// Slides from last rank to first. Only for ended contests.
    member _.Presentation(contestId: int64) =
        taskResult {
            let! details = getDetails contestId

            do!
                not details.Contest.IsOpen
                |> Result.requireTrue (Conflict "The presentation is only available once the contest has ended.")

            let! contestVotes = votes.ForContest contestId
            let results = Scoring.calculate details.Teams details.Criteria details.Jurors contestVotes

            let slides =
                results.Ranking
                |> List.rev
                |> List.map (fun t ->
                    { Rank = t.Rank
                      Team = t.Team
                      Total = t.Total
                      Percent = t.Percent })

            return details.Contest, results.MaxTotal, slides
        }
