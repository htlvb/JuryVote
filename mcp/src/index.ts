/**
 * MCP server exposing the JuryVote admin API over stdio.
 *
 * Auth: on the first tool call the server obtains a Keycloak credential (see auth.ts). Default mode is the
 * OAuth device flow — it prints a verification URL + user code once, then reuses/refreshes persisted tokens;
 * JURYVOTE_AUTH=password switches to unattended Direct Grant.
 * A 401 triggers one re-login. Chaos tolerance: retryable failures are retried with backoff (see client.ts),
 * so agents see deterministic results even with chaos enabled.
 *
 * Configuration via environment (all optional, defaults shown):
 *   JURYVOTE_AUTH=device|password        JURYVOTE_TOKEN_FILE=~/.config/juryvote-mcp/tokens.json
 *   JURYVOTE_API=http://localhost:5080   JURYVOTE_KEYCLOAK=http://localhost:8080
 *   JURYVOTE_REALM=juryvote              JURYVOTE_CLIENT_ID=juryvote
 *   JURYVOTE_CLIENT_SECRET=<from appsettings.Development.json>
 *   JURYVOTE_USER=organizer              JURYVOTE_PASSWORD=organizer
 */

import { McpServer } from '@modelcontextprotocol/sdk/server/mcp.js'
import { StdioServerTransport } from '@modelcontextprotocol/sdk/server/stdio.js'
import { z } from 'zod'
import { configFromEnv } from './auth.ts'
import { AdminClient, ApiException } from './client.ts'

const client = new AdminClient(configFromEnv())
let loggedIn = false

// ---- Shared input schemas (shapes mirror src/JuryVote.Api/Dtos.fs) ----------------------------------

const teamInput = z.object({ id: z.number().optional(), title: z.string(), subtitle: z.string() })
const criterionInput = z.object({
  id: z.number().optional(),
  name: z.string(),
  description: z.string(),
  weight: z.number(),
  minScore: z.number(),
  maxScore: z.number(),
})
const advancement = z.object({
  /** "all" | "top" | "minPoints" | "minPercent" */
  rule: z.string(),
  value: z.number().optional(),
})
const voteOptionInput = z.object({ id: z.number().optional(), name: z.string(), points: z.number(), count: z.number() })
const weightInput = z.object({ stageId: z.number(), weight: z.number() })
const stageInput = z.object({
  name: z.string(),
  /** "jury" | "public" */
  kind: z.string(),
  closesAt: z.string().optional(),
  advancement,
  criteria: z.array(criterionInput),
  options: z.array(voteOptionInput).optional(),
  publicResults: z.boolean().optional(),
})
const stageSettings = z.object({
  name: z.string(),
  publicResults: z.boolean(),
  closesAt: z.string().optional(),
  advancement,
  weights: z.array(weightInput),
})

// ---- Helpers --------------------------------------------------------------------------------------------

type ToolResult = { content: Array<{ type: 'text'; text: string }>; isError?: boolean }

function ok(body: unknown): ToolResult {
  return { content: [{ type: 'text', text: body === undefined ? '(no content)' : JSON.stringify(body, null, 2) }] }
}

function fail(e: unknown): ToolResult {
  const message =
    e instanceof ApiException ? `HTTP ${e.status}: ${JSON.stringify(e.body ?? e.message)}` : `${(e as Error).message}`
  return { content: [{ type: 'text', text: message }], isError: true }
}

/** Run an API call, logging in lazily on the first use. */
async function call<T>(path: string, opts: Parameters<AdminClient['call']>[1] = {}): Promise<ToolResult> {
  try {
    if (!loggedIn) {
      await client.relogin()
      loggedIn = true
    }
    return ok(await client.call<T>(path, opts))
  } catch (e) {
    if (e instanceof ApiException && e.status === 401) loggedIn = false
    return fail(e)
  }
}

const idArg = { id: z.number().describe('Contest id') }
const stageIdArg = { stageId: z.number().describe('Stage id') }

// ---- Server ---------------------------------------------------------------------------------------------

const server = new McpServer({ name: 'juryvote-admin', version: '0.1.0' })

// -- Contests --

server.registerTool('contests_list', { description: 'List all contests (id, name, stage count, status).' }, () =>
  call('/api/admin/contests'),
)

server.registerTool('contest_get', { description: 'Get one contest with its stages.', inputSchema: idArg }, ({ id }) =>
  call(`/api/admin/contests/${id}`),
)

server.registerTool(
  'contest_create',
  {
    description:
      'Create a contest with teams and stages. Each stage: name, kind ("jury"|"public"), optional closesAt (ISO 8601), ' +
      'advancement {rule: "all"|"top"|"minPoints"|"minPercent", value?}, criteria[] (jury stages), options[] (public stages), ' +
      'publicResults?. Without stages the contest gets a single jury stage.',
    inputSchema: { name: z.string(), teams: z.array(teamInput), stages: z.array(stageInput).optional() },
  },
  ({ name, teams, stages }) => call('/api/admin/contests', { method: 'POST', body: { name, teams, stages } }),
)

server.registerTool('contest_rename', { description: 'Rename a contest.', inputSchema: { ...idArg, name: z.string() } }, ({ id, name }) =>
  call(`/api/admin/contests/${id}/name`, { method: 'PUT', body: { name } }),
)

server.registerTool('contest_delete', { description: 'Delete a contest.', inputSchema: idArg }, ({ id }) =>
  call(`/api/admin/contests/${id}`, { method: 'DELETE' }),
)

