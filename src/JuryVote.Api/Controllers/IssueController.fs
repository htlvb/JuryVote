namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open JuryVote.Core
open JuryVote.Api
open JuryVote.Api.Auth

/// Issuing public voting access codes. Issuers see only the names of the stages they can issue codes for.
[<ApiController; Route("api/issue"); Authorize(Policy = Policies.Issuer)>]
type IssueController(publicVoting: PublicVotingService) =
    inherit ApiController()

    member private this.IssuerName =
        [ ClaimNames.Name; "name"; "email"; "sub" ]
        |> List.tryPick (fun t -> this.User.FindFirst t |> Option.ofObj)
        |> Option.map _.Value
        |> Option.defaultValue "issuer"

    /// Public stages that are open for voting.
    [<HttpGet("stages")>]
    member this.Stages() =
        task {
            let! stages = publicVoting.IssuableStages()
            return this.Ok(stages |> List.map Dtos.issueStage) :> IActionResult
        }

    [<HttpGet("stages/{id:long}")>]
    member this.Stage(id: int64) =
        task {
            let! result = publicVoting.Stage id
            return this.Respond(result, Dtos.issueStage >> box)
        }

    /// The codes of one issuing screen (a random id per browser tab), one per tile. Polled every 2 s:
    /// redeemed codes are replaced, codes of tiles the screen no longer shows expire.
    [<HttpPut("stages/{id:long}/screens/{screenId}")>]
    member this.Screen(id: int64, screenId: string, [<FromBody>] request: Dtos.IssueScreenRequest) =
        task {
            let! result = publicVoting.Issue(id, screenId, request.Slots, this.IssuerName)
            return this.Respond(result, Dtos.issueScreen >> box)
        }
