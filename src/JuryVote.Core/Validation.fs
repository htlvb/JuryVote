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

/// All ids must exist in the contest and appear only once.
let knownIds (kind: string) (existing: int64 list) (ids: int64 list) =
    let existing = set existing

    if ids |> List.exists (existing.Contains >> not) then
        Error(Invalid $"Unknown {kind}.")
    elif (List.distinct ids).Length <> ids.Length then
        Error(Invalid $"Duplicate {kind}.")
    else
        Ok()
