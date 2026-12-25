# JuryVote – Requirements

Web app in which jury members score consecutive pitches on several weighted criteria.
Several contests can run in parallel.

## Domain

| Entity | Fields |
|---|---|
| Contest | name, created at, ended at (null = open) |
| Team | title (e.g. product name), subtitle (e.g. team members), pitch order; belongs to the contest |
| Stage | contest, position, name, kind (jury / public), advancement rule, closing time, opened/closed at, "now pitching" team, result visibility (public stages) |
| Stage team | the teams of a stage (all teams for stage 1, the advancing teams for later stages) |
| Criterion | name, description, weight (> 0), min score, max score (whole numbers), order; belongs to a jury stage |
| Juror | name, stage |
| Vote | juror × team × criterion → score |
| Vote option | public stage: name, points, how many teams a voter can give it (e.g. Favorit 1 point × 3, Topfavorit 2 points × 1) |
| Voter | anonymous visitor of a public stage, known only by their cookie |
| Public vote | voter × team → option (one option per team and voter) |
| Access code | single-use code shown as a QR code on an issuing screen tile; redeeming it creates a voter |

## Contest lifecycle

A contest is a sequence of **stages** (see `docs/plan-stages.md`): jury stages and public voting stages,
closing (manual or timed), advancement, combined rankings. A contest created without stages gets one jury stage, "Jury vote".

- A contest is **open** as soon as it is created (no draft state); its first stage opens with it.
- **Stage status:** *Planned* (waits for the stage before it) → *Open* (the contest's current stage, no participants
  yet) → *Running* (at least one juror or voter) → *Closed*. Open and Running stages take jurors or voters and
  votes and can be closed; going from Open to Running locks the stage's structure (kind, teams, criteria ranges or
  vote option points and counts, closing mode). Removing the last juror makes a jury stage Open again.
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
- A contest (open or ended) can be **deleted**, together with its teams, stages, criteria, vote options, jurors,
  voters, access codes and votes. Its
  jurors' devices go back to the pairing screen.
- **Duplicate** copies the name (+ " (copy)") and the stages with their criteria, vote options, result visibility and
  rules, not teams, jurors, voters or votes. The copy is open.
- A juror can only be added to an open jury stage that has at least one team and one criterion.

## Scoring

Jury stages (public stages: see Public voting):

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
- Polls the ballot every 10 s (stage closed → pairing screen). A poll doesn't overwrite a score that is still being
  saved or was tapped or saved after the poll started (its answer may predate the change).

## Public voting

- **Issuing** (role `juryvote-publicvotingaccesscodeissuer`, configurable as `Keycloak:IssuerRole`; admins don't have
  it by default): `/issue` lists the open public stages, `/issue/<stage>` fills the screen with 1, 2 or 4 QR codes (no tile numbers)
  (`?tiles=4` presets the layout; otherwise the last one used on the device). Each tile shows its own single-use code;
  when it is redeemed, only that tile changes. Codes have 132 bit, belong to one screen (a random id per browser tab)
  and tile, and expire when their tile is dropped from the layout or the stage closes. The screen polls every 2 s
  (no countdown) and shows how many of its codes were redeemed. Issuers can't use any admin API. Admins who also
  have the role see "Issue codes" links on the contest list and the stage page.
- **Redeeming:** the QR code opens `/v/<code>`; the page redeems it with a POST (rate-limited per IP, default
  300/min: visitors share the venue's IP) and continues at `/v`. The server creates a voter and sets the voter
  cookie (until closing time + 1 h, or 1 day without a closing time). A phone that already votes in that stage keeps
  its voter and the code stays unused. A lost cookie can't be recovered; its votes stay counted.
  If the code is unknown or already used (e.g. two visitors scanned the same tile), or the phone has no voter yet, the
  page offers "Neuen QR-Code scannen": the same camera scanner as for jurors (shared component `QrCamera`) reads the
  tile's next code and redeems it. Without a camera (it needs HTTPS) it tells the visitor to use the phone's camera app.
- **Voting screen:** stage name, the closing time ("Abstimmung endet um 17:00 · noch 12 Min.") if set,
  remaining votes per option, one card per team with one button per option (tap the selected option again to remove
  it; options with nothing left are disabled for other teams). The "now pitching" team is highlighted and scrolled to.
  Every tap is saved immediately; only failed saves are shown. All saves of a phone are sent one after another, so
  the server sees them in tap order (otherwise a removal could arrive after a new vote elsewhere, which the server
  would refuse as one too many). The server enforces the counts atomically and refuses votes from the closing time
  on.
- **Bad network:** a failed save is undone on screen, marked "Nicht gespeichert", and the ballot is reloaded. If the
  save reached the server after all (only the response was lost), the mark disappears once the server confirms it.
  Polls don't overwrite teams with a save in flight or touched since the poll started. Errors while redeeming that a
  retry can fix (connection, server error, rate limit) offer "Erneut versuchen". Tested in headless Firefox against
  the chaos middleware (delays, errors, dropped connections, lost responses): after settling, the screen always
  matched the server and no option was used more often than allowed. No double-tap zoom (`touch-action: manipulation`;
  the jury ballot too). Polls every 10 s.
- **After closing:** the screen shows the stage's ranking with points if the stage's result is public, otherwise
  "Danke für deine Stimmen!".
- **Scoring:** points per team = Σ points of the options given; % = share of the best team's points (used for
  combined rankings and "minimum %").
