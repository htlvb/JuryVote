/// MCP (Model Context Protocol) surface of the admin API: JSON-RPC 2.0 over HTTP (the streamable
/// transport), stateless — no sessions, one JSON response per POST. The Admin authorization policy
/// (Keycloak bearer token + role) gates the whole endpoint like any admin route, so unauthorized
/// callers are refused with 401/403 before any protocol handling; they cannot even list tools.
/// Tool calls run the same services as the admin controllers, in process: no HTTP loop, no chaos
/// interference, deterministic for agents.
module JuryVote.Api.Mcp

open System.Text.Json
open System.Text.Json.Nodes
open System.Threading.Tasks
open JuryVote.Core
open JuryVote.Api

// ---- JSON --------------------------------------------------------------------------------------------

/// Same defaults the API uses for its JSON (camelCase, case-insensitive). Tool payloads are
/// pretty-printed, like the standalone MCP server's output.
let private json =
    let options = JsonSerializerOptions(JsonSerializerDefaults.Web)
    options.WriteIndented <- true
    options

let private schema (definition: string) = JsonNode.Parse definition

// ---- JSON helpers ---------------------------------------------------------------------------------------------

/// A child element of an object-valued element; the default (Undefined) element when absent.
let private child (name: string) (value: JsonElement) =
    let mutable found = Unchecked.defaultof<JsonElement>

    if value.ValueKind = JsonValueKind.Object && value.TryGetProperty(name, &found) then found
    else Unchecked.defaultof<JsonElement>

let private paramString (name: string) (value: JsonElement) =
    let found = child name value
    if found.ValueKind = JsonValueKind.String then found.GetString() else null

let private emptyArguments = JsonNode.Parse "{}"

/// The `arguments` member of a tools/call params element; an empty object when absent.
let private argumentsOf (value: JsonElement) : JsonNode =
    let found = child "arguments" value
    if found.ValueKind = JsonValueKind.Object then JsonNode.Parse(found.GetRawText()) else emptyArguments

let private fromArgs<'T> (args: JsonNode) = JsonSerializer.Deserialize<'T>(args.ToString(), json)

// ---- Tool model ----------------------------------------------------------------------------------------------

type ToolResult =
    | Success of text: string
    | Failure of message: string

type Tool =
    { Name: string
      Description: string
      InputSchema: JsonNode
      /// Top-level argument names clients must send (checked before the tool runs).
      Required: string list
      Run: JsonNode -> Task<ToolResult> }

// ---- JSON-RPC envelopes ----------------------------------------------------------------------------------------

type Reply =
    /// HTTP 200 with this JSON body (an envelope record).
    | Json of body: obj
    /// HTTP 202 Accepted: the request was notifications only.
    | Accepted
    /// HTTP 400 with this JSON body (unparseable or structurally invalid request).
    | BadRequest of body: obj

let private resultEnvelope (id: obj) (result: obj) : obj =
    box {| Jsonrpc = "2.0"; Id = id; Result = result |}

let private errorEnvelope (id: obj) (code: int) (message: string) : obj =
    box {| Jsonrpc = "2.0"; Id = id; Error = {| Code = code; Message = message |} |}

// ---- Argument shapes (mirror the admin API's request DTOs) ----------------------------------------------------------------

[<CLIMutable>]
type IdArg = { Id: int64 }

[<CLIMutable>]
type StageIdArg = { StageId: int64 }

[<CLIMutable>]
type ContestStageArg = { Id: int64; StageId: int64 }

[<CLIMutable>]
type ContestMoveArg = { Id: int64; StageId: int64; Offset: int }

[<CLIMutable>]
type ContestTeamsArg = { Id: int64; Teams: Dtos.TeamInputDto array }

[<CLIMutable>]
type ContestNameArg = { Id: int64; Name: string }

[<CLIMutable>]
type ContestAddStageArg = { Id: int64; Name: string; Kind: string }

[<CLIMutable>]
type StageTeamIdsArg = { StageId: int64; TeamIds: int64 array }

