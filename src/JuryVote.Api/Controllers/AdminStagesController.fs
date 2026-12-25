namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open JuryVote.Core
open JuryVote.Api
open JuryVote.Api.Auth

[<ApiController; Route("api/admin/stages"); Authorize(Policy = Policies.Admin)>]
type AdminStagesController(stages: StageService, joins: JoinService) =
    inherit ApiController()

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
            let! result = stages.SaveSettings(id, Dtos.stageSettings request)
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

    /// The one-time link for the stage's QR code (created if needed) and how many devices joined in the last day.
    /// Polled while the QR code is shown; after a device used the link, the next call returns a new one.
    [<HttpPut("{id:long}/join-link")>]
    member this.JoinLink(id: int64) =
        task {
            let! result = joins.Link id
            return this.Respond(result, Dtos.joinLink >> box)
        }

    /// The QR code was hidden: its link stops working. Devices that already joined stay.
    [<HttpDelete("{id:long}/join-link")>]
    member this.HideJoinLink(id: int64) =
        task {
            do! joins.HideLink id
            return this.NoContent() :> IActionResult
        }
