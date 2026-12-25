module JuryVote.Tests.JoinTests

open System
open Expecto
open JuryVote.Core
open JuryVote.Tests.TestDb

let private createPublic (env: Env) =
    createWith env [ team "A"; team "B" ] [ publicStage "Audience"; juryStage "Final" pitchCriteria ]

let private link (env: Env) (stageId: int64) =
    task {
        let! result = env.Joins.Link stageId
        return expectOk result
    }

/// A device without cookies.
let private newDevice = { IssuerStageId = None; JurorId = None }
let private issuerOf stageId = { newDevice with IssuerStageId = Some stageId }
let private jurorDevice jurorId = { newDevice with JurorId = Some jurorId }

let private issuerSession (join: Result<JoinResult, AppError>) =
    match expectOk join with
    | IssuerJoined s -> s
    | other -> failtest $"expected a new issuer, got {other}"

let private newJuror (join: Result<JoinResult, AppError>) =
    match expectOk join with
    | JurorJoined(_, jurorId) -> jurorId
    | other -> failtest $"expected a new juror, got {other}"

let private jurorNames (env: Env) (stageId: int64) =
    task {
        let! details = reload env stageId
        return details.Jurors |> List.map _.Name
    }

[<Tests>]
let tests =
    testList
        "Joining"
        [ testEnv "the stage page's link stays while polled and is replaced after 10 minutes" (fun env ->
              task {
                  let! s = createPublic env
                  let! first = link env s.Stage.Id
                  Expect.equal first.Devices 0 "no devices yet"
                  Expect.equal first.ExpiresAt (env.Clock.GetUtcNow() + TimeSpan.FromMinutes 15.0) "valid for 15 minutes"
                  env.Clock.Advance(TimeSpan.FromMinutes 9.0)
                  let! again = link env s.Stage.Id
                  Expect.equal again.Token first.Token "polling keeps the link"
                  env.Clock.Advance(TimeSpan.FromMinutes 2.0)
                  let! replaced = link env s.Stage.Id
                  Expect.notEqual replaced.Token first.Token "replaced after 10 minutes"
                  let! old = env.Joins.Join(first.Token, newDevice)
                  Expect.isTrue (expectError old |> isNotFound) "the replaced link no longer works"
              })

          testEnv "public stage: a link works once; the device may issue for a day; the page gets a new link" (fun env ->
              task {
                  let! s = createPublic env
                  let! shown = link env s.Stage.Id
                  let! joined = env.Joins.Join(shown.Token, newDevice)
                  let session = issuerSession joined
                  Expect.equal session.StageId s.Stage.Id "the link's stage"
                  Expect.equal session.ExpiresAt (env.Clock.GetUtcNow() + TimeSpan.FromDays 1.0) "cookie for one day"

                  let! second = env.Joins.Join(shown.Token, newDevice)
                  Expect.isTrue (expectError second |> isNotFound) "another device can't use it"
                  let! reload = env.Joins.Join(shown.Token, issuerOf s.Stage.Id)
                  Expect.equal (expectOk reload) (AlreadyIssuer s.Stage.Id) "the same device reloading keeps its cookie"

                  let! next = link env s.Stage.Id
                  Expect.notEqual next.Token shown.Token "the page shows a new link"
                  Expect.equal next.Devices 1 "one device issues codes"
                  let! other = env.Joins.Join(next.Token, issuerOf s.Stage.Id)
                  Expect.equal (expectOk other) (AlreadyIssuer s.Stage.Id) "a device of the stage doesn't use up a new link"
                  let! stillValid = env.Joins.Join(next.Token, newDevice)
                  issuerSession stillValid |> ignore

                  env.Clock.Advance(TimeSpan.FromDays 1.0 + TimeSpan.FromMinutes 1.0)
                  let! later = link env s.Stage.Id
                  Expect.equal later.Devices 0 "after a day the devices' cookies have expired"
              })

          testEnv "jury stage: a link makes the device a new juror with a default name, once" (fun env ->
              task {
                  let! d = createContest env
                  let! shown = link env d.Stage.Id
                  let! joined = env.Joins.Join(shown.Token, newDevice)
                  let ann = newJuror joined
                  let! names = jurorNames env d.Stage.Id
                  Expect.equal names [ "Jurymitglied 1" ] "default name"
                  let! active = env.Sessions.IsActive ann
                  Expect.isTrue active "the juror can score"

                  let! second = env.Joins.Join(shown.Token, newDevice)
                  Expect.isTrue (expectError second |> isNotFound) "another device can't use it"
                  let! reload = env.Joins.Join(shown.Token, jurorDevice ann)
                  Expect.equal (expectOk reload) (AlreadyJuror d.Stage.Id) "the same device reloading stays the juror"

                  let! next = link env d.Stage.Id
                  Expect.equal next.Devices 1 "one device joined"
                  let! again = env.Joins.Join(next.Token, jurorDevice ann)
                  Expect.equal (expectOk again) (AlreadyJuror d.Stage.Id) "a juror of the stage doesn't use up a new link"
                  let! bob = env.Joins.Join(next.Token, newDevice)
                  newJuror bob |> ignore
                  let! names = jurorNames env d.Stage.Id
                  Expect.equal names [ "Jurymitglied 1"; "Jurymitglied 2" ] "next default name"
              })

          testEnv "default juror names fill gaps and skip names taken by renamed jurors" (fun env ->
              task {
                  let! d = createContest env
                  let join () =
                      task {
                          let! shown = link env d.Stage.Id
                          let! joined = env.Joins.Join(shown.Token, newDevice)
                          return newJuror joined
                      }

                  let! first = join ()
                  let! second = join ()
                  let! third = join ()
                  let! removed = env.Stages.RemoveJuror(d.Stage.Id, second)
                  expectOk removed
                  let! renamed = env.Stages.RenameJuror(d.Stage.Id, first, "Jurymitglied 4")
                  expectOk renamed
                  let! _ = join ()
                  let! _ = join ()
                  let! names = jurorNames env d.Stage.Id
                  Expect.equal
                      (List.sort names)
                      [ "Jurymitglied 1"; "Jurymitglied 2"; "Jurymitglied 3"; "Jurymitglied 4" ]
                      "gaps filled, the renamed juror's name skipped"
                  ignore third
              })

          testEnv "a juror of another stage, or a removed juror, becomes a new juror" (fun env ->
              task {
                  let! a = createContest env
                  let! b = createContest env
                  let! shown = link env a.Stage.Id
                  let! joined = env.Joins.Join(shown.Token, newDevice)
                  let ofA = newJuror joined

                  let! other = link env b.Stage.Id
                  let! joinedB = env.Joins.Join(other.Token, jurorDevice ofA)
                  let ofB = newJuror joinedB
                  Expect.notEqual ofB ofA "a new juror in the other stage"

                  let! _ = env.Stages.RemoveJuror(b.Stage.Id, ofB)
                  let! again = link env b.Stage.Id
                  let! rejoined = env.Joins.Join(again.Token, jurorDevice ofB)
                  newJuror rejoined |> ignore
              })

          testEnv "unused links expire after 15 minutes or when the QR code is hidden" (fun env ->
              task {
                  let! s = createPublic env
                  let! shown = link env s.Stage.Id
                  env.Clock.Advance(TimeSpan.FromMinutes 15.0)
                  let! expired = env.Joins.Join(shown.Token, newDevice)
                  Expect.isTrue (expectError expired |> isNotFound) "expired"

                  let! fresh = link env s.Stage.Id
                  do! env.Joins.HideLink s.Stage.Id
                  let! hidden = env.Joins.Join(fresh.Token, newDevice)
                  Expect.isTrue (expectError hidden |> isNotFound) "hidden"
                  let! unknown = env.Joins.Join("nope", newDevice)
                  Expect.isTrue (expectError unknown |> isNotFound) "unknown"
                  let! empty = env.Joins.Join(null, newDevice)
                  Expect.isTrue (expectError empty |> isNotFound) "empty"
              })

          testEnv "devices can only join open stages; jury stages need teams and criteria" (fun env ->
              task {
                  let! missing = env.Joins.Link 999L
                  Expect.isTrue (expectError missing |> isNotFound) "unknown stage"
                  let! empty = createWith env [ team "A" ] [ juryStage "Jury" [] ]
                  let! noCriteria = env.Joins.Link empty.Stage.Id
                  Expect.isTrue (expectError noCriteria |> isConflict) "no criteria"

                  let! s = createPublic env
                  let! contest = getContest env s.Contest.Id
                  let! planned = env.Joins.Link contest.Stages[1].Stage.Id
                  Expect.isTrue (expectError planned |> isConflict) "not yet open"
                  let! shown = link env s.Stage.Id
                  let! _ = env.Stages.Close s.Stage.Id
                  let! closedLink = env.Joins.Link s.Stage.Id
                  Expect.isTrue (expectError closedLink |> isConflict) "closed: no new link"
                  let! closedJoin = env.Joins.Join(shown.Token, newDevice)
                  Expect.isTrue (expectError closedJoin |> isConflict) "closed: the shown link doesn't work"
              })

          testFileEnv "two devices scanning the same QR code at once: only one joins" (fun env ->
              task {
                  let! s = createPublic env
                  let! d = createContest env

                  for stageId in [ s.Stage.Id; d.Stage.Id ] do
                      for _ in 1..10 do
                          let! shown = link env stageId
                          let! results = Threading.Tasks.Task.WhenAll [ for _ in 1..4 -> env.Joins.Join(shown.Token, newDevice) ]
                          let joined = results |> Array.filter Result.isOk
                          Expect.equal joined.Length 1 "exactly one device"

                  let! names = jurorNames env d.Stage.Id
                  Expect.equal (List.sort names) (List.sort [ for i in 1..10 -> $"Jurymitglied {i}" ]) "ten jurors, distinct names"
              }) ]
