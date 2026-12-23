namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Authentication
open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open JuryVote.Api.Auth

/// Browser navigation endpoints for the admin sign-in through Keycloak.
[<Route("auth"); AllowAnonymous>]
type AuthController() =
    inherit ControllerBase()

    member private this.SafeReturnUrl(returnUrl: string) =
        if not (isNull returnUrl) && this.Url.IsLocalUrl returnUrl then returnUrl else "/admin"

    [<HttpGet("login")>]
    member this.Login([<FromQuery>] returnUrl: string) : IActionResult =
        this.Challenge(AuthenticationProperties(RedirectUri = this.SafeReturnUrl returnUrl), Schemes.Oidc)

    [<HttpGet("logout")>]
    member this.Logout() : IActionResult =
        this.SignOut(AuthenticationProperties(RedirectUri = "/admin"), Schemes.Admin, Schemes.Oidc)
