namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open JuryVote.Core
open JuryVote.Api
open JuryVote.Api.Auth

[<ApiController; Route("api/admin/contests"); Authorize(Policy = Policies.Admin)>]
type AdminContestsController(contests: ContestService) =
    inherit ApiController()

    [<HttpGet>]
    member this.List() =
        task {
            let! all = contests.List()
            return this.Ok(all |> List.map Dtos.summary) :> IActionResult
        }

    [<HttpPost>]
    member this.Create([<FromBody>] request: Dtos.CreateContestRequest) =
        task {
            match Dtos.stageInputs request.Stages with
            | Error e -> return this.Error e
            | Ok stages ->
                let! result = contests.Create(request.Name, Dtos.teamInputs request.Teams, stages)
                return this.Respond(result, fun id -> box {| id = id |})
        }

    [<HttpGet("{id:long}")>]
    member this.Get(id: int64) =
        task {
            let! result = contests.Get id
            return this.Respond(result, Dtos.contest >> box)
        }

    [<HttpPost("{id:long}/duplicate")>]
    member this.Duplicate(id: int64) =
        task {
            let! result = contests.Duplicate id
            return this.Respond(result, fun newId -> box {| id = newId |})
        }

    [<HttpPut("{id:long}/name")>]
    member this.Rename(id: int64, [<FromBody>] request: Dtos.NameRequest) =
        task {
            let! result = contests.Rename(id, request.Name)
            return this.RespondEmpty result
        }

    [<HttpPut("{id:long}/teams")>]
    member this.SaveTeams(id: int64, [<FromBody>] request: Dtos.TeamsRequest) =
        task {
            let! result = contests.SaveTeams(id, Dtos.teamInputs request.Teams)
            return this.RespondEmpty result
        }

    /// Appends a stage (kind "jury" or "public").
    [<HttpPost("{id:long}/stages")>]
    member this.AddStage(id: int64, [<FromBody>] request: Dtos.AddStageRequest) =
        task {
            match Dtos.parseKind request.Kind with
            | Error e -> return this.Error e
            | Ok kind ->
                let! result = contests.AddStage(id, request.Name, kind)
                return this.Respond(result, fun stageId -> box {| id = stageId |})
        }

    [<HttpDelete("{id:long}/stages/{stageId:long}")>]
    member this.DeleteStage(id: int64, stageId: int64) =
        task {
            let! result = contests.DeleteStage(id, stageId)
            return this.RespondEmpty result
        }

    /// Moves a stage that hasn't opened one place up (offset -1) or down (+1).
    [<HttpPost("{id:long}/stages/{stageId:long}/move")>]
    member this.MoveStage(id: int64, stageId: int64, [<FromBody>] request: Dtos.MoveRequest) =
        task {
            let! result = contests.MoveStage(id, stageId, request.Offset)
            return this.RespondEmpty result
        }

    [<HttpDelete("{id:long}")>]
    member this.Delete(id: int64) =
        task {
            let! result = contests.Delete id
            return this.RespondEmpty result
        }
