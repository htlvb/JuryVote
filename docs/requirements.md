# JuryVote – Requirements

Web app in which jury members score consecutive pitches on several weighted criteria.
Several contests can run in parallel.

## Domain

| Entity | Fields |
|---|---|
| Contest | name, created at, ended at (null = open), "now pitching" team |
| Team | title (e.g. product name), subtitle (e.g. team members), pitch order |
| Criterion | name, description, weight (> 0), min score, max score (whole numbers), order |
| Juror | name, contest |
| Vote | juror × team × criterion → score |

## Contest lifecycle

- A contest is **open** as soon as it is created (no draft state).
- Ending a contest **archives** it: read-only, results and presentation stay available, it can still be duplicated.
- An ended contest can't be reopened. Juror cookies of an ended contest stop working.
- **Teams** can be edited (add, remove, reorder) only until the first juror is added.
- **Criteria**: name, description and weight can always be edited while the contest is open.
  Adding, removing and changing score ranges is only possible until the first juror is added.
- A contest (open or ended) can be **deleted**, together with its teams, criteria, jurors and votes. Its jurors'
  devices go back to the pairing screen.
- **Duplicate** copies the name (+ " (copy)") and criteria only, not teams, jurors or votes. The copy is open.
- A juror can only be added once the contest has at least one team and one criterion.

## Scoring

- Per team and criterion: average of the scores given by jurors who scored it.
- Team total = Σ (criterion weight × criterion average). Percent = total / Σ (weight × max score).
- Ranking: total descending. Equal totals share a rank (1, 1, 3).
- Missing votes: per juror × team, the number of unscored criteria.

## Onboarding (pairing)

1. A device without a valid juror cookie asks the server for a pairing code. The server creates a random
   8-character code (unambiguous alphabet) bound to the device's cookie. Any earlier code of that device stops working.
2. The device shows the code as text and as a QR code (URL `/admin/pair?code=…`).
3. The admin scans the QR code (camera in the app, or the phone's camera app opening the URL) or types the code,
   picks an open contest and enters a name. This always creates a **new** juror.
   A code expires after 24 hours (it can't be redeemed or picked up any more). Expired codes are deleted whenever
   a new code is requested. Code requests are rate-limited per IP address (default 30 per minute).
4. The device polls (2 s). Once the code has been redeemed it gets a juror cookie (valid 1 day) and can vote right away.
5. If the juror cookie is invalid, the juror was removed or the contest ended, the device shows a new pairing code.

## Jury UI (mobile first)

- Switch freely between all teams. The "now pitching" team (set by the admin) is selected when it changes.
- Tap a score to save it immediately. No "saving" indicator. **Only failed saves** are marked; the juror taps again.
- A juror sees only their own scores.
- Polls the ballot every 10 s (contest ended → pairing screen).

## Admin UI

- Sign-in through Keycloak (OIDC). Requires the role `juryvote-admin` (realm role or client role).
- Contests: list (open / archived), create, rename, edit teams and criteria, end, duplicate, delete.
- Jurors: list, rename, remove (removes their votes).
- Results page of an open contest: "now pitching" as one button per team; clicking the marked team again clears it.
- Results (polls every 5 s while open): ranking, juror × team matrix with missing votes, per-team criterion
  details, CSV export.
- Presentation (ended contests only): one slide per team, from last rank to first, only one team visible at a time,
  scores can be shown or hidden. No polling.

## Polling

Every polling screen shows a countdown. Clicking it refreshes immediately and restarts the countdown.
Rule: intervals below 5 seconds poll in the background without a countdown (currently the jury pairing screen, 2 s).

## Technical

- Backend: F#, ASP.NET Core Web API with controllers, .NET 10.
- Database: SQLite with Dapper. Numbered DDL scripts (`src/JuryVote.Data/Sql/NNNN_name.sql`) are embedded and applied
  in order at startup; applied versions are recorded in `schema_version`.
- Core logic (`JuryVote.Core`): pure scoring, plus services that depend on small, specific interfaces and on `TimeProvider`.
  Controllers only translate HTTP ↔ service calls. No `IOptions`.
- Auth: cookie-based with policies `Admin` (admin cookie + role claim) and `Juror` (juror cookie + a database check that
  the juror exists and the contest is open).
  CSRF: SameSite cookies plus a required `X-JuryVote` header on unsafe API requests.
- Frontend: Vue 3 + TypeScript + Vite, no component library, English only. In production the API serves it.
- Tests: Expecto (scoring, plus services against in-memory SQLite).
