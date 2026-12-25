module JuryVote.Core.Validation

open System
open FsToolkit.ErrorHandling

let private trim (s: string) = if isNull s then "" else s.Trim()

let optionalText (field: string) (maxLength: int) (value: string) =
    let v = trim value

    if v.Length > maxLength then
        Error(Invalid $"{field}: höchstens {maxLength} Zeichen.")
    else
        Ok v

let requiredText (field: string) (maxLength: int) (value: string) =
    optionalText field maxLength value
    |> Result.bind (fun v -> if v = "" then Error(Invalid $"{field} darf nicht leer sein.") else Ok v)

let contestName = requiredText "Name des Wettbewerbs" 200
let stageName = requiredText "Name der Phase" 100
let jurorName = requiredText "Name" 100

[<Literal>]
let MaxScoreOptions = 21

let team (t: TeamInput) =
    result {
        let! title = requiredText "Teamname" 200 t.Title
        let! subtitle = optionalText "Untertitel des Teams" 300 t.Subtitle
        return { t with Title = title; Subtitle = subtitle }
    }

let criterion (c: CriterionInput) =
    result {
        let! name = requiredText "Name des Kriteriums" 200 c.Name
        let! description = optionalText $"Beschreibung von „{name}“" 1000 c.Description

        do!
            (not (Double.IsNaN c.Weight) && c.Weight > 0.0 && c.Weight <= 100.0)
            |> Result.requireTrue (Invalid $"Die Gewichtung von „{name}“ muss größer als 0 und höchstens 100 sein.")

        do! (c.MinScore >= 0) |> Result.requireTrue (Invalid $"Die Punkte von „{name}“ dürfen nicht negativ sein.")

        do!
            (c.MaxScore > c.MinScore)
            |> Result.requireTrue (Invalid $"Die Höchstpunktzahl von „{name}“ muss größer als die Mindestpunktzahl sein.")

        do!
            (c.MaxScore - c.MinScore < MaxScoreOptions)
            |> Result.requireTrue (Invalid $"„{name}“ darf höchstens {MaxScoreOptions} Punktestufen haben.")

        return
            { c with
                Name = name
                Description = description }
    }

let MaxVoteOptions = 10

let voteOption (o: VoteOptionInput) =
    result {
        let! name = requiredText "Name der Stimmoption" 50 o.Name
        do! (o.Points >= 1 && o.Points <= 100) |> Result.requireTrue (Invalid "Die Punkte müssen zwischen 1 und 100 liegen.")
        do! (o.Count >= 1 && o.Count <= 100) |> Result.requireTrue (Invalid "Die Anzahl der Teams pro Stimmoption muss zwischen 1 und 100 liegen.")
        return { o with Name = name }
    }

let voteOptions (options: VoteOptionInput list) =
    result {
        do!
            (options.Length <= MaxVoteOptions)
            |> Result.requireTrue (Invalid $"Eine Phase kann höchstens {MaxVoteOptions} Stimmoptionen haben.")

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
    | TopN _ -> Error(Invalid "Es muss mindestens 1 Team weiterkommen.")
    | MinPoints p when not (Double.IsNaN p) && p >= 0.0 -> Ok a
    | MinPoints _ -> Error(Invalid "Die Mindestpunktzahl darf nicht negativ sein.")
    | MinPercent p when not (Double.IsNaN p) && p >= 0.0 && p <= 100.0 -> Ok a
    | MinPercent _ -> Error(Invalid "Der Mindestprozentsatz muss zwischen 0 und 100 liegen.")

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
        Error(Invalid "Gewichtungen dürfen nicht negativ sein.")
    elif not ws.IsEmpty && abs (List.sum ws - 100.0) > 0.01 then
        Error(Invalid "Die Gewichtungen müssen zusammen 100 % ergeben.")
    else
        Ok()

/// All ids must exist in the contest and appear only once.
let knownIds (kind: string) (existing: int64 list) (ids: int64 list) =
    let existing = set existing

    if ids |> List.exists (existing.Contains >> not) then
        Error(Invalid $"Unbekannte ID ({kind}).")
    elif (List.distinct ids).Length <> ids.Length then
        Error(Invalid $"Doppelte ID ({kind}).")
    else
        Ok()
