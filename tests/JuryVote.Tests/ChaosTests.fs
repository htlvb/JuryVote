module JuryVote.Tests.ChaosTests

open Expecto
open Microsoft.AspNetCore.Http
open JuryVote.Api.Chaos

let private settings =
    { Enabled = true
      DelayRate = 0.5
      MinDelayMs = 100
      MaxDelayMs = 1100
      ErrorRate = 0.1
      AbortRate = 0.1
      LostResponseRate = 0.1
      ExcludedPaths = [ "/api/admin/me" ] }

/// Returns the given rolls in order.
let private rolls (values: float list) =
    let mutable rest = values

    fun () ->
        match rest with
        | x :: xs ->
            rest <- xs
            x
        | [] -> failwith "ran out of rolls"

[<Tests>]
let tests =
    testList
        "Chaos"
        [ test "passes requests whose rolls are above all rates" {
              Expect.equal (decide settings (rolls [ 0.9; 0.9 ])) { DelayMs = None; Outcome = Pass } "untouched"
          }

          test "delays within the configured range" {
              let plan = decide settings (rolls [ 0.1; 0.5; 0.9 ])
              Expect.equal plan { DelayMs = Some 600; Outcome = Pass } "delay = min + roll × (max − min)"
          }

          test "picks error, abort and lost response from consecutive bands" {
              Expect.equal (decide settings (rolls [ 0.9; 0.05; 0.2 ])).Outcome (Fail 500) "error band, first status"
              Expect.equal (decide settings (rolls [ 0.9; 0.05; 0.7 ])).Outcome (Fail 503) "error band, second status"
              Expect.equal (decide settings (rolls [ 0.9; 0.15 ])).Outcome Abort "abort band"
              Expect.equal (decide settings (rolls [ 0.9; 0.25 ])).Outcome LoseResponse "lost-response band"
          }

          test "applies only to enabled, non-excluded API paths" {
              Expect.isTrue (applies settings (PathString "/api/jury/ballot")) "API request"
              Expect.isFalse (applies settings (PathString "/auth/login")) "not an API request"
              Expect.isFalse (applies settings (PathString "/api/admin/me")) "excluded"
              Expect.isFalse (applies { settings with Enabled = false } (PathString "/api/jury/ballot")) "disabled"
          } ]
