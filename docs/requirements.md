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

A contest is a sequence of **stages**: jury stages and public voting stages, each closed manually or at a set time;
closing one applies its advancement rule, and a stage can rank by combining earlier stages. A contest can be created
without stages.

- A contest is **open** as soon as it is created (no draft state). The admin UI creates it without stages; the
  first stage added on the contest page opens right away with all teams. (The API can also create the stages
  along with the contest; the first one then opens immediately.)
- **Stage status:** *Planned* (waits for the stage before it) → *Open* (the contest's current stage, no participants
  yet) → *Running* (at least one juror or voter) → *Closed*. Open and Running stages take jurors or voters and
  votes and can be closed; going from Open to Running locks the stage's structure (teams, criteria ranges or
  vote option points and counts, closing mode). Removing the last juror makes a jury stage Open again.
- Exactly one stage is current (Open or Running) at a time. **Closing** a stage applies its advancement rule (all teams / top N /
  minimum points / minimum %; teams tied at the cut-off all advance) and opens the next stage with those teams.
  Closing the last stage **ends** the contest.
- An ended contest is **archived**: read-only, results and presentations stay available, it can still be duplicated.
  Closed stages and ended contests can't be reopened. Juror cookies of a closed stage stop working.
- A stage's **kind** (jury / public) is chosen when it is created and never changes: when adding it on the
  contest page.
- **Stages** that haven't opened can be added, reordered and deleted on the contest page. On the stage page: name,
  advancement rule and weights can change until the stage closes; the closing mode (manually / at a fixed time in
  the future) only while it is Planned or Open.
- A stage with a **closing time** refuses votes from that time on and is closed by a background check (every 5 s),
  recorded at the scheduled time; the next stage opens as usual.
- **Teams** can be edited (add, remove, reorder) only while the first stage is Open. The teams of a later stage can
  be changed among the previous stage's teams (wildcard, withdrawal) while it is Open.
- **Criteria** belong to a jury stage. Name, description and weight can be edited until the stage closes
  (also before it opens). Adding, removing and changing score ranges is only possible until the stage is
  Running.
- A contest (open or ended) can be **deleted**, together with its teams, stages, criteria, vote options, jurors,
  voters, access codes and votes. Its
  jurors' devices go back to the screen that asks them to scan a QR code.
- **Duplicate** copies the name (+ " (copy)") and the stages with their criteria, vote options, result visibility and
  rules, not teams, jurors, voters or votes. The copy is open.
- Jurors can only join an open jury stage that has at least one team and one criterion.

## Scoring

Jury stages (public stages: see Public voting):

- Per team and criterion: average of the scores given by jurors who scored it.
- Team total = Σ (criterion weight × criterion average). Percent = total / Σ (weight × max score).
- Ranking: total descending. Equal totals share a rank (1, 1, 3).
- **Combined ranking:** a stage can count earlier stages with weights in % (adding up to 100; default: only the stage
  itself). Overall = Σ weight × the team's percent in each counted stage (0 % if it wasn't in it). The ranking, top N
  and "minimum %" use Overall; "minimum points" uses this stage's points.
- Missing votes: per juror × team, the number of unscored criteria.

## Joining a stage (QR code)

Jury devices and the devices that issue public voting codes join the same way, without accounts:

1. On the page of an open stage the admin shows a QR code ("Jurymitglied verbinden" on jury stages, "Gerät
   verbinden" on public stages). It holds a one-time link `/i/<token>` (132 bit).
2. The device that opens it joins the stage; the stage's kind decides what it becomes:
   - **Jury stage:** a new juror with a juror cookie (valid one day, not sliding), straight to the ballot (`/jury`;
     the start page `/` leads to the admin sign-in). The juror
     gets a default name, the first free "Jurymitglied n" of the stage. Only admins see names (the device shows none);
     they can rename jurors. Two jury stages with the same people need two scans.
   - **Public stage:** an issuer device, see Public voting.
3. Each link works once: of two devices opening it at once, one joins. After a device has joined, the page shows a
   new link. Unused links expire after 15 minutes (the page replaces its link after 10, so the one shown stays valid
   while the page polls every 2 s) and when the QR code is hidden. Opening links is rate-limited per IP address
   (default 300 per minute).
4. A device that already belongs to the link's stage (juror or issuer) and opens a link of that stage again keeps its
   cookie without using the link up. A juror of another stage, or a removed juror, becomes a new juror.
5. A jury stage shows no QR code until it has teams and criteria.
6. If the juror cookie is invalid, the juror was removed or the stage closed, the device asks to scan a QR code:
   with the phone's camera app, or with "QR-Code scannen" on `/jury` (the browser's camera, HTTPS only; it accepts
   `/i/<token>` from any host and joins like opening the link).

