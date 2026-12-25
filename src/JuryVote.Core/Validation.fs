module JuryVote.Core.Validation

open System
open FsToolkit.ErrorHandling

let private trim (s: string) = if isNull s then "" else s.Trim()

let optionalText (field: string) (maxLength: int) (value: string) =
    let v = trim value

    if v.Length > maxLength then
        Error(Invalid $"{field} must be at most {maxLength} characters.")
    else
        Ok v

let requiredText (field: string) (maxLength: int) (value: string) =
    optionalText field maxLength value
    |> Result.bind (fun v -> if v = "" then Error(Invalid $"{field} must not be empty.") else Ok v)

let contestName = requiredText "Contest name" 200
let stageName = requiredText "Stage name" 100
let jurorName = requiredText "Name" 100

[<Literal>]
let MaxScoreOptions = 21

let team (t: TeamInput) =
    result {
        let! title = requiredText "Team title" 200 t.Title
        let! subtitle = optionalText "Team subtitle" 300 t.Subtitle
        return { t with Title = title; Subtitle = subtitle }
    }

let criterion (c: CriterionInput) =
    result {
        let! name = requiredText "Criterion name" 200 c.Name
        let! description = optionalText $"Description of '{name}'" 1000 c.Description

        do!
            (not (Double.IsNaN c.Weight) && c.Weight > 0.0 && c.Weight <= 100.0)
            |> Result.requireTrue (Invalid $"Weight of '{name}' must be greater than 0 and at most 100.")

        do! (c.MinScore >= 0) |> Result.requireTrue (Invalid $"Scores of '{name}' must not be negative.")

        do!
            (c.MaxScore > c.MinScore)
            |> Result.requireTrue (Invalid $"Max score of '{name}' must be greater than its min score.")

        do!
            (c.MaxScore - c.MinScore < MaxScoreOptions)
            |> Result.requireTrue (Invalid $"'{name}' may have at most {MaxScoreOptions} score options.")

        return
            { c with
                Name = name
                Description = description }
    }

let MaxVoteOptions = 10

let voteOption (o: VoteOptionInput) =
    result {
        let! name = requiredText "Option name" 50 o.Name
        do! (o.Points >= 1 && o.Points <= 100) |> Result.requireTrue (Invalid "Points must be between 1 and 100.")
        do! (o.Count >= 1 && o.Count <= 100) |> Result.requireTrue (Invalid "The number of teams per option must be between 1 and 100.")
        return { o with Name = name }
    }

let voteOptions (options: VoteOptionInput list) =
    result {
        do!
            (options.Length <= MaxVoteOptions)
            |> Result.requireTrue (Invalid $"A stage can have at most {MaxVoteOptions} vote options.")

        return! options |> List.traverseResultM voteOption
    }

/// The options a new public stage starts with.
let defaultVoteOptions: VoteOptionInput list =
    [ { Id = None; Name = "Favorit"; Points = 1; Count = 3 }
      { Id = None; Name = "Topfavorit"; Points = 2; Count = 1 } ]

let advancement (a: Advancement) =
    match a with
    | AllTeams -> Ok a
    | TopN n when n >= 1 -> Ok a
    | TopN _ -> Error(Invalid "The number of advancing teams must be at least 1.")
    | MinPoints p when not (Double.IsNaN p) && p >= 0.0 -> Ok a
    | MinPoints _ -> Error(Invalid "The minimum points must not be negative.")
    | MinPercent p when not (Double.IsNaN p) && p >= 0.0 && p <= 100.0 -> Ok a
    | MinPercent _ -> Error(Invalid "The minimum percentage must be between 0 and 100.")

let stage (s: StageInput) =
    result {
        let! name = stageName s.Name
        let! advancement = advancement s.Advancement
        let! criteria = s.Criteria |> List.traverseResultM criterion
        let! options = voteOptions s.Options

        let options =
            if s.Kind = Public && options.IsEmpty then defaultVoteOptions else options

        return
            { s with
                Name = name
                Advancement = advancement
                Criteria = criteria |> List.map (fun c -> { c with Id = None })
                Options = options |> List.map (fun o -> { o with Id = None }) }
    }

/// Weights must not be negative and must add up to 100 %.
let weights (ws: float list) =
    if ws |> List.exists (fun w -> Double.IsNaN w || w < 0.0) then
        Error(Invalid "Weights must not be negative.")
    elif not ws.IsEmpty && abs (List.sum ws - 100.0) > 0.01 then
        Error(Invalid "The weights must add up to 100 %.")
    else
        Ok()

/// All ids must exist in the contest and appear only once.
let knownIds (kind: string) (existing: int64 list) (ids: int64 list) =
    let existing = set existing

    if ids |> List.exists (existing.Contains >> not) then
        Error(Invalid $"Unknown {kind}.")
    elif (List.distinct ids).Length <> ids.Length then
        Error(Invalid $"Duplicate {kind}.")
    else
        Ok()
