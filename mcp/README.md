# juryvote-admin MCP server

An MCP (Model Context Protocol) server over stdio that exposes the JuryVote **admin API** as agent tools.
It authenticates against Keycloak with the OAuth 2.0 device flow (one browser confirmation per organizer,
tokens persisted and refreshed automatically) and retries chaos-injected failures — so an agent gets
deterministic results even with chaos engineering on.

## Run

```sh
cd mcp
npm install
npm start          # node src/index.ts (Node ≥ 23.6 runs the TypeScript directly)
```

The server speaks MCP over **stdio**: it expects the stack to be up (API on :5080, Keycloak on :8080) and
logs in as the organizer on the first tool call.

## Configuration (all optional, env vars)

| Variable | Default |
| --- | --- |
| `JURYVOTE_AUTH` | `device` (alternative: `password` for unattended Direct Grant) |
| `JURYVOTE_TOKEN_FILE` | `~/.config/juryvote-mcp/tokens.json` (mode 600; device/password modes) |
| `JURYVOTE_API` | `http://localhost:5080` |
| `JURYVOTE_KEYCLOAK` | `http://localhost:8080` |
| `JURYVOTE_REALM` | `juryvote` |
| `JURYVOTE_CLIENT_ID` | `juryvote` |
| `JURYVOTE_CLIENT_SECRET` | read from `src/JuryVote.Api/appsettings.Development.json` |
| `JURYVOTE_USER` / `JURYVOTE_PASSWORD` | `organizer` / `organizer` |

## Tools (23)

Contests: `contests_list`, `contest_get`, `contest_create`, `contest_rename`, `contest_delete`,
`contest_duplicate`, `contest_save_teams`, `contest_add_stage`, `contest_delete_stage`, `contest_move_stage`.

Stages: `stage_get`, `stage_save_criteria`, `stage_save_settings`, `stage_save_teams`, `stage_save_options`,
`stage_set_current_team`, `stage_close`, `stage_rename_juror`, `stage_remove_juror`, `stage_results`,
`stage_presentation`, `stage_join_link`, `stage_hide_join_link`.

## Connect an agent

**OpenCode** (CLI — writes to the project config, add `--global` for every project):

```sh
opencode mcp add juryvote -- node <repo>/mcp/src/index.ts
opencode mcp list
```

Equivalent `opencode.jsonc` (V2 shape — server names live under `mcp.servers`):

```jsonc
{
  "$schema": "https://opencode.ai/config.json",
  "mcp": {
    "servers": {
      "juryvote": {
        "type": "local",
        "command": ["node", "<repo>/mcp/src/index.ts"]
      }
    }
  }
}
```

OpenCode names the tools `juryvote_<tool>` and, with Code Mode on (the default), groups them as
`tools.juryvote.contests_list(...)` etc.

**Claude Code** (CLI):

```sh
claude mcp add --transport stdio juryvote -- node <repo>/mcp/src/index.ts
claude mcp list
```

Add `--scope project` to write a shareable `.mcp.json` in the repo instead of local scope. The `--` separates
Claude's own options from the server command. Equivalent `.mcp.json` / `mcpServers` entry:

```json
{
  "mcpServers": {
    "juryvote": {
      "type": "stdio",
      "command": "node",
      "args": ["<repo>/mcp/src/index.ts"]
    }
  }
}
```

Both clients spawn the server over stdio on demand. Environment variables from the config table can be set
right in the add command:

```sh
# OpenCode: repeated --env flags, before the `--`
opencode mcp add juryvote \
  --env JURYVOTE_API=http://localhost:5080 \
  --env JURYVOTE_PASSWORD=s3cret \
  -- node <repo>/mcp/src/index.ts

# Claude Code: --env KEY=value pairs, between the server name and the `--`
claude mcp add --transport stdio juryvote \
  --env JURYVOTE_API=http://localhost:5080 \
  --env JURYVOTE_PASSWORD=s3cret \
  -- node <repo>/mcp/src/index.ts
```

They can also be edited into the configuration afterwards: OpenCode uses a per-server `environment` object,
Claude Code uses `"env"` in the `.mcp.json` / `~/.claude.json` entry (both support `${VAR}` / `{env:VAR}`
references to your shell environment, e.g. `"JURYVOTE_API": "${JURYVOTE_API:-http://localhost:5080}"`).

Without any of this the defaults apply (`JURYVOTE_API=http://localhost:5080`, see the table above), which is
all you need for the standard dev stack.

## Smoke test

With the stack running (`docker compose -f dev/docker-compose.yml up -d`, API up):

```sh
npm run smoke     # lists tools, then lists/creates/deletes a throwaway contest
```

## Notes

- **Auth model:** the API accepts Keycloak bearer access tokens on its admin policy (role `juryvote-admin`).
  The default device-flow login (`src/auth.ts`) prints a verification URL + user code on the first tool call;
  after approval the tokens are cached in `JURYVOTE_TOKEN_FILE` (mode 600) and refreshed on expiry, so later
  runs are fully unattended. `JURYVOTE_AUTH=password` skips the browser step (Direct Grant — used by the smoke
  test). The CSRF header `X-JuryVote` is sent on every request in all modes.
- **Chaos tolerance:** `src/client.ts` mirrors `tests/e2e/helpers/api.ts` — retries 408/429/5xx and network
  errors with exponential backoff + jitter; a 401 triggers exactly one fresh Keycloak login and a replay.
  A POST whose response was lost after processing *was* processed, so create-tools may duplicate under chaos;
  use unique names.