## Jury UI (mobile first)

- Switch freely between all teams. The "now pitching" team (set by the admin) is selected when it changes.
- Tap a score to save it immediately. No "saving" indicator. **Only failed saves** are marked: the criterion shows an
  error bar ("Bewertung 4 nicht gespeichert: …") with "Erneut versuchen" when a retry can help (see Errors); tapping
  a score again works too.
- A juror sees only their own scores.
- The screen stays on while the ballot is shown (Screen Wake Lock, see QR codes).
- Polls the ballot every 10 s (stage closed → "scan a QR code" screen). A poll doesn't overwrite a score that is still being
  saved or was tapped or saved after the poll started (its answer may predate the change).

## Public voting

- **Issuer devices:** a device that joins a public stage through its QR code (see Joining a stage) gets an issuer
  cookie for that stage (valid for exactly one day, not sliding) and goes straight to the issuing screen. The page
  shows how many devices joined in the last 24 h. Devices issue codes only for their stage and can't use any admin API; admins can issue codes for every stage
  ("Codes ausgeben" on the contest list and the stage page). There are no issuer accounts or Keycloak roles.
- **Issuing:** `/issue/<stage>` fills the screen with 1, 2 or 4 QR codes (no tile numbers)
  (`?tiles=4` presets the layout; otherwise the last one used on the device). Each tile shows its own single-use code;
  when it is redeemed, only that tile changes. Codes have 132 bit, belong to one screen (a random id per browser tab)
  and tile, and expire when their tile is dropped from the layout or the stage closes. The screen polls every 2 s
  (no countdown) and shows how many of its codes were redeemed. A device whose cookie has expired, or that never
  joined, sees a message to scan the stage page's QR code.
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
  "Danke fürs Abstimmen!".
- **Scoring:** points per team = Σ points of the options given; % = share of the best team's points (used for
  combined rankings and "minimum %").
- Vote options: names can change until the stage closes; points, counts and the set of options only until the first
  voter. A public stage starts with the default options.

## Admin UI

- Sign-in through Keycloak (OIDC). Requires the role `juryvote-admin` (realm role or client role).
- Contests: list (open / archived), create (name only), rename, edit teams, duplicate, delete.
  The contest page lists the stages with their status.
- Stage page, from the top:
  - **Header:** contest link, title with previous/next stage, status line; buttons ("Codes ausgeben" on the current
    public stage, CSV export, presentation once closed, "Close stage" on the current stage). The poll indicator
    (results every 5 s while the stage is current) always sits at the right end of the title line; the buttons go
    between title and indicator if they fit, otherwise on the next line.
  - **Teams of the stage** first, as one toggle button per team: the first thing to decide on an opened later stage
    (changeable while it is Open, see Contest lifecycle; hidden once closed).
  - **Settings:** editable until the stage closes, then shown read-only.
  - Only while **running or closed** (before that there is nothing to show): "now pitching" as one button per team
    (current stage only; clicking the marked team again clears it), statistics, the ranking with the "Advances"
    preview of the rule (ties marked); jury stages add the juror × team matrix with missing votes and per-team
    criterion details, public stages show option counts per team in the ranking.
  - Jury stages end with the **criteria**, then the **jury** list ("Scan juror", rename, remove: removes their
    votes). Public stages end with the **vote options**, then the issuer QR code ("Gerät verbinden", on the current
    stage). Setup comes first because jurors and devices can only join once it is done.
  - Editors keep unsaved input while the page polls and while another section is saved.
- Frontend structure: `StageView.vue` loads the stage and shows `stage/JuryStage.vue` or `stage/PublicStage.vue`;
  sections that differ only in texts (header, settings, "now pitching", statistics, ranking, teams) are shared
  components in `stage/`, the rest belongs to one kind.
- Presentation (closed stages only), two modes: one team per slide from last rank to first, or all on one slide.
  The last stage shows the final ranking; earlier stages show only the advancing teams (alphabetically on the
  "all" slide). Scores can be shown or hidden. No polling.