[<CLIMutable>]
type StageCriteriaArg = { StageId: int64; Criteria: Dtos.CriterionInputDto array }

[<CLIMutable>]
type StageOptionsArg = { StageId: int64; Options: Dtos.VoteOptionInputDto array }

[<CLIMutable>]
type StageSettingsArg = { StageId: int64; Settings: Dtos.StageSettingsRequest }

[<CLIMutable>]
type StageCurrentTeamArg = { StageId: int64; TeamId: int64 option }

[<CLIMutable>]
type StageRenameJurorArg = { StageId: int64; JurorId: int64; Name: string }

[<CLIMutable>]
type StageRemoveJurorArg = { StageId: int64; JurorId: int64 }

// ---- Input schema fragments (as published by the standalone server) ------------------------------------------------

let private sNoArgs = """{"type":"object","properties":{}}"""
let private sId = """{"type":"object","properties":{"id":{"type":"integer","description":"Contest id"}},"required":["id"]}"""
let private sStageId = """{"type":"object","properties":{"stageId":{"type":"integer","description":"Stage id"}},"required":["stageId"]}"""

let private sIdStageId =
    """{"type":"object","properties":{"id":{"type":"integer","description":"Contest id"},"stageId":{"type":"integer","description":"Stage id"}},"required":["id","stageId"]}"""

let private sTeamInput =
    """{"type":"object","properties":{"id":{"type":"integer"},"title":{"type":"string"},"subtitle":{"type":"string"}},"required":["title","subtitle"]}"""

let private sCriterionInput =
    """{"type":"object","properties":{"id":{"type":"integer"},"name":{"type":"string"},"description":{"type":"string"},"weight":{"type":"number"},"minScore":{"type":"integer"},"maxScore":{"type":"integer"}},"required":["name","description","weight","minScore","maxScore"]}"""

let private sAdvancement =
    """{"type":"object","properties":{"rule":{"type":"string","description":"\"all\" | \"top\" | \"minPoints\" | \"minPercent\""},"value":{"type":"number"}},"required":["rule"]}"""

let private sVoteOptionInput =
    """{"type":"object","properties":{"id":{"type":"integer"},"name":{"type":"string"},"points":{"type":"integer"},"count":{"type":"integer"}},"required":["name","points","count"]}"""

let private sWeightInput =
    """{"type":"object","properties":{"stageId":{"type":"integer"},"weight":{"type":"number"}},"required":["stageId","weight"]}"""

let private sStageInput =
    sprintf
        """{"type":"object","properties":{"name":{"type":"string"},"kind":{"type":"string","description":"%s"},"closesAt":{"type":"string","description":"ISO 8601, optional"},"advancement":%s,"criteria":{"type":"array","items":%s},"options":{"type":"array","items":%s,"description":"public stages"},"publicResults":{"type":"boolean","description":"optional"}},"required":["name","kind","advancement","criteria"]}"""
        "\\\"jury\\\" or \\\"public\\\""
        sAdvancement
        sCriterionInput
        sVoteOptionInput

let private sStageSettings =
    sprintf
        """{"type":"object","properties":{"name":{"type":"string"},"publicResults":{"type":"boolean"},"closesAt":{"type":"string","description":"ISO 8601, optional"},"advancement":%s,"weights":{"type":"array","items":%s}},"required":["name","publicResults","advancement","weights"]}"""
        sAdvancement
        sWeightInput

let private sKind = """{"type":"string","description":"\"jury\" or \"public\""}"""
let private sName = """{"type":"string"}"""
let private sOffset = """{"type":"integer"}"""
let private sNumberArray = """{"type":"array","items":{"type":"integer"}}"""

// ---- Service result mapping -----------------------------------------------------------------------------------------

let private appErrorMessage = function
    | NotFound message
    | Invalid message
    | Conflict message -> message

