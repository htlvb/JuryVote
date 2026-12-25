namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open JuryVote.Core
open JuryVote.Api
open JuryVote.Api.Auth

[<ApiController; Route("api/admin/stages"); Authorize(Policy = Policies.Admin)>]
type AdminStagesController(stages: StageService) =
    inherit ApiController()

    /// Open jury stages that devices can be paired with.
    [<HttpGet("pairing-targets")>]
    member this.PairingTargets() =
        task {
            let! open' = stages.OpenJuryStages()
            return this.Ok(open' |> List.map Dtos.pairingTarget) :> IActionResult
        }

    [<HttpGet("{id:long}")>]
    member this.Get(id: int64) =
        task {
            let! result = stages.Get id
            return this.Respond(result, Dtos.stage >> box)
        }

    [<HttpPut("{id:long}/criteria")>]
    member this.SaveCriteria(id: int64, [<FromBody>] request: Dtos.CriteriaRequest) =
        task {
            let! result = stages.SaveCriteria(id, Dtos.criterionInputs request.Criteria)
            return this.RespondEmpty result
        }

    [<HttpPut("{id:long}/settings")>]
    member this.SaveSettings(id: int64, [<FromBody>] request: Dtos.StageSettingsRequest) =
        task {
            match Dtos.stageSettings request with
            | Error e -> return this.Error e
            | Ok settings ->
                let! result = stages.SaveSettings(id, settings)
                return this.RespondEmpty result
        }

    /// Teams of an opened later stage, until its first juror joins.
    [<HttpPut("{id:long}/teams")>]
    member this.SaveTeams(id: int64, [<FromBody>] request: Dtos.StageTeamsRequest) =
        task {
            let teamIds = if isNull request.TeamIds then [] else List.ofArray request.TeamIds
            let! result = stages.SaveTeams(id, teamIds)
            return this.RespondEmpty result
        }

    [<HttpPut("{id:long}/options")>]
    member this.SaveOptions(id: int64, [<FromBody>] request: Dtos.OptionsRequest) =
        task {
            let! result = stages.SaveOptions(id, Dtos.voteOptionInputs request.Options)
            return this.RespondEmpty result
        }

    [<HttpPut("{id:long}/current-team")>]
    member this.SetCurrentTeam(id: int64, [<FromBody>] request: Dtos.CurrentTeamRequest) =
        task {
            let! result = stages.SetCurrentTeam(id, request.TeamId)
            return this.RespondEmpty result
        }

    /// Closes the stage: the next stage opens with the advancing teams, or the contest ends.
    [<HttpPost("{id:long}/close")>]
    member this.Close(id: int64) =
        task {
            let! result = stages.Close id
            return this.RespondEmpty result
        }

    [<HttpPut("{id:long}/jurors/{jurorId:long}/name")>]
    member this.RenameJuror(id: int64, jurorId: int64, [<FromBody>] request: Dtos.NameRequest) =
        task {
            let! result = stages.RenameJuror(id, jurorId, request.Name)
            return this.RespondEmpty result
        }

    [<HttpDelete("{id:long}/jurors/{jurorId:long}")>]
    member this.RemoveJuror(id: int64, jurorId: int64) =
        task {
            let! result = stages.RemoveJuror(id, jurorId)
            return this.RespondEmpty result
        }

    [<HttpGet("{id:long}/results")>]
    member this.Results(id: int64) =
        task {
            let! result = stages.Results id
            return this.Respond(result, Dtos.results >> box)
        }

    [<HttpGet("{id:long}/presentation")>]
    member this.Presentation(id: int64) =
        task {
            let! result = stages.Presentation id
            return this.Respond(result, Dtos.presentation >> box)
        }
