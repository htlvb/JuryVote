# JuryVote

Jury members score pitches on their phones; organizers manage contests, unlock jury devices by scanning a QR code,
follow the results live, and present the final ranking.

Requirements and decisions: [docs/requirements.md](docs/requirements.md).

## Structure

```
src/JuryVote.Core     domain, pure scoring (Scoring.fs), services + the small interfaces they depend on
src/JuryVote.Data     SQLite stores (Dapper), DDL scripts (Sql/NNNN_*.sql), migration runner
src/JuryVote.Api      ASP.NET Core controllers, cookie auth + policies, Keycloak OIDC, composition root
tests/JuryVote.Tests  Expecto tests (scoring; services against in-memory SQLite)
frontend              Vue 3 + TypeScript + Vite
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

- Jury device: on a jury stage's page, "Jurymitglied verbinden" shows a one-time QR code. The device that scans it
  becomes a juror ("Jurymitglied 1", renamable on the stage page) and shows the ballot. http://localhost:5173 on a
  device that hasn't joined asks to scan such a code.
- Admin: http://localhost:5173/admin. Sign in as `organizer` / `organizer` (has `juryvote-admin`) or as
  `guest` / `guest` (no access).
- Public voting: on a running public stage's page, "Gerät verbinden" shows a one-time QR code. The device that scans it
  (no sign-in) shows QR codes for visitors right away, for a day; scanning one of those opens the voting screen
  (`/v/<code>`). Admins can also open the issuing screen themselves ("Codes ausgeben"). For a phone to reach the app,
  open the admin page via the computer's network address, not `localhost`.
- The realm is imported when the Keycloak container is created: after pulling a realm change, recreate it
  (`docker compose up -d --force-recreate`).
- The browser camera needs a secure context. `localhost` is fine; to scan from a phone, serve the app over HTTPS
  (e.g. a reverse proxy or a tunnel) or type the code under the QR code.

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
| `Keycloak:ClientId` / `Keycloak:ClientSecret` | Confidential client with the standard flow |
| `Keycloak:AdminRole` | Role required for the admin UI (realm or client role), default `juryvote-admin` |
| `Keycloak:RequireHttpsMetadata` | `true` except for local development |
| `DataProtection:KeysPath` | Directory for the cookie encryption keys; set it so sessions survive restarts (Docker: `/data/keys`) |
| `RateLimiting:RedeemRequestsPerMinute` | Public voting codes and join QR codes redeemed per client IP and minute, default 300. Visitors and jurors on the venue Wi-Fi may share one IP |
| `ForwardedHeaders:Enabled` | `true` behind a reverse proxy that sets `X-Forwarded-For/-Proto` (trusts any proxy) |

Keycloak client: redirect URI `https://<host>/signin-oidc`, post-logout redirect URI `https://<host>/*`.

## Production

```sh
docker build -t juryvote .
docker run -p 8080:8080 -v juryvote-data:/data \
  -e Keycloak__Authority=https://sso.example.com/realms/juryvote \
  -e Keycloak__ClientSecret=... -e ForwardedHeaders__Enabled=true juryvote
```

Run it behind HTTPS. The camera, the `Secure` cookie flag and Keycloak all expect it.
