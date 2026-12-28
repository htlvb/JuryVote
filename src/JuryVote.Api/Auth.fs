module JuryVote.Api.Auth

open System.Security.Claims
open System.Text.Json
open System.Threading.Tasks
open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.WebUtilities
open JuryVote.Core

module Schemes =
    /// Bearer scheme: Keycloak access tokens sent as `Authorization: Bearer` (admin UI, MCP server, CI).
    /// The only scheme for admin routes; the browser obtains its token via keycloak-js (PKCE).
    [<Literal>]
    let Bearer = "KeycloakBearer"

    /// Cookie for jury devices: carries the juror id; valid for one day.
    [<Literal>]
    let Juror = "JurorCookie"

    /// Cookie for public voters: carries the voter id; valid until the stage's closing time + 1 h (or 1 day).
    [<Literal>]
    let Voter = "VoterCookie"

    /// Cookie for devices that issue public voting codes: carries the stage; valid for one day.
    [<Literal>]
    let Issuer = "IssuerCookie"

module Policies =
    [<Literal>]
    let Admin = "Admin"

    /// Admins, and devices that scanned the issuer QR code of a stage. Which stage a device may issue codes for is
    /// checked by the controller (IssueController.CanIssue).
    [<Literal>]
    let Issuer = "Issuer"

    [<Literal>]
    let Juror = "Juror"

    [<Literal>]
    let Voter = "Voter"

module RateLimits =
    /// Redeeming public voting codes and join links: anonymous and creates rows, limited per IP address.
    [<Literal>]
    let Redeem = "redeem"

module ClaimNames =
    [<Literal>]
    let JurorId = "juryvote:juror"

    [<Literal>]
    let VoterId = "juryvote:voter"

    [<Literal>]
    let IssuerStage = "juryvote:issuer-stage"

    /// The issuer link the device opened: names the device in access_code.issued_by.
    [<Literal>]
    let IssuerLink = "juryvote:issuer-link"

    [<Literal>]
    let Role = "roles"

    [<Literal>]
    let Name = "preferred_username"

let jurorPrincipal (jurorId: int64) =
    ClaimsPrincipal(ClaimsIdentity([ Claim(ClaimNames.JurorId, string jurorId) ], Schemes.Juror))

let tryJurorId (user: ClaimsPrincipal) =
    match user.FindFirst ClaimNames.JurorId with
    | null -> None
    | claim ->
        match System.Int64.TryParse claim.Value with
        | true, id -> Some id
        | _ -> None

let voterPrincipal (voterId: int64) =
    ClaimsPrincipal(ClaimsIdentity([ Claim(ClaimNames.VoterId, string voterId) ], Schemes.Voter))

let tryVoterId (user: ClaimsPrincipal) =
    match user.FindFirst ClaimNames.VoterId with
    | null -> None
    | claim ->
        match System.Int64.TryParse claim.Value with
        | true, id -> Some id
        | _ -> None

let issuerPrincipal (stageId: int64) (linkId: int64) =
    ClaimsPrincipal(
        ClaimsIdentity([ Claim(ClaimNames.IssuerStage, string stageId); Claim(ClaimNames.IssuerLink, string linkId) ], Schemes.Issuer)
    )

let private int64Claim (name: string) (user: ClaimsPrincipal) =
    match user.FindFirst name with
    | null -> None
    | claim ->
        match System.Int64.TryParse claim.Value with
        | true, id -> Some id
        | _ -> None

let tryIssuerStageId (user: ClaimsPrincipal) = int64Claim ClaimNames.IssuerStage user

let tryIssuerLinkId (user: ClaimsPrincipal) = int64Claim ClaimNames.IssuerLink user

/// The device is a juror and their stage is still open. Checked against the database on every request,
/// so ending a contest or removing a juror takes effect immediately.
type ActiveJurorRequirement() =
    interface IAuthorizationRequirement

type ActiveJurorHandler(sessions: IJurorSessionCheck) =
    inherit AuthorizationHandler<ActiveJurorRequirement>()

    override _.HandleRequirementAsync(context, requirement) =
        task {
            match tryJurorId context.User with
            | Some jurorId ->
                let! active = sessions.IsActive jurorId

                if active then
                    context.Succeed requirement
            | None -> ()
        }
        :> Task

/// Keycloak puts roles into the access token (realm_access.roles and resource_access.<client>.roles),
/// not into the ID token. The token comes straight from the token endpoint, so it isn't validated again.
let keycloakRoles (clientId: string) (accessToken: string) : string list =
    let parts = if isNull accessToken then [||] else accessToken.Split '.'

    if parts.Length < 2 then
        []
    else
        use doc = JsonDocument.Parse(WebEncoders.Base64UrlDecode parts[1])

        let rolesOf (element: JsonElement) =
            match element.TryGetProperty "roles" with
            | true, roles when roles.ValueKind = JsonValueKind.Array ->
                [ for r in roles.EnumerateArray() do
                      if r.ValueKind = JsonValueKind.String then
                          r.GetString() ]
            | _ -> []

        let realmRoles =
            match doc.RootElement.TryGetProperty "realm_access" with
            | true, realm -> rolesOf realm
            | _ -> []

        let clientRoles =
            match doc.RootElement.TryGetProperty "resource_access" with
            | true, resources ->
                match resources.TryGetProperty clientId with
                | true, client -> rolesOf client
                | _ -> []
            | _ -> []

        realmRoles @ clientRoles |> List.distinct
