namespace JuryVote.Api.Controllers

open Microsoft.AspNetCore.Mvc
open JuryVote.Core

/// Maps service results to HTTP responses. Errors are returned as { "error": "message" }.
[<AbstractClass>]
type ApiController() =
    inherit ControllerBase()

    member this.Error(error: AppError) : IActionResult =
        match error with
        | NotFound message -> this.NotFound {| error = message |}
        | Invalid message -> this.BadRequest {| error = message |}
        | Conflict message -> this.Conflict {| error = message |}

    member this.Respond(result: Result<'T, AppError>, ok: 'T -> obj) : IActionResult =
        match result with
        | Ok value -> this.Ok(ok value)
        | Error error -> this.Error error

    member this.RespondEmpty(result: Result<unit, AppError>) : IActionResult =
        match result with
        | Ok() -> this.NoContent()
        | Error error -> this.Error error
