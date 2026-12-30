module JuryVote.Tests.AuthTests

open System.Text
open Expecto
open Microsoft.AspNetCore.WebUtilities
open JuryVote.Api

let private jwt (payload: string) =
    let encode (s: string) = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes s)
    encode """{"alg":"RS256"}""" + "." + encode payload + ".signature"

[<Tests>]
let tests =
    testList
        "Auth"
        [ test "reads Keycloak realm and client roles from the access token" {
              let token =
                  jwt
                      """{"realm_access":{"roles":["contest-organizer","offline_access"]},
                          "resource_access":{"juryvote":{"roles":["editor"]},"other":{"roles":["x"]}}}"""

              Expect.equal
                  (Auth.keycloakRoles "juryvote" token)
                  [ "contest-organizer"; "offline_access"; "editor" ]
                  "realm roles and this client's roles"
          }

          test "a token without roles or a malformed token yields no roles" {
              Expect.isEmpty (Auth.keycloakRoles "juryvote" (jwt """{"sub":"1"}""")) "no roles"
              Expect.isEmpty (Auth.keycloakRoles "juryvote" "not-a-jwt") "malformed"
              Expect.isEmpty (Auth.keycloakRoles "juryvote" null) "missing"
          } ]
