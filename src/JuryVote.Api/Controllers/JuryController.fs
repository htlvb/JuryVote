namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Authentication
open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open Microsoft.AspNetCore.RateLimiting
open JuryVote.Core
open JuryVote.Api
open JuryVote.Api.Auth

[<ApiController; Route("api/jury")>]
type JuryController(pairing: PairingService, voting: VotingService) =
    inherit ApiController()

    member private this.DeviceId() =
        task {
            let! auth = this.HttpContext.AuthenticateAsync Schemes.Juror

            return
                if auth.Succeeded then
                    auth.Principal.FindFirst ClaimNames.Device |> Option.ofObj |> Option.map _.Value
                else
                    None
        }

    member private this.SignIn(deviceId: string, jurorId: int64 option) =
        this.HttpContext.SignInAsync(Schemes.Juror, jurorPrincipal deviceId jurorId)

    member private this.JurorId = tryJurorId this.User |> Option.get

    /// Creates a new pairing code for this device (and the device cookie if needed).
    /// Any earlier code and any juror session of this device end.
    [<HttpPost("pairing"); AllowAnonymous; EnableRateLimiting(RateLimits.Pairing)>]
    member this.StartPairing() =
        task {
            let! existing = this.DeviceId()
            let deviceId = existing |> Option.defaultWith pairing.NewDeviceId
            let! code = pairing.Start deviceId
            do! this.SignIn(deviceId, None)
            return this.Ok {| code = code |} :> IActionResult
        }

    /// Polled by the device while it shows its code. On "paired" the juror cookie has been issued.
    [<HttpGet("pairing"); AllowAnonymous>]
    member this.PairingStatus() =
        task {
            match! this.DeviceId() with
            | None -> return this.Ok {| status = "none" |} :> IActionResult
            | Some deviceId ->
                match! pairing.Poll deviceId with
                | Paired jurorId ->
                    do! this.SignIn(deviceId, Some jurorId)
                    return this.Ok {| status = "paired" |} :> IActionResult
                | Pending code -> return this.Ok {| status = "pending"; code = code |} :> IActionResult
                | NoPairing -> return this.Ok {| status = "none" |} :> IActionResult
        }

    [<HttpGet("ballot"); Authorize(Policy = Policies.Juror)>]
    member this.Ballot() =
        task {
            let! result = voting.Ballot this.JurorId
            return this.Respond(result, Dtos.ballot >> box)
        }

    [<HttpPut("votes"); Authorize(Policy = Policies.Juror)>]
    member this.Vote([<FromBody>] request: Dtos.VoteRequest) =
        task {
            let! result = voting.Vote(this.JurorId, request.TeamId, request.CriterionId, request.Score)
            return this.RespondEmpty result
        }