let private text (value: 'T) = JsonSerializer.Serialize(value, json)

let private ofResult (result: Task<Result<'T, AppError>>) (map: 'T -> string) : Task<ToolResult> = task {
    let! r = result

    match r with
    | Ok value -> return Success (map value)
    | Error error -> return Failure (appErrorMessage error)
}

let private ofUnit (result: Task<Result<unit, AppError>>) : Task<ToolResult> =
    ofResult result (fun () -> "(no content)")

// ---- The tools ----------------------------------------------------------------------------------------------------

/// The 23 admin tools: same names, descriptions, argument shapes and service calls as the admin
/// controllers make.
let buildTools (contests: ContestService) (stages: StageService) (joins: JoinService) : Tool list =
    [
      // -- Contests --
      { Name = "contests_list"
        Description = "List all contests (id, name, stage count, status)."
        InputSchema = schema sNoArgs
        Required = []
        Run =
            fun _ -> task {
                let! all = contests.List()
                return Success (text (List.map Dtos.summary all))
            } }
      { Name = "contest_get"
        Description = "Get one contest with its stages."
        InputSchema = schema sId
        Required = [ "id" ]
        Run = fun args -> ofResult (contests.Get (fromArgs<IdArg> args).Id) (fun d -> text (Dtos.contest d)) }
      { Name = "contest_create"
        Description =
            "Create a contest with teams and stages. Each stage: name, kind (\"jury\"|\"public\"), optional closesAt (ISO 8601), "
            + "advancement {rule: \"all\"|\"top\"|\"minPoints\"|\"minPercent\", value?}, criteria[] (jury stages), options[] (public stages), "
            + "publicResults?. Without stages the contest gets a single jury stage."
        InputSchema =
            schema
            <| sprintf
                """{"type":"object","properties":{"name":%s,"teams":{"type":"array","items":%s},"stages":{"type":"array","items":%s}},"required":["name","teams"]}"""
                sName
                sTeamInput
                sStageInput
        Required = [ "name"; "teams" ]
        Run =
            fun args ->
                let request = fromArgs<Dtos.CreateContestRequest> args

                match Dtos.stageInputs request.Stages with
                | Error error -> Task.FromResult(Failure (appErrorMessage error))
                | Ok stageInputs ->
                    ofResult
                        (contests.Create(request.Name, Dtos.teamInputs request.Teams, stageInputs))
                        (fun id -> text (box {| id = id |})) }
      { Name = "contest_rename"
        Description = "Rename a contest."
        InputSchema =
            schema
            <| sprintf """{"type":"object","properties":{"id":{"type":"integer","description":"Contest id"},"name":%s},"required":["id","name"]}""" sName
        Required = [ "id"; "name" ]
        Run =
            fun args ->
                let request = fromArgs<ContestNameArg> args
                ofUnit (contests.Rename(request.Id, request.Name)) }
      { Name = "contest_delete"
        Description = "Delete a contest."
        InputSchema = schema sId
        Required = [ "id" ]
        Run = fun args -> ofUnit (contests.Delete (fromArgs<IdArg> args).Id) }
      { Name = "contest_duplicate"
        Description = "Duplicate a contest (config only, no votes)."
        InputSchema = schema sId
        Required = [ "id" ]
        Run = fun args -> ofResult (contests.Duplicate (fromArgs<IdArg> args).Id) (fun id -> text (box {| id = id |})) }
      { Name = "contest_save_teams"
        Description = "Replace the team list of a contest (ids kept for existing teams, new teams get ids assigned)."
        InputSchema =
            schema
            <| sprintf
                """{"type":"object","properties":{"id":{"type":"integer","description":"Contest id"},"teams":{"type":"array","items":%s}},"required":["id","teams"]}"""
                sTeamInput
        Required = [ "id"; "teams" ]
        Run =
            fun args ->
                let request = fromArgs<ContestTeamsArg> args
                ofUnit (contests.SaveTeams(request.Id, Dtos.teamInputs request.Teams)) }
      { Name = "contest_add_stage"
        Description = "Add an empty stage to a contest."
        InputSchema =
            schema
            <| sprintf
                """{"type":"object","properties":{"id":{"type":"integer","description":"Contest id"},"name":%s,"kind":%s},"required":["id","name","kind"]}"""
                sName
                sKind
        Required = [ "id"; "name"; "kind" ]
        Run =
            fun args ->
                let request = fromArgs<ContestAddStageArg> args

                match Dtos.parseKind request.Kind with
                | Error error -> Task.FromResult(Failure (appErrorMessage error))
                | Ok kind -> ofResult (contests.AddStage(request.Id, request.Name, kind)) (fun id -> text (box {| id = id |})) }
      { Name = "contest_delete_stage"
        Description = "Delete a stage from a contest."
        InputSchema = schema sIdStageId
        Required = [ "id"; "stageId" ]
        Run =
            fun args ->
                let request = fromArgs<ContestStageArg> args
                ofUnit (contests.DeleteStage(request.Id, request.StageId)) }
      { Name = "contest_move_stage"
        Description = "Move a stage within the contest by an offset (negative = earlier)."
        InputSchema =
            schema
            <| sprintf
                """{"type":"object","properties":{"id":{"type":"integer","description":"Contest id"},"stageId":{"type":"integer","description":"Stage id"},"offset":%s},"required":["id","stageId","offset"]}"""
                sOffset
        Required = [ "id"; "stageId"; "offset" ]
        Run =
            fun args ->
                let request = fromArgs<ContestMoveArg> args
                ofUnit (contests.MoveStage(request.Id, request.StageId, request.Offset)) }
      // -- Stages --
      { Name = "stage_get"
        Description = "Get a stage with criteria/options and juror/vote counts."
        InputSchema = schema sStageId
        Required = [ "stageId" ]
        Run = fun args -> ofResult (stages.Get (fromArgs<StageIdArg> args).StageId) (fun d -> text (Dtos.stage d)) }
      { Name = "stage_save_criteria"
        Description = "Replace the criteria of a jury stage."
        InputSchema =
            schema
            <| sprintf
                """{"type":"object","properties":{"stageId":{"type":"integer","description":"Stage id"},"criteria":{"type":"array","items":%s}},"required":["stageId","criteria"]}"""
                sCriterionInput
        Required = [ "stageId"; "criteria" ]
        Run =
            fun args ->
                let request = fromArgs<StageCriteriaArg> args
                ofUnit (stages.SaveCriteria(request.StageId, Dtos.criterionInputs request.Criteria)) }
      { Name = "stage_save_settings"
        Description = "Save stage settings: name, publicResults, closesAt, advancement rule, and combined weights of all stages (must sum to 100)."
        InputSchema =
            schema
            <| sprintf
                """{"type":"object","properties":{"stageId":{"type":"integer","description":"Stage id"},"settings":%s},"required":["stageId","settings"]}"""
                sStageSettings
        Required = [ "stageId"; "settings" ]
        Run =
            fun args ->
                let request = fromArgs<StageSettingsArg> args
                ofUnit (stages.SaveSettings(request.StageId, Dtos.stageSettings request.Settings)) }
      { Name = "stage_save_teams"
        Description = "Replace which teams take part in a stage."
        InputSchema =
            schema
            <| sprintf
                """{"type":"object","properties":{"stageId":{"type":"integer","description":"Stage id"},"teamIds":%s},"required":["stageId","teamIds"]}"""
                sNumberArray
        Required = [ "stageId"; "teamIds" ]
        Run =
            fun args ->
                let request = fromArgs<StageTeamIdsArg> args
                let teamIds = if isNull request.TeamIds then [] else List.ofArray request.TeamIds
                ofUnit (stages.SaveTeams(request.StageId, teamIds)) }
      { Name = "stage_save_options"
        Description = "Replace the vote options of a public stage."
        InputSchema =
            schema
            <| sprintf
                """{"type":"object","properties":{"stageId":{"type":"integer","description":"Stage id"},"options":{"type":"array","items":%s}},"required":["stageId","options"]}"""
                sVoteOptionInput
        Required = [ "stageId"; "options" ]
        Run =
            fun args ->
                let request = fromArgs<StageOptionsArg> args
                ofUnit (stages.SaveOptions(request.StageId, Dtos.voteOptionInputs request.Options)) }
      { Name = "stage_set_current_team"
        Description = "Set (or clear with null) the team currently presenting in a stage."
        InputSchema =
            schema
            <| """{"type":"object","properties":{"stageId":{"type":"integer","description":"Stage id"},"teamId":{"type":["integer","null"]}},"required":["stageId","teamId"]}"""
        // teamId is nullable: absent and null both mean "clear", so only stageId is required.
        Required = [ "stageId" ]
        Run =
            fun args ->
                let request = fromArgs<StageCurrentTeamArg> args
                ofUnit (stages.SetCurrentTeam(request.StageId, request.TeamId)) }
      { Name = "stage_close"
        Description = "Close a stage: opens the next stage with advancing teams; closing the last stage ends the contest."
        InputSchema = schema sStageId
        Required = [ "stageId" ]
        Run = fun args -> ofUnit (stages.Close (fromArgs<StageIdArg> args).StageId) }
      { Name = "stage_rename_juror"
        Description = "Rename a juror in a stage."
        InputSchema =
            schema
            <| sprintf
                """{"type":"object","properties":{"stageId":{"type":"integer","description":"Stage id"},"jurorId":{"type":"integer"},"name":%s},"required":["stageId","jurorId","name"]}"""
                sName
        Required = [ "stageId"; "jurorId"; "name" ]
        Run =
            fun args ->
                let request = fromArgs<StageRenameJurorArg> args
                ofUnit (stages.RenameJuror(request.StageId, request.JurorId, request.Name)) }
      { Name = "stage_remove_juror"
        Description = "Remove a juror (revokes their ballot)."
        InputSchema =
            schema
            <| """{"type":"object","properties":{"stageId":{"type":"integer","description":"Stage id"},"jurorId":{"type":"integer"}},"required":["stageId","jurorId"]}"""
        Required = [ "stageId"; "jurorId" ]
        Run =
            fun args ->
                let request = fromArgs<StageRemoveJurorArg> args
                ofUnit (stages.RemoveJuror(request.StageId, request.JurorId)) }
      { Name = "stage_results"
        Description = "Live results of a stage."
        InputSchema = schema sStageId
        Required = [ "stageId" ]
        Run = fun args -> ofResult (stages.Results (fromArgs<StageIdArg> args).StageId) (fun r -> text (Dtos.results r)) }
      { Name = "stage_presentation"
        Description = "Presentation payload for a stage (final ranking)."
        InputSchema = schema sStageId
        Required = [ "stageId" ]
        Run =
            fun args ->
                ofResult
                    (stages.Presentation (fromArgs<StageIdArg> args).StageId)
                    (fun (details, maxTotal, slides) -> text (Dtos.presentation (details, maxTotal, slides))) }
      { Name = "stage_join_link"
        Description = "Create/rotate the juror join link (token) for a stage."
        InputSchema = schema sStageId
        Required = [ "stageId" ]
        Run = fun args -> ofResult (joins.Link (fromArgs<StageIdArg> args).StageId) (fun link -> text (Dtos.joinLink link)) }
      { Name = "stage_hide_join_link"
        Description = "Hide the juror join link of a stage."
        InputSchema = schema sStageId
        Required = [ "stageId" ]
        Run = fun args -> task {
            do! joins.HideLink (fromArgs<StageIdArg> args).StageId
            return Success "(no content)"
        } }
    ]

// ---- Protocol constants ----------------------------------------------------------------------------------------

let private knownProtocols = set [ "2024-11-05"; "2025-03-26"; "2025-06-18" ]
let private latestProtocol = "2025-06-18"
let private serverName = "juryvote-admin"
let private serverVersion = "0.1.0"

// ---- Payload builders ------------------------------------------------------------------------------------------------

/// Echoes the client's protocol version when we know it, otherwise our latest.
let private initializeResult (value: JsonElement) =
    let requested = child "protocolVersion" value
    let version =
        if requested.ValueKind = JsonValueKind.String && knownProtocols.Contains(requested.GetString()) then
            requested.GetString()
        else
            latestProtocol

    box
        {| ProtocolVersion = version
           Capabilities = {| Tools = {| ListChanged = false |} |}
           ServerInfo = {| Name = serverName; Version = serverVersion |} |}

let private toolEntry (tool: Tool) =
    box {| Name = tool.Name; Description = tool.Description; InputSchema = tool.InputSchema |}

let private toolsListResult (tools: Tool list) =
    box {| Tools = List.map toolEntry tools |}

/// The tools/call result shape: { content: [ { type: "text", text } ], isError?: true }.
let private contentResult (result: ToolResult) =
    match result with
    | Success text -> box {| Content = [| box {| Type = "text"; Text = text |} |] |}
    | Failure message -> box {| Content = [| box {| Type = "text"; Text = message |} |]; IsError = true |}

// ---- Dispatch ---------------------------------------------------------------------------------------------------------

/// The request's id as a JSON node for the response envelope; null for notifications (no id member).
let private idOf (value: JsonElement) : obj =
    let id = child "id" value
    if id.ValueKind = JsonValueKind.Undefined then null else box (JsonNode.Parse(id.GetRawText()))

let private callTool (tools: Tool list) (id: obj) (value: JsonElement) : Task<obj> = task {
    let name = paramString "name" value

    match List.tryFind (fun (tool: Tool) -> tool.Name = name) tools with
    | None -> return errorEnvelope id -32602 $"Unknown tool: {name}"
    | Some tool ->
        let args = argumentsOf value

        let missing =
            tool.Required
            |> List.filter (fun (required: string) ->
                match args with
                | :? JsonObject as o -> isNull (o.[required])
                | _ -> true)

        if List.isEmpty missing |> not then
            let names = String.concat ", " missing
            return resultEnvelope id (contentResult (Failure $"Missing required argument(s): {names}"))
        else
            let! result = tool.Run args
            return resultEnvelope id (contentResult result)
}

let private processMessage (tools: Tool list) (value: JsonElement) : Task<obj option> = task {
    if value.ValueKind <> JsonValueKind.Object then
        return Some(errorEnvelope null -32600 "Invalid Request: expected an object")
    else
        let method = paramString "method" value
        let id = idOf value

        match method with
        | "initialize" -> return Some(resultEnvelope id (initializeResult value))
        | "ping" -> return Some(resultEnvelope id (box {| |}))
        | "tools/list" -> return Some(resultEnvelope id (toolsListResult tools))
        | "tools/call" ->
            let! response = callTool tools id (child "params" value)
            return Some response
        | null -> return Some(errorEnvelope id -32600 "Invalid Request: missing method")
        // Notifications and unknown methods: notifications get no response, unknown methods an error —
        // but only when the client actually asked for one (an id is present).
        | _ ->
            if isNull id then return None
            else return Some(errorEnvelope id -32601 $"Method not found: {method}")
}

/// Handles one JSON-RPC message (object or batch array). Stateless: no sessions, no MCP-Session-Id.
let dispatch (tools: Tool list) (body: string) : Task<Reply> = task {
    let document =
        try Some(JsonDocument.Parse(body))
        with :? System.Text.Json.JsonException -> None

    match document with
    | None ->
        return
            Reply.BadRequest
               (box
                    {| Jsonrpc = "2.0"
                       Error = {| Code = -32700; Message = "Parse error" |} |})
    | Some doc ->
        let root = doc.RootElement

        if root.ValueKind = JsonValueKind.Array then
            let! responses = root.EnumerateArray() |> Seq.toArray |> Array.map (processMessage tools) |> Task.WhenAll
            let bodies = Array.choose id responses

            if Array.isEmpty bodies then
                return Reply.BadRequest(box {| Jsonrpc = "2.0"; Error = {| Code = -32600; Message = "Invalid Request" |} |})
            else
                return Reply.Json(box bodies)
        else
            let! response = processMessage tools root

            match response with
            | Some envelope -> return Reply.Json envelope
            // Notifications only: accepted, nothing to send back.
            | None -> return Reply.Accepted
}