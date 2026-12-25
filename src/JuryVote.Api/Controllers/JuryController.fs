namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open JuryVote.Core
open JuryVote.Api
open JuryVote.Api.Auth

/// The ballot of a jury device. A device becomes a juror by opening the QR code on the stage page (JoinController).
[<ApiController; Route("api/jury"); Authorize(Policy = Policies.Juror)>]
type JuryController(voting: VotingService) =
    inherit ApiController()

    member private this.JurorId = tryJurorId this.User |> Option.get

    [<HttpGet("ballot")>]
    member this.Ballot() =
        task {
            let! result = voting.Ballot this.JurorId
            return this.Respond(result, Dtos.ballot >> box)
        }

    [<HttpPut("votes")>]
    member this.Vote([<FromBody>] request: Dtos.VoteRequest) =
        task {
            let! result = voting.Vote(this.JurorId, request.TeamId, request.CriterionId, request.Score)
            return this.RespondEmpty result
        }
