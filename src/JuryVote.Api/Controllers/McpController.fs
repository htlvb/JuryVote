namespace JuryVote.Api.Controllers

open System.IO
open System.Text
open Microsoft.AspNetCore.Authorization
open Microsoft.AspNetCore.Mvc
open JuryVote.Api
open JuryVote.Api.Auth
open JuryVote.Core

/// MCP (Model Context Protocol) endpoint: JSON-RPC 2.0, stateless streamable HTTP transport.
/// Gated by the same Admin policy (Keycloak bearer + role) as the other admin routes, so every caller
/// is authenticated individually; unauthorized callers get 401/403 before any protocol handling.
/// Tool calls run the same services in process as the admin controllers (see Mcp.fs).
[<ApiController; Route("mcp"); Authorize(Policy = Policies.Admin)>]
type McpController(contests: ContestService, stages: StageService, joins: JoinService) =
    inherit ControllerBase()

    let tools = Mcp.buildTools contests stages joins

    [<HttpPost>]
    member this.Post() =
        task {
            use reader = new StreamReader(this.Request.Body, Encoding.UTF8)
            let! body = reader.ReadToEndAsync()
            let! reply = Mcp.dispatch tools body

            match reply with
            | Mcp.Json envelope -> return this.Ok(envelope) :> IActionResult
            | Mcp.Accepted -> return this.StatusCode(202) :> IActionResult
            | Mcp.BadRequest envelope -> return this.BadRequest(envelope) :> IActionResult
        }

    /// The streamable transport's session endpoints are not supported: this server is stateless.
    [<HttpGet>]
    member this.Get() : IActionResult = this.StatusCode(405)

    [<HttpDelete>]
    member this.Delete() : IActionResult = this.StatusCode(405)