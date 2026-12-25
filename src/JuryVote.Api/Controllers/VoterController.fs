namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Authentication
open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open Microsoft.AspNetCore.RateLimiting
open JuryVote.Core
open JuryVote.Api
open JuryVote.Api.Auth

/// Public voting for visitors. Messages are English; the visitor UI shows German texts by status code.
[<ApiController; Route("api/public")>]
type VoterController(publicVoting: PublicVotingService) =
    inherit ApiController()

    member private this.VoterId = tryVoterId this.User |> Option.get

    /// Redeems a scanned code (POST, so link previews and prefetching can't use it up) and sets the voter cookie.
    /// A visitor who already votes in the code's stage keeps their cookie and the code stays unused.
    [<HttpPost("redeem"); AllowAnonymous; EnableRateLimiting(RateLimits.Redeem)>]
    member this.Redeem([<FromBody>] request: Dtos.RedeemCodeRequest) =
        task {
            let! auth = this.HttpContext.AuthenticateAsync Schemes.Voter
            let existing = if auth.Succeeded then tryVoterId auth.Principal else None

            match! publicVoting.Redeem(request.Code, existing) with
            | Error e -> return this.Error e
            | Ok session ->
                let properties = AuthenticationProperties(IsPersistent = true, ExpiresUtc = session.ExpiresAt)
                do! this.HttpContext.SignInAsync(Schemes.Voter, voterPrincipal session.VoterId, properties)
                return this.NoContent() :> IActionResult
        }

    /// 409 once the stage has closed: then ask for the result.
    [<HttpGet("ballot"); Authorize(Policy = Policies.Voter)>]
    member this.Ballot() =
        task {
            let! result = publicVoting.Ballot this.VoterId
            return this.Respond(result, Dtos.voterBallot >> box)
        }

    /// Gives a team an option (optionId) or removes the vote for it (optionId null).
    [<HttpPut("votes"); Authorize(Policy = Policies.Voter)>]
    member this.Vote([<FromBody>] request: Dtos.PublicVoteRequest) =
        task {
            let! result = publicVoting.Vote(this.VoterId, request.TeamId, request.OptionId)
            return this.RespondEmpty result
        }

    /// After closing: the ranking if the stage's result is public; 409 while voting is still open.
    [<HttpGet("result"); Authorize(Policy = Policies.Voter)>]
    member this.Result() =
        task {
            let! result = publicVoting.Result this.VoterId
            return this.Respond(result, Dtos.voterResult >> box)
        }
