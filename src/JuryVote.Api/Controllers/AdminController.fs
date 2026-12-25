namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open JuryVote.Api
open JuryVote.Api.Auth

[<ApiController; Route("api/admin"); Authorize(Policy = Policies.Admin)>]
type AdminController() =
    inherit ApiController()

    [<HttpGet("me")>]
    member this.Me() =
        task {
            let name =
                [ ClaimNames.Name; "name"; "email" ]
                |> List.tryPick (fun t -> this.User.FindFirst t |> Option.ofObj)
                |> Option.map _.Value
                |> Option.defaultValue "Admin"

            return this.Ok {| name = name |} :> IActionResult
        }
