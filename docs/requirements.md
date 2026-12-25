# JuryVote – Requirements

Web app in which jury members score consecutive pitches on several weighted criteria.
Several contests can run in parallel.

## Domain

| Entity | Fields |
|---|---|
| Contest | name, created at, ended at (null = open) |
| Team | title (e.g. product name), subtitle (e.g. team members), pitch order; belongs to the contest |
| Stage | contest, position, name, kind (jury; public voting is planned), advancement rule, opened/closed at, "now pitching" team |
| Stage team | the teams of a stage (all teams for stage 1, the advancing teams for later stages) |
| Criterion | name, description, weight (> 0), min score, max score (whole numbers), order; belongs to a jury stage |
| Juror | name, stage |
| Vote | juror × team × criterion → score |

## Contest lifecycle

A contest is a sequence of **stages** (see `docs/plan-stages.md`; implemented so far: jury stages, closing,
advancement, timed closing, combined rankings). A contest created without stages gets one jury stage, "Jury vote".

- A contest is **open** as soon as it is created (no draft state); its first stage opens with it.
- **Stage status:** *Planned* (waits for the stage before it) → *Open* (the contest's current stage, no participants
  yet) → *Running* (at least one juror; later also voters) → *Closed*. Open and Running stages take jurors and
  votes and can be closed; going from Open to Running locks the stage's structure (teams, criteria ranges, closing
  mode). Removing the last juror makes a stage Open again.
- Exactly one stage is current (Open or Running) at a time. **Closing** a stage applies its advancement rule (all teams / top N /
  minimum points / minimum %; teams tied at the cut-off all advance) and opens the next stage with those teams.
  Closing the last stage **ends** the contest.
- An ended contest is **archived**: read-only, results and presentations stay available, it can still be duplicated.
  Closed stages and ended contests can't be reopened. Juror cookies of a closed stage stop working.
- **Stages** that haven't opened can be added, reordered and deleted on the contest page (a contest keeps at least
  one stage). On the stage page: name, advancement rule and weights can change until the stage closes; the closing
  mode (manually / at a fixed time in the future) only while it is Planned or Open.
- A stage with a **closing time** refuses votes from that time on and is closed by a background check (every 5 s),
  recorded at the scheduled time; the next stage opens as usual.
- **Teams** can be edited (add, remove, reorder) only while the first stage is Open. The teams of a later stage can
  be changed among the previous stage's teams (wildcard, withdrawal) while it is Open.
- **Criteria** belong to a jury stage. Name, description and weight can be edited until the stage closes
  (also before it opens). Adding, removing and changing score ranges is only possible until the stage is
  Running.
- A contest (open or ended) can be **deleted**, together with its teams, stages, criteria, jurors and votes. Its
  jurors' devices go back to the pairing screen.
- **Duplicate** copies the name (+ " (copy)") and the stages with their criteria and rules, not teams, jurors or
  votes. The copy is open.
- A juror can only be added to an open jury stage that has at least one team and one criterion.

## Scoring

- Per team and criterion: average of the scores given by jurors who scored it.
- Team total = Σ (criterion weight × criterion average). Percent = total / Σ (weight × max score).
- Ranking: total descending. Equal totals share a rank (1, 1, 3).
- **Combined ranking:** a stage can count earlier stages with weights in % (adding up to 100; default: only the stage
  itself). Overall = Σ weight × the team's percent in each counted stage (0 % if it wasn't in it). The ranking, top N
  and "minimum %" use Overall; "minimum points" uses this stage's points.
- Missing votes: per juror × team, the number of unscored criteria.

## Onboarding (pairing)

1. A device without a valid juror cookie asks the server for a pairing code. The server creates a random
   8-character code (unambiguous alphabet) bound to the device's cookie. Any earlier code of that device stops working.
2. The device shows the code as text and as a QR code (URL `/admin/pair?code=…`).
3. The admin scans the QR code (camera in the app, or the phone's camera app opening the URL) or types the code,
   picks an open jury stage and enters a name. This always creates a **new** juror in that stage
   (two jury stages with the same people need two scans).
   A code expires after 24 hours (it can't be redeemed or picked up any more). Expired codes are deleted whenever
   a new code is requested. Code requests are rate-limited per IP address (default 30 per minute).
4. The device polls (2 s). Once the code has been redeemed it gets a juror cookie (valid 1 day) and can vote right away.
5. If the juror cookie is invalid, the juror was removed or the stage closed, the device shows a new pairing code.

## Jury UI (mobile first)

- Switch freely between all teams. The "now pitching" team (set by the admin) is selected when it changes.
- Tap a score to save it immediately. No "saving" indicator. **Only failed saves** are marked; the juror taps again.
- A juror sees only their own scores.
- Polls the ballot every 10 s (stage closed → pairing screen).

## Admin UI

- Sign-in through Keycloak (OIDC). Requires the role `juryvote-admin` (realm role or client role).
- Contests: list (open / archived), create, rename, edit teams, duplicate, delete. The contest page lists the
  stages with their status.
- Stage page: "now pitching" as one button per team (open stage; clicking the marked team again clears it),
  results (polls every 5 s while open: ranking, juror × team matrix with missing votes, per-team criterion details,
  CSV export), "Advances" preview of the rule (ties marked), jury list with "Scan juror", rename and remove (removes
  their votes), teams of an opened later stage, settings, criteria, "Close stage".
- Presentation (closed stages only), two modes: one team per slide from last rank to first, or all on one slide.
  The last stage shows the final ranking; earlier stages show only the advancing teams (alphabetically on the
  "all" slide). Scores can be shown or hidden. No polling.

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
