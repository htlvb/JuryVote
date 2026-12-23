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
            let! result =
                contests.Create(request.Name, Dtos.criterionInputs request.Criteria, Dtos.teamInputs request.Teams)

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

    [<HttpPut("{id:long}/criteria")>]
    member this.SaveCriteria(id: int64, [<FromBody>] request: Dtos.CriteriaRequest) =
        task {
            let! result = contests.SaveCriteria(id, Dtos.criterionInputs request.Criteria)
            return this.RespondEmpty result
        }

    [<HttpPut("{id:long}/current-team")>]
    member this.SetCurrentTeam(id: int64, [<FromBody>] request: Dtos.CurrentTeamRequest) =
        task {
            let! result = contests.SetCurrentTeam(id, request.TeamId)
            return this.RespondEmpty result
        }

    [<HttpPost("{id:long}/end")>]
    member this.End(id: int64) =
        task {
            let! result = contests.End id
            return this.RespondEmpty result
        }

    [<HttpDelete("{id:long}")>]
    member this.Delete(id: int64) =
        task {
            let! result = contests.Delete id
            return this.RespondEmpty result
        }

    [<HttpPut("{id:long}/jurors/{jurorId:long}/name")>]
    member this.RenameJuror(id: int64, jurorId: int64, [<FromBody>] request: Dtos.NameRequest) =
        task {
            let! result = contests.RenameJuror(id, jurorId, request.Name)
            return this.RespondEmpty result
        }

    [<HttpDelete("{id:long}/jurors/{jurorId:long}")>]
    member this.RemoveJuror(id: int64, jurorId: int64) =
        task {
            let! result = contests.RemoveJuror(id, jurorId)
            return this.RespondEmpty result
        }

    [<HttpGet("{id:long}/results")>]
    member this.Results(id: int64) =
        task {
            let! result = contests.Results id
            return this.Respond(result, Dtos.results >> box)
        }

    [<HttpGet("{id:long}/presentation")>]
    member this.Presentation(id: int64) =
        task {
            let! result = contests.Presentation id
            return this.Respond(result, Dtos.presentation >> box)
        }
