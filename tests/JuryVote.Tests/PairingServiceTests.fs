module JuryVote.Tests.PairingServiceTests

open System
open Dapper
open Expecto
open JuryVote.Core
open JuryVote.Tests.TestDb

let private pairingRows (env: Env) =
    task {
        use! conn = env.Db.OpenAsync()
        let! codes = conn.QueryAsync<string> "SELECT code FROM pairing ORDER BY code;"
        return List.ofSeq codes
    }

[<Tests>]
let tests =
    testList
        "PairingService"
        [ testEnv "a device is pending until an admin redeems its code, then paired exactly once" (fun env ->
              task {
                  let! d = createContest env
                  let! code = env.Pairing.Start "dev-1"
                  let! state = env.Pairing.Poll "dev-1"
                  Expect.equal state (Pending code) "pending"

                  let! redeemed = env.Pairing.Redeem(code, d.Stage.Id, "Ann")
                  let jurorId = expectOk redeemed
                  let! state = env.Pairing.Poll "dev-1"
                  Expect.equal state (Paired jurorId) "paired"
                  let! state = env.Pairing.Poll "dev-1"
                  Expect.equal state NoPairing "consumed"

                  let! details = reload env d.Stage.Id
                  Expect.equal (details.Jurors |> List.map _.Name) [ "Ann" ] "juror created"
              })

          testEnv "a code can be redeemed only once" (fun env ->
              task {
                  let! d = createContest env
                  let! code = env.Pairing.Start "dev-1"
                  let! _ = env.Pairing.Redeem(code, d.Stage.Id, "Ann")
                  let! again = env.Pairing.Redeem(code, d.Stage.Id, "Bob")
                  Expect.isTrue (expectError again |> isNotFound) "already used"
                  let! check = env.Pairing.Check code
                  Expect.isTrue (expectError check |> isNotFound) "no longer pending"
              })

          testEnv "a new code invalidates the previous one of the same device" (fun env ->
              task {
                  let! d = createContest env
                  let! oldCode = env.Pairing.Start "dev-1"
                  let! newCode = env.Pairing.Start "dev-1"
                  let! old = env.Pairing.Redeem(oldCode, d.Stage.Id, "Ann")
                  Expect.isTrue (expectError old |> isNotFound) "old code"
                  let! check = env.Pairing.Check newCode
                  expectOk check
              })

          testEnv "codes are matched case-insensitively and without separators" (fun env ->
              task {
                  let! d = createContest env
                  env.Codes.Enqueue "ABCD2345"
                  let! _ = env.Pairing.Start "dev-1"
                  let! check = env.Pairing.Check "abcd-2345"
                  expectOk check
                  let! redeemed = env.Pairing.Redeem(" abcd 2345 ", d.Stage.Id, "Ann")
                  expectOk redeemed |> ignore
              })

          testEnv "a colliding code is replaced by a new one" (fun env ->
              task {
                  env.Codes.Enqueue "AAAA2222"
                  env.Codes.Enqueue "AAAA2222"
                  env.Codes.Enqueue "BBBB3333"
                  let! first = env.Pairing.Start "dev-1"
                  let! second = env.Pairing.Start "dev-2"
                  Expect.equal (first, second) ("AAAA2222", "BBBB3333") "second device got the next code"
              })

          testEnv "a code expires after 24 hours" (fun env ->
              task {
                  let! d = createContest env
                  let! code = env.Pairing.Start "dev-1"
                  env.Clock.Advance(TimeSpan.FromHours 24.0 - TimeSpan.FromSeconds 1.0)
                  let! stillValid = env.Pairing.Check code
                  expectOk stillValid

                  env.Clock.Advance(TimeSpan.FromSeconds 1.0)
                  let! check = env.Pairing.Check code
                  Expect.isTrue (expectError check |> isNotFound) "expired for the admin"
                  let! redeem = env.Pairing.Redeem(code, d.Stage.Id, "Ann")
                  Expect.isTrue (expectError redeem |> isNotFound) "can't be redeemed"
                  let! state = env.Pairing.Poll "dev-1"
                  Expect.equal state NoPairing "the device asks for a new code"
              })

          testEnv "a redeemed code that the device never picked up expires, too" (fun env ->
              task {
                  let! d = createContest env
                  let! code = env.Pairing.Start "dev-1"
                  let! _ = env.Pairing.Redeem(code, d.Stage.Id, "Ann")
                  env.Clock.Advance(TimeSpan.FromHours 25.0)
                  let! state = env.Pairing.Poll "dev-1"
                  Expect.equal state NoPairing "too late to pick up"
              })

          testEnv "requesting a code deletes expired codes of all devices" (fun env ->
              task {
                  env.Codes.Enqueue "OLD22222"
                  env.Codes.Enqueue "RECENT33"
                  env.Codes.Enqueue "NEW44444"
                  let! _ = env.Pairing.Start "dev-old"
                  env.Clock.Advance(TimeSpan.FromHours 20.0)
                  let! _ = env.Pairing.Start "dev-recent"
                  env.Clock.Advance(TimeSpan.FromHours 5.0) // old: 25 h, recent: 5 h
                  let! before = pairingRows env
                  Expect.equal before [ "OLD22222"; "RECENT33" ] "nothing deleted without a new request"

                  let! _ = env.Pairing.Start "dev-new"
                  let! after = pairingRows env
                  Expect.equal after [ "NEW44444"; "RECENT33" ] "only the expired code is gone"
              })

          testEnv "jurors can only be added to open jury stages that have teams and criteria" (fun env ->
              task {
                  let! empty = createWith env [] []
                  let! code = env.Pairing.Start "dev-1"
                  let! noTeams = env.Pairing.Redeem(code, empty.Stage.Id, "Ann")
                  Expect.isTrue (expectError noTeams |> isConflict) "no teams or criteria"

                  let! twoStages = createWith env [ team "A" ] [ juryStage "One" pitchCriteria; juryStage "Two" pitchCriteria ]
                  let! contest = getContest env twoStages.Contest.Id
                  let! planned = env.Pairing.Redeem(code, contest.Stages[1].Stage.Id, "Ann")
                  Expect.isTrue (expectError planned |> isConflict) "not yet open"

                  let! d = createContest env
                  let! _ = env.Stages.Close d.Stage.Id
                  let! ended = env.Pairing.Redeem(code, d.Stage.Id, "Ann")
                  Expect.isTrue (expectError ended |> isConflict) "ended"

                  let! noName = env.Pairing.Redeem(code, d.Stage.Id, " ")
                  Expect.isTrue (expectError noName |> isInvalid) "name required"

                  let! check = env.Pairing.Check code
                  expectOk check
              }) ]
