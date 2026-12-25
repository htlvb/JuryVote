namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open JuryVote.Core
open JuryVote.Api
open JuryVote.Api.Auth

/// Issuing public voting access codes: by admins, and by devices that scanned the issuer QR code on a stage page
/// (they may issue codes for that stage only).
[<ApiController; Route("api/issue"); Authorize(Policy = Policies.Issuer)>]
type IssueController(publicVoting: PublicVotingService, authorization: IAuthorizationService) =
    inherit ApiController()

    member private this.IsAdmin =
        task {
            let! admin = authorization.AuthorizeAsync(this.User, Policies.Admin)
            return admin.Succeeded
        }

    /// Admins issue codes for every stage, devices only for the stage of their cookie.
    member private this.CanIssue(stageId: int64) =
        task {
            let! admin = this.IsAdmin
            return admin || tryIssuerStageId this.User = Some stageId
        }

    member private this.NotThisStage() : IActionResult =
        this.StatusCode(403, {| error = "Dieses Gerät darf für diese Phase keine Codes ausgeben." |})

    member private this.IssuerName(isAdmin: bool) =
        if isAdmin then
            [ ClaimNames.Name; "name"; "email"; "sub" ]
            |> List.tryPick (fun t -> this.User.FindFirst t |> Option.ofObj)
            |> Option.map _.Value
            |> Option.defaultValue "admin"
        else
            match tryIssuerLinkId this.User with
            | Some linkId -> $"device {linkId}"
            | None -> "device"

    [<HttpGet("stages/{id:long}")>]
    member this.Stage(id: int64) =
        task {
            match! this.CanIssue id with
            | false -> return this.NotThisStage()
            | true ->
                let! admin = this.IsAdmin
                let! result = publicVoting.Stage id
                return this.Respond(result, Dtos.issueStage admin >> box)
        }

    /// The codes of one issuing screen (a random id per browser tab), one per tile. Polled every 2 s:
    /// redeemed codes are replaced, codes of tiles the screen no longer shows expire.
    [<HttpPut("stages/{id:long}/screens/{screenId}")>]
    member this.Screen(id: int64, screenId: string, [<FromBody>] request: Dtos.IssueScreenRequest) =
        task {
            match! this.CanIssue id with
            | false -> return this.NotThisStage()
            | true ->
                let! admin = this.IsAdmin
                let! result = publicVoting.Issue(id, screenId, request.Slots, this.IssuerName admin)
                return this.Respond(result, Dtos.issueScreen >> box)
        }
