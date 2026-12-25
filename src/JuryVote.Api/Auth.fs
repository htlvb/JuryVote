module JuryVote.Api.Auth

open System.Security.Claims
open System.Text.Json
open System.Threading.Tasks
open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.WebUtilities
open JuryVote.Core

module Schemes =
    /// Cookie for admins, issued after a Keycloak sign-in.
    [<Literal>]
    let Admin = "AdminCookie"

    [<Literal>]
    let Oidc = "Keycloak"

    /// Cookie for jury devices: always carries the device id, plus the juror id once paired.
    [<Literal>]
    let Juror = "JurorCookie"

    /// Cookie for public voters: carries the voter id; valid until the stage's closing time + 1 h (or 1 day).
    [<Literal>]
    let Voter = "VoterCookie"

module Policies =
    [<Literal>]
    let Admin = "Admin"

    /// Keycloak users who issue public voting access codes (they don't need the admin role).
    [<Literal>]
    let Issuer = "Issuer"

    [<Literal>]
    let Juror = "Juror"

    [<Literal>]
    let Voter = "Voter"

module RateLimits =
    /// Requesting pairing codes: anonymous and creates rows, so it is limited per IP address.
    [<Literal>]
    let Pairing = "pairing"

    /// Redeeming public voting codes: anonymous and creates voters, limited per IP address.
    [<Literal>]
    let Redeem = "redeem"

module ClaimNames =
    [<Literal>]
    let Device = "juryvote:device"

    [<Literal>]
    let JurorId = "juryvote:juror"

    [<Literal>]
    let VoterId = "juryvote:voter"

    [<Literal>]
    let Role = "roles"

    [<Literal>]
    let Name = "preferred_username"

let jurorPrincipal (deviceId: string) (jurorId: int64 option) =
    let claims =
        [ yield Claim(ClaimNames.Device, deviceId)
          match jurorId with
          | Some id -> yield Claim(ClaimNames.JurorId, string id)
          | None -> () ]

    ClaimsPrincipal(ClaimsIdentity(claims, Schemes.Juror))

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

/// The juror is paired and their contest is still open. Checked against the database on every request,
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
