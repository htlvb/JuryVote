namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open JuryVote.Core
open JuryVote.Api
open JuryVote.Api.Auth

[<ApiController; Route("api/admin"); Authorize(Policy = Policies.Admin)>]
type AdminController(pairing: PairingService, authorization: IAuthorizationService) =
    inherit ApiController()

    /// isIssuer: the admin may also issue public voting codes.
    [<HttpGet("me")>]
    member this.Me() =
        task {
            let name =
                [ ClaimNames.Name; "name"; "email" ]
                |> List.tryPick (fun t -> this.User.FindFirst t |> Option.ofObj)
                |> Option.map _.Value
                |> Option.defaultValue "Admin"

            let! issuer = authorization.AuthorizeAsync(this.User, Policies.Issuer)
            return this.Ok {| name = name; isIssuer = issuer.Succeeded |} :> IActionResult
        }

    /// 204 if the code is waiting to be redeemed, 404 otherwise.
    [<HttpGet("pairings/{code}")>]
    member this.CheckPairing(code: string) =
        task {
            let! result = pairing.Check code
            return this.RespondEmpty result
        }

    /// Creates a new juror in the stage and unlocks the device that shows the code.
    [<HttpPost("pairings/{code}")>]
    member this.RedeemPairing(code: string, [<FromBody>] request: Dtos.RedeemPairingRequest) =
        task {
            let! result = pairing.Redeem(code, request.StageId, request.Name)
            return this.Respond(result, fun jurorId -> box {| jurorId = jurorId |})
        }
