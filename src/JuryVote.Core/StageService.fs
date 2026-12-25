namespace JuryVote.Core

open System
open FsToolkit.ErrorHandling

type PresentationSlide =
    { Rank: int
      Team: Team
      Points: float
      Percent: float
      /// The team goes on to the next stage (always false for the last stage).
      Advances: bool }

/// Results of a stage: its own scores, the (possibly combined) ranking and who advances.
type StageResults =
    { Details: StageDetails
      Votes: Vote list
      Scores: Scoring.Results
      /// Best first.
      Standings: Scoring.Standing list
      /// Teams that go on (open stage: if it closed now; closed stage: the next stage's teams). Empty for the last stage.
      Advancing: Set<int64>
      /// Advancing teams that only advance because they are tied at the cut-off.
      Tied: Set<int64>
      /// Public stage: voters who gave at least one vote.
      VotersVoted: int }

/// Admin use cases around one stage: criteria, now pitching, jurors, closing, results.
type StageService
    (stages: IStageStore, jurors: IJurorStore, votes: IVoteStore, publicVotes: IPublicVoteStore, clock: TimeProvider) =

    let getDetails stageId =
        taskResult {
            let! details = stages.Get stageId
            return! details |> Result.requireSome (NotFound "Stage not found.")
        }

    let getOpen stageId =
        taskResult {
            let! details = getDetails stageId
            do! details.Stage.IsCurrent |> Result.requireTrue (Conflict "The stage isn't open.")
            return details
        }

    let getJurorOf (details: StageDetails) jurorId =
        details.Jurors
        |> List.tryFind (fun j -> j.Id = jurorId)
        |> Result.requireSome (NotFound "Jury member not found.")

    /// Votes (jury) and the stage's own scores; public stages also return how many voters voted.
    let calculateWith (details: StageDetails) =
        task {
            match details.Stage.Kind with
            | Jury ->
                let! stageVotes = votes.ForStage details.Stage.Id
                return stageVotes, Scoring.calculate details.Teams details.Criteria details.Jurors stageVotes, 0
            | Public ->
                let! stageVotes = publicVotes.ForStage details.Stage.Id
                let voted = stageVotes |> List.map _.VoterId |> List.distinct |> List.length
                return [], Scoring.calculatePublic details.Teams details.Options stageVotes, voted
        }

    let calculate (details: StageDetails) =
        task {
            let! stageVotes, scores, _ = calculateWith details
            return stageVotes, scores
        }

    /// Own scores plus the ranking that combines the weighted earlier stages.
    let evaluate (details: StageDetails) =
        task {
            let! stageVotes, scores, votersVoted = calculateWith details
            let parts = ResizeArray()

            for w in details.EffectiveWeights do
                if w.SourceStageId = details.Stage.Id then
                    parts.Add(w.SourceStageId, w.Weight, scores.Ranking |> List.map (fun t -> t.Team.Id, t.Percent) |> Map.ofList)
                else
                    match! stages.Get w.SourceStageId with
                    | Some earlier ->
                        let! _, earlierScores = calculate earlier

                        parts.Add(
                            w.SourceStageId,
                            w.Weight,
                            earlierScores.Ranking |> List.map (fun t -> t.Team.Id, t.Percent) |> Map.ofList
                        )
                    | None -> ()

            let standings = Scoring.standings scores.Ranking (List.ofSeq parts)

            let advancing, tied =
                if details.IsLast then
                    Set.empty, Set.empty
                elif details.Stage.Status = Closed then
                    set details.NextTeamIds, Set.empty
                else
                    let rule = details.Stage.Advancement
                    Scoring.advancing rule standings |> List.map _.Id |> set, Scoring.tiedAtCutoff rule standings

            return
                { Details = details
                  Votes = stageVotes
                  Scores = scores
                  Standings = standings
                  Advancing = advancing
                  Tied = tied
                  VotersVoted = votersVoted }
        }

    /// The advancing teams are counted while the store holds the write lock (see IStageStore.Close), from a fresh
    /// read: a vote or juror that arrived after `details` was loaded still counts, and none can arrive later.
    let close (details: StageDetails) (at: DateTimeOffset) =
        let advancing () =
            task {
                match! stages.Get details.Stage.Id with
                | Some fresh when fresh.Stage.IsCurrent ->
                    let! results = evaluate fresh
                    return Scoring.advancing fresh.Stage.Advancement results.Standings |> List.map _.Id
                | _ -> return [] // already closed: the store won't close it again
            }

        stages.Close(details.Stage.Id, advancing, at)

    member _.Get(stageId: int64) = getDetails stageId

    member _.OpenJuryStages() = stages.CurrentStages Jury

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

    /// Vote options can be edited until the stage closes. Once it has voters, only names can change.
    member _.SaveOptions(stageId: int64, options: VoteOptionInput list) =
        taskResult {
            let! details = getDetails stageId
            do! (details.Stage.Status <> Closed) |> Result.requireTrue (Conflict "The stage is closed.")
            do! (details.Stage.Kind = Public) |> Result.requireTrue (Invalid "Only public stages have vote options.")
            let! options = Validation.voteOptions options
            do! (not options.IsEmpty) |> Result.requireTrue (Invalid "A public stage needs at least one vote option.")
            do! Validation.knownIds "vote option" (details.Options |> List.map _.Id) (options |> List.choose _.Id)

            if details.IsStructureLocked then
                let existing = details.Options |> List.map (fun o -> o.Id, o) |> Map.ofList

                let unchanged =
                    options.Length = existing.Count
                    && options
                       |> List.forall (fun o ->
                           match o.Id |> Option.bind existing.TryFind with
                           | Some old -> old.Points = o.Points && old.Count = o.Count
                           | None -> false)

                do!
                    unchanged
                    |> Result.requireTrue (
                        Conflict "Once voters have joined, options can't be added or removed and their points and counts can't change."
                    )

            do! stages.SaveOptions(stageId, options)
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
            do! close details (clock.GetUtcNow())
        }

    /// Closes the open stages whose closing time has come. Called periodically.
    member _.CloseDue() =
        task {
            let! due = stages.DueToClose(clock.GetUtcNow())

            for stageId in due do
                match! stages.Get stageId with
                // Recorded at the scheduled time, not when this periodic check happened to run.
                | Some details when details.Stage.IsCurrent ->
                    do! close details (details.Stage.ClosesAt |> Option.defaultWith clock.GetUtcNow)
                | _ -> ()

            return due.Length
        }

    /// Name, advancement rule and weights can change until the stage closes; the closing time only until it runs.
    member _.SaveSettings(stageId: int64, settings: StageSettings) =
        taskResult {
            let! details = getDetails stageId
            do! details.Contest.IsOpen |> Result.requireTrue (Conflict "The contest has ended.")
            do! (details.Stage.Status <> Closed) |> Result.requireTrue (Conflict "The stage is closed.")
            let! name = Validation.stageName settings.Name
            let! advancement = Validation.advancement settings.Advancement

            do!
                (settings.Kind = details.Stage.Kind || not details.IsStructureLocked)
                |> Result.requireTrue (Conflict "The kind of stage can't change once it has participants.")

            match details.Stage.Status, settings.ClosesAt with
            | Running, closesAt ->
                do!
                    (closesAt = details.Stage.ClosesAt)
                    |> Result.requireTrue (Conflict "The closing time can't change once jury members have joined.")
            | _, Some at ->
                do! (at > clock.GetUtcNow()) |> Result.requireTrue (Invalid "The closing time must be in the future.")
            | _, None -> ()

            let allowed = details.Stage.Id :: (details.EarlierStages |> List.map _.Id) |> set
            do! Validation.weights (settings.Weights |> List.map _.Weight)

            do!
                settings.Weights
                |> List.forall (fun w -> allowed.Contains w.SourceStageId)
                |> Result.requireTrue (Invalid "A stage can only count itself and earlier stages.")

            do! Validation.knownIds "stage" (List.ofSeq allowed) (settings.Weights |> List.map _.SourceStageId)

            // Only the stage itself at 100 % is the default: stored as no weights.
            let weights =
                match settings.Weights |> List.filter (fun w -> w.Weight > 0.0) with
                | [ w ] when w.SourceStageId = stageId -> []
                | ws -> ws

            do!
                stages.SaveSettings(
                    stageId,
                    { Name = name
                      Kind = settings.Kind
                      PublicResults = settings.PublicResults
                      ClosesAt = settings.ClosesAt
                      Advancement = advancement
                      Weights = weights }
                )

            // A stage that becomes public starts with the default options.
            if settings.Kind = Public && details.Options.IsEmpty then
                do! stages.SaveOptions(stageId, Validation.defaultVoteOptions)
        }

    /// Changes the teams of an opened later stage (e.g. a wildcard from the previous stage, or a team that withdrew)
    /// until the stage's first juror joins. The first stage's teams are the contest's teams.
    member _.SaveTeams(stageId: int64, teamIds: int64 list) =
        taskResult {
            let! details = getOpen stageId
            do! (details.Stage.Position > 1) |> Result.requireTrue (Conflict "The first stage has all teams of the contest.")

            do!
                not details.IsStructureLocked
                |> Result.requireTrue (Conflict "Teams are fixed once jury members have been added.")

            do! (not teamIds.IsEmpty) |> Result.requireTrue (Invalid "A stage needs at least one team.")
            do! Validation.knownIds "team" (details.PreviousTeams |> List.map _.Id) teamIds
            do! stages.SaveTeams(stageId, teamIds)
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
            let! results = evaluate details
            return results
        }

    /// Slides from last rank to first. Only for closed stages.
    member _.Presentation(stageId: int64) =
        taskResult {
            let! details = getDetails stageId

            do!
                (details.Stage.Status = Closed)
                |> Result.requireTrue (Conflict "The presentation is only available once the stage has closed.")

            let! results = evaluate details

            let slides =
                results.Standings
                |> List.rev
                |> List.map (fun s ->
                    { Rank = s.Rank
                      Team = s.Team
                      Points = s.Points
                      Percent = s.Percent
                      Advances = results.Advancing.Contains s.Team.Id })

            return details, results.Scores.MaxTotal, slides
        }
