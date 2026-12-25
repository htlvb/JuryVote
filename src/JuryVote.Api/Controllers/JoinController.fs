namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Authentication
open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open Microsoft.AspNetCore.RateLimiting
open JuryVote.Core
open JuryVote.Api
open JuryVote.Api.Auth

/// Devices that scanned the QR code on a stage page: on a public stage they issue access codes, on a jury stage they
/// become jurors.
[<ApiController; Route("api/join")>]
type JoinController(joins: JoinService) =
    inherit ApiController()

    member private this.Cookie(scheme: string) =
        task {
            let! auth = this.HttpContext.AuthenticateAsync scheme
            return if auth.Succeeded then Some auth.Principal else None
        }

    /// Opens a scanned link (POST, so link previews and prefetching can't use it up) and sets the device's cookie.
    /// Returns what the device has become ("issuer" or "juror") and for which stage.
    [<HttpPost; AllowAnonymous; EnableRateLimiting(RateLimits.Redeem)>]
    member this.Join([<FromBody>] request: Dtos.JoinRequest) =
        task {
            let! issuer = this.Cookie Schemes.Issuer
            let! juror = this.Cookie Schemes.Juror

            let device =
                { IssuerStageId = issuer |> Option.bind tryIssuerStageId
                  JurorId = juror |> Option.bind tryJurorId }

            let joined (role: string) (stageId: int64) =
                this.Ok {| role = role; stageId = stageId |} :> IActionResult

            match! joins.Join(request.Token, device) with
            | Error e -> return this.Error e
            | Ok(AlreadyIssuer stageId) -> return joined "issuer" stageId
            | Ok(AlreadyJuror stageId) -> return joined "juror" stageId
            | Ok(IssuerJoined session) ->
                let properties = AuthenticationProperties(IsPersistent = true, ExpiresUtc = session.ExpiresAt)
                do! this.HttpContext.SignInAsync(Schemes.Issuer, issuerPrincipal session.StageId session.LinkId, properties)
                return joined "issuer" session.StageId
            | Ok(JurorJoined(stageId, jurorId)) ->
                do! this.HttpContext.SignInAsync(Schemes.Juror, jurorPrincipal jurorId, AuthenticationProperties(IsPersistent = true))
                return joined "juror" stageId
        }
