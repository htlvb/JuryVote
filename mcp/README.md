# JuryVote MCP tools

The JuryVote API serves its **admin** tools as MCP natively: `POST /mcp` on the API itself
(JSON-RPC 2.0, MCP streamable-HTTP transport, stateless). Agents connect with OAuth — the harness opens
the Keycloak login page on first use and refreshes tokens itself, so no token ever lands in a config file.

This directory holds the client-side tooling around that endpoint:

- `scripts/smoke-native.mjs` — smoke test with a real MCP client (`npm run smoke`).
- `scripts/verify-pkce.sh` — proves the authorization-code + PKCE flow against the running Keycloak.

## Tools (23)

Contests: `contests_list`, `contest_get`, `contest_create`, `contest_rename`, `contest_delete`,
`contest_duplicate`, `contest_save_teams`, `contest_add_stage`, `contest_delete_stage`, `contest_move_stage`.

Stages: `stage_get`, `stage_save_criteria`, `stage_save_settings`, `stage_save_teams`, `stage_save_options`,
`stage_set_current_team`, `stage_close`, `stage_rename_juror`, `stage_remove_juror`, `stage_results`,
`stage_presentation`, `stage_join_link`, `stage_hide_join_link`.

## The endpoint

The F# API (`src/JuryVote.Api/Mcp.fs`) serves the tools at `POST /mcp` — stateless (no sessions, no
`MCP-Session-Id`): one request/response per POST, notifications answered with `202`, batch requests with a
batch response, `GET`/`DELETE` with `405`. Tool handlers call the same services in process as the admin
controllers — no HTTP loop, and the chaos middleware only touches `/api`, so `/mcp` results are
deterministic even with chaos enabled.

Auth is the API's `Admin` policy (Keycloak bearer token + role `juryvote-admin`), enforced per caller:
unauthorized callers get 401/403 before any protocol handling. MCP is a transport, not a trust boundary —
the tool definitions are public metadata; the API's policy is what authorizes every call.

## Connect an agent (OpenCode)

OAuth is the intended path — the harness opens the Keycloak login page on first use and refreshes tokens
itself:

```jsonc
// opencode.json (tracked in the repo)
{
  "mcp": {
    "servers": {
      "juryvote-http": {
        "type": "remote",
        "url": "http://localhost:5080/mcp",
        "oauth": {
          "client_id": "juryvote",
          "callback_port": 19876,
          "scope": "openid profile email",
          "auth_server_metadata_url": "http://localhost:8080/realms/juryvote/.well-known/openid-configuration"
        }
      }
    }
  }
}
```

The realm's public client `juryvote` (`dev/keycloak/juryvote-realm.json`) accepts the loopback redirect
`http://127.0.0.1:19876/callback` with PKCE S256. Keycloak has no dynamic client registration, hence the
pre-registered `client_id`. First sign-in: run `/mcps` in OpenCode, select the server, sign in as
`organizer` — afterward OpenCode stores and refreshes the tokens (browser session per organizer).

Header-based auth also works for clients without OAuth (`--header 'Authorization=Bearer <token>'`), but a
static header carries one access token (5 minutes in the dev realm) and cannot refresh — fine for curl-style
checks, not for long agent sessions.

## Smoke test

With the stack running (`docker compose -f dev/docker-compose.yml up -d`, API up):

```sh
cd mcp
npm install
npm run smoke    # real MCP client over streamable HTTP: lists tools, creates/deletes a throwaway contest, checks error mapping
```

The smoke test authenticates unattended via the password grant (public client `juryvote`, dev
defaults — public clients need no secret, the grant just ignores whatever is sent); override with env vars: `JURYVOTE_API`, `JURYVOTE_KEYCLOAK`, `JURYVOTE_REALM`,
`JURYVOTE_CLIENT_ID`, `JURYVOTE_CLIENT_SECRET` (default: read from
`src/JuryVote.Api/appsettings.Development.json`), `JURYVOTE_USER` / `JURYVOTE_PASSWORD`, or
`JURYVOTE_TOKEN` to use a token obtained elsewhere.
