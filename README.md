# JuryVote

Jury members score pitches on their phones; organizers manage contests, unlock jury devices by scanning a QR code,
follow the results live, and present the final ranking.

Requirements and decisions: [docs/requirements.md](docs/requirements.md). UML diagrams
(domain model, stage lifecycle, architecture, voting flows): [docs/diagrams/](docs/diagrams/).

## Structure

```
src/JuryVote.Core     domain, pure scoring (Scoring.fs), services + the small interfaces they depend on
src/JuryVote.Data     SQLite stores (Dapper), DDL scripts (Sql/NNNN_*.sql), migration runner
src/JuryVote.Api      ASP.NET Core controllers, auth policies (Keycloak bearer for admins), composition root; also serves MCP natively at /mcp
tests/JuryVote.Tests  Expecto tests (scoring; services against in-memory SQLite)
frontend              Vue 3 + TypeScript + Vite
mcp                   client-side tooling for the API's native /mcp endpoint: smoke test, OAuth PKCE verification
dev                   Keycloak for development (docker compose)
```

## Development

```sh
docker compose -f dev/docker-compose.yml up -d     # Keycloak on :8080, realm "juryvote"
dotnet run --project src/JuryVote.Api              # API on :5080 (creates data/juryvote.db)
cd frontend && npm install && npm run dev          # UI on http://localhost:5173
```

In VS Code: run the task **Dev** (the default build task, Ctrl+Shift+B). It also starts Keycloak. There are also tasks for
**Server**, **Client** and **Keycloak: up**. The server creates and upgrades the database on startup.

- Admin: http://localhost:5173 (redirects to `/admin`). Sign in as `organizer` / `organizer` (has `juryvote-admin`) or as
  `guest` / `guest` (no access).
- Jury device: "Jurymitglied verbinden" on a jury stage's page shows a QR code; scanning it opens the ballot (`/jury`).
- Public voting: "Gerät verbinden" on the current public stage's page shows a QR code; the device that scans it shows
  QR codes for visitors (`/issue/<stage>`), which open the voting screen (`/v/<code>`). "Codes ausgeben" opens the
  issuing screen on the admin's own device.
- Phones: open the admin page via the computer's network address, not `localhost`, so the QR codes point to it. The
  scanner inside the page and keeping the screen on need HTTPS (or `localhost`); over plain HTTP, scan with the phone's
  camera app.
- The realm is imported when the Keycloak container is created: after pulling a realm change, recreate it
  (`docker compose up -d --force-recreate`).
- Agents/MCP: the API serves the 23 admin tools natively at `POST /mcp` (MCP streamable HTTP, JSON-RPC 2.0,
  stateless) behind the same Keycloak bearer `Admin` policy as the REST admin routes. Agents sign in with
  OAuth (the harness handles login and token refresh): [mcp/README.md](mcp/README.md).

How joining, voting and the admin pages behave: [docs/requirements.md](docs/requirements.md).

Demo data for visual checks: run the task **Seed demo data** (or `sqlite3 data/juryvote.db < dev/seed-demo.sql`)
after the server has created the database. It adds ended contests with short, long and very long contest names, team
names and subtitles (plus a tie and a team without votes), an open contest, a two-stage jury contest, "Startup-Nacht
Graz" (closed public voting stage, then a running jury final ranked 30 % public + 70 % jury) and "Open-Air-Pitch"
(a running public stage, ready for `/issue`). Re-running replaces them; other contests stay untouched. The public
voting part is generated with fixed random votes, so its rankings are reproducible.

Tests: `dotnet test` (or `dotnet run --project tests/JuryVote.Tests` for Expecto's CLI).

### Database changes

Add a new script `src/JuryVote.Data/Sql/NNNN_description.sql` with the next number. Never edit a script that has
already been applied. Scripts are applied in order at startup and recorded in `schema_version`.

### Chaos engineering

In the Development environment, `/api` requests are randomly disturbed to test how the app copes with a bad
network and a flaky server (see `src/JuryVote.Api/Chaos.fs`). Settings are in `appsettings.Development.json`
under `Chaos` and are read on every request, so changes apply without a restart:

| Setting | Meaning |
|---|---|
| `Enabled` | `false` turns it off |
| `DelayRate`, `MinDelayMs`, `MaxDelayMs` | share of requests delayed, and by how long |
| `ErrorRate` | share answered with 500/503 instead of being processed |
| `AbortRate` | share whose connection is dropped before processing |
| `LostResponseRate` | share that is processed (e.g. the vote is saved) but whose response is dropped |
| `ExcludedPaths` | path prefixes below `/api` that are never touched, e.g. `"/api/join"` |

Injected faults are logged with the `JuryVote.Chaos` category; delayed responses carry an `X-Chaos-Delay` header.
It is never active outside Development.

## Configuration

| Key | Meaning |
|---|---|
| `ConnectionStrings:JuryVote` | SQLite connection string, default `Data Source=juryvote.db`. Relative paths are resolved against the API folder; development uses `../../data/juryvote.db` (outside the project, so `dotnet watch` ignores it) |
| `Keycloak:Authority` | Realm URL, e.g. `https://sso.example.com/realms/juryvote` |
| `Keycloak:ClientId` / `Keycloak:ClientSecret` | Single public client `juryvote` (browser, agents, CI): the API reads its role list from `resource_access.<ClientId>`; `ClientSecret` must be non-empty but is unused for a public client — any placeholder |
| `Keycloak:AdminRole` | Role required for the admin UI (realm or client role), default `juryvote-admin` |
| `Keycloak:RequireHttpsMetadata` | `true` except for local development |
| `DataProtection:KeysPath` | Directory for the cookie encryption keys; set it so sessions survive restarts (Docker: `/data/keys`) |
| `RateLimiting:RedeemRequestsPerMinute` | Public voting codes and join QR codes redeemed per client IP and minute, default 300. Visitors and jurors on the venue Wi-Fi may share one IP |
| `ForwardedHeaders:Enabled` | `true` behind a reverse proxy that sets `X-Forwarded-For/-Proto` (trusts any proxy) |

Keycloak clients: one public client `juryvote` (PKCE S256) serves every caller — the browser admin UI
(authorization code + PKCE, redirect URI = the UI's origin, e.g. `https://<host>/*` in production), agents
against the API's native `/mcp` endpoint (PKCE, loopback redirect) and CI/unattended scripts (password
grant; a public client needs no secret for it). Admin identity is Keycloak bearer
tokens only; juror, voter and issuer devices keep app-issued session cookies (they have no accounts),
encrypted with the Data Protection key ring — see the Technical section of docs/requirements.md.

## Production

```sh
docker build -t juryvote .
docker run -p 8080:8080 -v juryvote-data:/data \
  -e Keycloak__Authority=https://sso.example.com/realms/juryvote \
  -e Keycloak__ClientSecret=... -e ForwardedHeaders__Enabled=true juryvote
```

Run it behind HTTPS. The camera, the `Secure` cookie flag and Keycloak all expect it. Back up the data
volume: it holds the SQLite database and the cookie encryption keys; losing the keys resets every
juror/voter/issuer session.