server.registerTool('contest_duplicate', { description: 'Duplicate a contest (config only, no votes).', inputSchema: idArg }, ({ id }) =>
  call(`/api/admin/contests/${id}/duplicate`, { method: 'POST' }),
)

server.registerTool(
  'contest_save_teams',
  { description: 'Replace the team list of a contest (ids kept for existing teams, new teams get ids assigned).', inputSchema: { ...idArg, teams: z.array(teamInput) } },
  ({ id, teams }) => call(`/api/admin/contests/${id}/teams`, { method: 'PUT', body: { teams } }),
)

server.registerTool(
  'contest_add_stage',
  { description: 'Add an empty stage to a contest.', inputSchema: { ...idArg, name: z.string(), kind: z.string().describe('"jury" or "public"') } },
  ({ id, name, kind }) => call(`/api/admin/contests/${id}/stages`, { method: 'POST', body: { name, kind } }),
)

server.registerTool(
  'contest_delete_stage',
  { description: 'Delete a stage from a contest.', inputSchema: { ...idArg, stageId: stageIdArg.stageId } },
  ({ id, stageId }) => call(`/api/admin/contests/${id}/stages/${stageId}`, { method: 'DELETE' }),
)

server.registerTool(
  'contest_move_stage',
  { description: 'Move a stage within the contest by an offset (negative = earlier).', inputSchema: { ...idArg, stageId: stageIdArg.stageId, offset: z.number() } },
  ({ id, stageId, offset }) => call(`/api/admin/contests/${id}/stages/${stageId}/move`, { method: 'POST', body: { offset } }),
)

// -- Stages --

server.registerTool('stage_get', { description: 'Get a stage with criteria/options and juror/vote counts.', inputSchema: stageIdArg }, ({ stageId }) =>
  call(`/api/admin/stages/${stageId}`),
)

server.registerTool(
  'stage_save_criteria',
  { description: 'Replace the criteria of a jury stage.', inputSchema: { ...stageIdArg, criteria: z.array(criterionInput) } },
  ({ stageId, criteria }) => call(`/api/admin/stages/${stageId}/criteria`, { method: 'PUT', body: { criteria } }),
)

server.registerTool(
  'stage_save_settings',
  { description: 'Save stage settings: name, publicResults, closesAt, advancement rule, and combined weights of all stages (must sum to 100).', inputSchema: { ...stageIdArg, settings: stageSettings } },
  ({ stageId, settings }) => call(`/api/admin/stages/${stageId}/settings`, { method: 'PUT', body: settings }),
)

server.registerTool(
  'stage_save_teams',
  { description: 'Replace which teams take part in a stage.', inputSchema: { ...stageIdArg, teamIds: z.array(z.number()) } },
  ({ stageId, teamIds }) => call(`/api/admin/stages/${stageId}/teams`, { method: 'PUT', body: { teamIds } }),
)

server.registerTool(
  'stage_save_options',
  { description: 'Replace the vote options of a public stage.', inputSchema: { ...stageIdArg, options: z.array(voteOptionInput) } },
  ({ stageId, options }) => call(`/api/admin/stages/${stageId}/options`, { method: 'PUT', body: { options } }),
)

server.registerTool(
  'stage_set_current_team',
  { description: 'Set (or clear with null) the team currently presenting in a stage.', inputSchema: { ...stageIdArg, teamId: z.number().nullable() } },
  ({ stageId, teamId }) => call(`/api/admin/stages/${stageId}/current-team`, { method: 'PUT', body: { teamId } }),
)

server.registerTool(
  'stage_close',
  { description: 'Close a stage: opens the next stage with advancing teams; closing the last stage ends the contest.', inputSchema: stageIdArg },
  ({ stageId }) => call(`/api/admin/stages/${stageId}/close`, { method: 'POST' }),
)

server.registerTool(
  'stage_rename_juror',
  { description: 'Rename a juror in a stage.', inputSchema: { ...stageIdArg, jurorId: z.number(), name: z.string() } },
  ({ stageId, jurorId, name }) => call(`/api/admin/stages/${stageId}/jurors/${jurorId}/name`, { method: 'PUT', body: { name } }),
)

server.registerTool('stage_remove_juror', { description: 'Remove a juror (revokes their ballot).', inputSchema: { ...stageIdArg, jurorId: z.number() } }, ({ stageId, jurorId }) =>
  call(`/api/admin/stages/${stageId}/jurors/${jurorId}`, { method: 'DELETE' }),
)

server.registerTool('stage_results', { description: 'Live results of a stage.', inputSchema: stageIdArg }, ({ stageId }) =>
  call(`/api/admin/stages/${stageId}/results`),
)

server.registerTool('stage_presentation', { description: 'Presentation payload for a stage (final ranking).', inputSchema: stageIdArg }, ({ stageId }) =>
  call(`/api/admin/stages/${stageId}/presentation`),
)

server.registerTool(
  'stage_join_link',
  { description: 'Create/rotate the juror join link (token) for a stage.', inputSchema: stageIdArg },
  ({ stageId }) => call(`/api/admin/stages/${stageId}/join-link`, { method: 'PUT', body: {} }),
)

server.registerTool('stage_hide_join_link', { description: 'Hide the juror join link of a stage.', inputSchema: stageIdArg }, ({ stageId }) =>
  call(`/api/admin/stages/${stageId}/join-link`, { method: 'DELETE' }),
)

// ---- Entry ----------------------------------------------------------------------------------------------

async function main(): Promise<void> {
  const server2 = server
  const transport = new StdioServerTransport()
  await server2.connect(transport)
  console.error('juryvote-admin MCP server running on stdio')
}

main().catch((e) => {
  console.error(e)
  process.exit(1)
})
