# JuryVote end-to-end acceptance test

A single serial Playwright suite that walks the full contest lifecycle against the real stack:
fresh database, chaos engineering on, real browser contexts for admin, jury and visitor devices —
the admin context signs in through Keycloak's actual login form, exactly like a human organizer.

## Run

```sh
cd tests/e2e
npm install        # once
npx playwright test
```

Requires the Docker infrastructure the app normally runs against (API :5080, Vite UI :5173,
Keycloak :8080). `globalSetup.ts` stops the API, deletes `data/juryvote.db`, restarts it with a
fresh database and chaos enabled, waits for the frontend, and verifies the organizer's direct grant
(the API client's token) — every run starts from a clean slate, so the suite is repeatable back to
back. Services are left running afterwards for inspection.

## What it covers (tests/acceptance.spec.ts, serial mode)

1. **Contest creation** — six teams, four phases in order (jury, public, public, jury).
2. **Phase 1 (jury)** — three criteria with varied weights/ranges, top-4 advancement rule,
   three jurors (complete / partial / no votes), close via UI, presentation walkthrough,
   ended-screen checks on juror devices.
3. **Phase 2 (public)** — three vote options with per-voter count limits, `minPoints` rule,
   fixed closing time → automatic close by the stage closer, visitor result screens
   (results public), presentation.
4. **Phase 3 (public)** — two options, `minPercent` rule (share-of-best semantics), manual
   close, results hidden from voters, presentation.
5. **Phase 4 (jury, final)** — combined weights across all four phases (30/30/20/20),
   close ends the contest (archived), final presentation.

Visitor codes are issued through the admin API and redeemed at `/v/<code>` in separate browser
contexts; jurors join through the real one-time QR join links.

## Chaos tolerance

The chaos layer (delay/error/abort/lost-response rates) is deliberately on. Consequences for
assertions, already handled in the spec:

- All UI mutations go through retry helpers (`performUntil`, `openUntil`) that click through the
  error bar; API verification uses the chaos-tolerant client in `helpers/api.ts`.
- Juror counts are asserted with `>=`: a chaos-dropped join response consumes the single-use
  token without the device getting its cookie, so re-joins can leave orphan juror rows. Vote
  totals stay exact (composite primary keys → upsert semantics).
- The presentation walkthrough paces each arrow-key press by waiting for the slide title to
  actually change (the `<Transition mode="out-in">` keeps the outgoing slide in the DOM).

## Layout

- `globalSetup.ts` / `globalTeardown.ts` — fresh DB, chaos on, service startup, grant check.
- `helpers/` — `api.ts` (chaos-tolerant API client, re-authenticates on 401), `keycloak.ts`
  (direct grant + the real browser form login), `services.ts` (startup/health),
  `state.ts` (contexts, admin identity), `ui.ts` (retry helpers).
- `tests/acceptance.spec.ts` — the five serial lifecycle tests.