- Vote options: names can change until the stage closes; points, counts and the set of options only until the first
  voter. The kind of a stage can change until it is running; a stage that becomes public gets the default options.

## Admin UI

- Sign-in through Keycloak (OIDC). Requires the role `juryvote-admin` (realm role or client role).
- Contests: list (open / archived), create, rename, edit teams, duplicate, delete. The contest page lists the
  stages with their status.
- Stage page: "now pitching" as one button per team (open stage; clicking the marked team again clears it),
  results (polls every 5 s while open: ranking, juror × team matrix with missing votes, per-team criterion details,
  CSV export), "Advances" preview of the rule (ties marked), jury list with "Scan juror", rename and remove (removes
  their votes), teams of an opened later stage, settings, criteria, "Close stage". Public stages show voter
  statistics, option counts per team and the vote options instead of the jury sections, plus "Issue codes" for
  issuers.
- Presentation (closed stages only), two modes: one team per slide from last rank to first, or all on one slide.
  The last stage shows the final ranking; earlier stages show only the advancing teams (alphabetically on the
  "all" slide). Scores can be shown or hidden. No polling.

## QR codes

All QR codes (jury pairing screen, issuing screen) use the component `QrCode`: dark on white, and while any QR code
is shown the screen stays on (Screen Wake Lock API; needs HTTPS or localhost, taken again when the page becomes
visible). Web pages can't change the screen brightness; the white background is the brightest a page can be.

## Polling

Every polling screen shows a countdown. Clicking it refreshes immediately and restarts the countdown.
Rule: intervals below 5 seconds poll in the background without a countdown (currently the jury pairing screen and
the issuing screen, 2 s).

## Technical

- Backend: F#, ASP.NET Core Web API with controllers, .NET 10.
- Database: SQLite with Dapper. Numbered DDL scripts (`src/JuryVote.Data/Sql/NNNN_name.sql`) are embedded and applied
  in order at startup; applied versions are recorded in `schema_version`.
- Core logic (`JuryVote.Core`): pure scoring, plus services that depend on small, specific interfaces and on `TimeProvider`.
  Controllers only translate HTTP ↔ service calls. No `IOptions`.
- Auth: cookie-based with policies `Admin` (admin cookie + role claim), `Issuer` (admin cookie + issuer role claim),
  `Juror` (juror cookie + a database check that the juror exists and the contest is open) and `Voter` (voter cookie;
  the services check the stage).
  CSRF: SameSite cookies plus a required `X-JuryVote` header on unsafe API requests.
- API requests from the frontend time out after 15 s and then count as connection errors.
- **Concurrency:** a vote is written by one statement that also checks the limits (one vote per voter and team by
  primary key; an option on at most its count of teams; the stage open and before its closing time), so parallel
  requests can't exceed them. Closing takes the write lock first and counts who advances under it: every vote is
  either counted or refused. Tested with parallel requests on a database file (`RaceTests.fs`).
- Frontend: Vue 3 + TypeScript + Vite, no component library. In production the API serves it.
- **Language:** every text on the website is German (Austrian formats: `de-AT` dates and decimal commas), addressing
  people with "du": all screens, the error messages from the API, default names ("Jurybewertung", "(Kopie)") and the
  Keycloak sign-in page of the dev realm. Terms: Wettbewerb, Phase, Jurybewertung / Publikumsvoting, Jurymitglied,
  Abstimmende, Stimmoption, Kriterium. The CSV export uses semicolons and decimal commas (German Excel). Code,
  comments and these docs stay English.
- Tests: Expecto (scoring, plus services against in-memory SQLite).