## QR codes

All QR codes (the join QR code on the stage page, issuing screen) use the component `QrCode`: dark on white. While any
QR code or the jury ballot is shown, the screen stays on (Screen Wake Lock API through `wakeLock.ts`; needs HTTPS or
localhost, taken again when the page becomes visible). A join QR code whose refresh failed fades out instead of
showing an error, and comes back with the next successful refresh. Web pages can't change the screen brightness; the white background is the brightest a page can be.

## Polling

Every polling screen shows a countdown. Clicking it refreshes immediately and restarts the countdown.
Rule: intervals below 5 seconds poll in the background without a countdown (currently the join QR code on the stage
page and the issuing screen, 2 s).

## Errors and loading

- Every request except polls shows its failure in an error bar (`ErrorBar`) where it happened: the page, the section
  or the criterion. Polls fail silently and try again at the next interval.
- **Loading** a page or list always offers "Erneut versuchen"; while it loads, a loading bar (`LoadingBar`) is shown.
- **Saving** offers "Erneut versuchen" only when a retry can help: connection errors and timeouts, 408, 429 and server
  errors (`canRetry` in `api.ts`). Refused input (e.g. 400, 409) shows the server's message without a retry. A
  failure stays visible while it is retried.
- Save buttons are disabled from the click until the save and the reload after it are done, including retries.

## Technical

- Backend: F#, ASP.NET Core Web API with controllers, .NET 10.
- Database: SQLite with Dapper. Numbered DDL scripts (`src/JuryVote.Data/Sql/NNNN_name.sql`) are embedded and applied
  in order at startup; applied versions are recorded in `schema_version`.
- Core logic (`JuryVote.Core`): pure scoring, plus services that depend on small, specific interfaces and on `TimeProvider`.
  Controllers only translate HTTP ↔ service calls. No `IOptions`.
- Auth: policies `Admin` (Keycloak bearer access token; role claim from the token), `Issuer` (admin
  bearer, or issuer cookie; the controller checks the device's stage),
  `Juror` (juror cookie + a database check that the juror exists and the contest is open) and `Voter`
  (voter cookie; the services check the stage).
  Admin sign-in is Keycloak OIDC in the browser; the API itself is bearer-only for admins. Admin sessions
  used to be app-issued cookies and became Keycloak bearer tokens; juror/voter/issuer remain app-issued
  session cookies, because those devices have no accounts. Their tickets (claims: juror id, voter id,
  issuer stage) are encrypted and signed with the Data Protection key ring (`DataProtection:KeysPath`,
  `/data/keys` in Docker): losing the keys resets every device session, leaking them lets anyone forge
  device roles.
  CSRF: a required `X-JuryVote` header on unsafe API requests (same-origin cookies add SameSite).
- MCP: the API serves the admin tools natively at `POST /mcp` (JSON-RPC 2.0, MCP streamable HTTP,
  stateless) behind the same `Admin` policy; tool handlers call the services in process. Agents
  authenticate with OAuth PKCE (public client `juryvote-mcp`; see `mcp/README.md`).
- API requests from the frontend time out after 15 s and then count as connection errors.
- **Concurrency:** a vote is written by one statement that also checks the limits (one vote per voter and team by
  primary key; an option on at most its count of teams; the stage open and before its closing time), so parallel
  requests can't exceed them. Closing takes the write lock first and counts who advances under it: every vote is
  either counted or refused. Tested with parallel requests on a database file (`RaceTests.fs`).
- Frontend: Vue 3 + TypeScript + Vite, no component library. In production the API serves it.
- **Language:** every text on the website is German (Austrian formats: `de-AT` dates and decimal commas), without
  addressing people as "du" or "Sie" (impersonal or passive: "Die Kriterien können schon vorbereitet werden."): all
  screens, the error messages from the API and default names ("Jurybewertung", "(Kopie)"). The Keycloak sign-in
  page of the dev realm is German, with Keycloak's own texts. Terms: Wettbewerb, Phase, Jurybewertung / Publikumsvoting, Jurymitglied,
  Abstimmende, Stimmoption, Kriterium. The CSV export uses semicolons and decimal commas (German Excel). Code,
  comments and these docs stay English.
- Tests: Expecto (scoring, plus services against in-memory SQLite).
