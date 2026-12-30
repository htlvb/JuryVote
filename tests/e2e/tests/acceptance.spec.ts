/**
 * Acceptance run: one contest, four phases (jury → public → public → jury), driven through the real UI.
 *
 * Everything the audience and jury see is exercised in real browser contexts: jurors join via the QR join
 * link (/i/<token>), visitors redeem public codes (/v/<code>), the organizer closes phases, runs the
 * presentation, and the post-close screens are checked. Chaos engineering is on, so every mutation goes
 * through `performUntil` (retry-aware) and every expectation is confirmed through the chaos-tolerant API
 * client, which is the source of truth.
 *
 * Phase settings are deliberately varied:
 *  - Phase 1 (jury):   3 criteria (weights 2/1/1), advancement „Die besten N“ (top 4)
 *  - Phase 2 (public): 3 options (points 3/2/1 with per-voter count limits), publicResults=true,
 *                      advancement „Mindestens N Punkte“, closesAt = fixed time → auto-close by StageCloser
 *  - Phase 3 (public): 2 options, publicResults=false, advancement „Mindestens N %“, manual close
 *  - Phase 4 (jury):   2 criteria, weights across all four phases (30/30/20/20), final close ends the contest
 */

import { test, expect } from '@playwright/test'
import type { Browser, BrowserContext, Page } from '@playwright/test'
import { adminApi, adminContext, deviceContext } from '../helpers/state'
import { UI, clickErrorRetries, performUntil, setDateTimeLocal, uiContestId, waitFor } from '../helpers/ui'

// ---------------------------------------------------------------------------
// Scenario data
// ---------------------------------------------------------------------------

const RUN_ID = `${Date.now().toString(36)}`
const CONTEST_NAME = `Abend der Ideen ${RUN_ID}`

/**
 * Which of the same-named contests to keep when chaos duplicated the create: the one the UI edits — its URL
 * is the ground truth (the contest list sorts newest-first, so `matches[0]` is the duplicate, not the UI's
 * contest; deleting the UI's contest cascades its teams and stages away). Falls back to the lowest id.
 */
function keptContestId(page: Page, matches: { id: number }[]): number {
  const uiId = uiContestId(page)
  return uiId !== undefined && matches.some((c) => c.id === uiId) ? uiId : Math.min(...matches.map((c) => c.id))
}

const TEAMS = [
  { title: 'Sonnenblume', subtitle: 'Ann & Bob' },
  { title: 'Nordstern', subtitle: 'Cem & Didem' },
  { title: 'Feuerwerk', subtitle: 'Efe & Gul' },
  { title: 'Wasserfall', subtitle: 'Hatice & Inter' },
  { title: 'Berggeist', subtitle: 'Jo & Kim' },
  { title: 'Donnerschlag', subtitle: 'Lex & Mira' },
]

const PHASE1_CRITERIA = [
  { name: 'Innovation', description: 'Neuheitswert der Idee', weight: 2, min: 0, max: 5 },
  { name: 'Präsentation', description: '', weight: 1, min: 1, max: 5 },
  { name: 'Kostümierung', description: 'Aufwand und Wirkung', weight: 1, min: 0, max: 10 },
]

const PHASE2_OPTIONS = [
  { name: 'Favorit', points: 3, count: 2 },
  { name: 'Support', points: 2, count: 4 },
  { name: 'Mitläufer', points: 1, count: 6 },
]

const PHASE3_OPTIONS = [
  { name: 'Publikumsliebling', points: 5, count: 1 },
  { name: 'Dabei gewesen', points: 1, count: 5 },
]

const PHASE4_CRITERIA = [
  { name: 'Gesamteindruck', description: '', weight: 1, min: 0, max: 10 },
  { name: 'Zukunftsfähigkeit', description: 'Ist die Idee langfristig tragfähig?', weight: 3, min: 1, max: 5 },
]

// ---------------------------------------------------------------------------
// Shared state (single worker, serial file → module scope is enough)
// ---------------------------------------------------------------------------

const S: {
  browser?: Browser
  adminContext?: BrowserContext
  adminPage?: Page
  contestId?: number
  stageIds: number[]
  joinTokens: Record<string, string>
  deviceContexts: BrowserContext[]
  voterCodes: string[]
} = { stageIds: [], joinTokens: {}, deviceContexts: [], voterCodes: [] }

async function contest(): Promise<any> {
  return adminApi.get(`/api/admin/contests/${S.contestId}`)
}

async function stage(stageId: number): Promise<any> {
  return adminApi.get(`/api/admin/stages/${stageId}`)
}

test.describe.configure({ mode: 'serial' })

test.beforeAll(async ({ browser }) => {
  S.browser = browser
})

test.afterAll(async () => {
  for (const context of S.deviceContexts) await context.close().catch(() => undefined)
  await S.adminContext?.close().catch(() => undefined)
})

test('creates the contest with six teams and four phases', async () => {
  const context = await adminContext(S.browser!)
  S.adminContext = context
  const page = await context.newPage()
  S.adminPage = page
  page.on('dialog', (d) => void d.accept())

  await page.goto(`${UI}/admin`)
  await expect(page.locator('a.brand')).toBeVisible()

  // Create the contest through the list form.
  await performUntil(
    page,
    async () => {
      await page.fill('input[placeholder="Name des neuen Wettbewerbs"]', CONTEST_NAME)
      await page.click('button.primary:has-text("Wettbewerb anlegen")')
      await page.waitForURL(/\/admin\/contests\/\d+/, { timeout: 15_000 })
    },
    async () => {
      const list = (await adminApi.get('/api/admin/contests')) as any[]
      const matches = list.filter((c) => c.name === CONTEST_NAME)
      if (matches.length === 0) throw new Error('contest not created')
      // Chaos may duplicate the create on a lost response: keep the one the UI edits.
      const keepId = keptContestId(page, matches)
      for (const other of matches) if (other.id !== keepId) await adminApi.delete(`/api/admin/contests/${other.id}`)
      S.contestId = keepId
    },
  )

  await openUntil(
    page,
    `${UI}/admin/contests/${S.contestId}`,
    async () => (await page.locator('button:has-text("+ Team hinzufügen")').count()) > 0,
    'contest edit page',
  )

  // Six teams, in pitch order.
  for (let i = 0; i < TEAMS.length; i++) await page.click('button:has-text("+ Team hinzufügen")')
  const rows = page.locator('li.editor-row')
  await expect(rows).toHaveCount(TEAMS.length)
  for (let i = 0; i < TEAMS.length; i++) {
    await rows.nth(i).locator('input[placeholder="Name (z. B. Produktname)"]').fill(TEAMS[i].title)
    await rows.nth(i).locator('input[placeholder="Untertitel (z. B. Teammitglieder)"]').fill(TEAMS[i].subtitle)
  }
  await performUntil(
    page,
    () => page.click('button.primary:has-text("Teams speichern")'),
    async () => {
      const c = await contest()
      expect(c.teams).toHaveLength(TEAMS.length)
      expect(c.teams.map((t: any) => t.title)).toEqual(TEAMS.map((t) => t.title))
    },
  )

  // Four phases: jury, public, public, jury.
  const plannedStages = [
    { name: 'Jury Vorentscheidung', kind: 'Jurybewertung' },
    { name: 'Publikumsvoting I', kind: 'Publikumsvoting' },
    { name: 'Publikumsvoting II', kind: 'Publikumsvoting' },
    { name: 'Finale Jury', kind: 'Jurybewertung' },
  ]
  for (const planned of plannedStages) {
    await performUntil(
      page,
      async () => {
        await page.fill('input[placeholder="Name einer neuen Phase (z. B. Finale)"]', planned.name)
        await page.selectOption('select[aria-label="Art"]', { label: planned.kind })
        await page.click('button:has-text("Phase hinzufügen")')
      },
      async () => {
        const c = await contest()
        const matches = c.stages.filter((s: any) => s.name === planned.name)
        if (matches.length === 0) throw new Error(`stage ${planned.name} missing`)
        for (const extra of matches.slice(1)) await adminApi.delete(`/api/admin/contests/${S.contestId}/stages/${extra.id}`)
        const kept = (await contest()).stages.find((s: any) => s.name === planned.name)
        expect(kept.kind).toBe(planned.kind === 'Jurybewertung' ? 'jury' : 'public')
      },
    )
  }

  // Chaos can duplicate a create on a lost response — and a duplicate can land *after* the per-step
  // verification passed (the delayed request was still in flight). Reconcile once more, with a settle
  // period so a late landing shows up before the test moves on.
  await waitFor(
    async () => {
      const list = (await adminApi.get('/api/admin/contests')) as any[]
      const matches = list.filter((c) => c.name === CONTEST_NAME)
      if (matches.length === 0) return false
      // Same pinning as above: a duplicate may have landed late (a chaos-delayed create still in flight).
      const keepId = keptContestId(page, matches)
      for (const other of matches) if (other.id !== keepId) await adminApi.delete(`/api/admin/contests/${other.id}`)
      S.contestId = keepId

      const c = await contest()
      const first = new Map<string, any>()
      for (const s of c.stages) if (!first.has(s.name)) first.set(s.name, s)
      for (const s of c.stages) {
        if (first.get(s.name).id !== s.id) await adminApi.delete(`/api/admin/contests/${S.contestId}/stages/${s.id}`)
      }

      await new Promise((r) => setTimeout(r, 4000)) // settle: a delayed create may still land
      const after = await contest()
      const names = after.stages.map((s: any) => s.name)
      return names.length === 4 && new Set(names).size === 4 && names.every((n: string, i: number) => n === plannedStages[i].name)
    },
    'one contest with four distinct phases',
    120_000,
  )

  S.stageIds = (await contest()).stages.map((s: any) => s.id)
  expect(S.stageIds).toHaveLength(4)
})

// ---------------------------------------------------------------------------
// helpers for participant devices
// ---------------------------------------------------------------------------

/**
 * Joins a jury-stage device through the real UI (/i/<token> → /jury). Join tokens are single-use, and a
 * chaos-dropped response can consume one without the device seeing it, so every attempt fetches a fresh
 * token; the API juror count is the source of truth for “joined”.
 */
async function joinJuryDevice(stageId: number, expectedJurors: number): Promise<Page> {
  const context = await deviceContext(S.browser!)
  S.deviceContexts.push(context)
  const page = await context.newPage()
  await performUntil(
    page,
    async () => {
      const link = (await adminApi.put(`/api/admin/stages/${stageId}/join-link`)) as { token: string }
      await page.goto(`${UI}/i/${link.token}`)
    },
    async () => {
      await page.waitForURL('**/jury', { timeout: 10_000 })
      await expect(page.locator('nav.teams button.chip').first()).toBeVisible({ timeout: 15_000 })
      const s = await stage(stageId)
      // >= not ==: a chaos-dropped join response consumes the token without the device seeing the cookie,
      // so a re-join with a fresh token can leave an extra (orphan) juror row behind. The device's own
      // ballot (chips visible) proves it joined; the vote totals below stay exact (composite PK upserts).
      expect(s.jurors.length).toBeGreaterThanOrEqual(expectedJurors)
    },
  )
  return page
}

const CHAOS_RETRYABLE = new Set([408, 429, 500, 502, 503, 504])

/**
 * A GET from a device's own session (its cookies), via the Vite proxy. Chaos-injected failures
 * (5xx, 429, network errors) are retried until a deadline — the same semantics as the API client —
 * so callers can use the answer directly; deterministic failures (4xx other than 408/429) throw.
 */
async function deviceGet(page: Page, path: string): Promise<any> {
  const deadline = Date.now() + 120_000
  let last: unknown
  for (;;) {
    let retryable = false
    try {
      const res = await page.request.get(path)
      if (res.ok()) return await res.json()
      last = new Error(`GET ${path} → ${res.status()}`)
      retryable = CHAOS_RETRYABLE.has(res.status())
    } catch (e) {
      last = e // page.request throws on network failure: retryable, like the API client
      retryable = true
    }
    if (!retryable || Date.now() > deadline) throw last
    await new Promise((r) => setTimeout(r, 500))
  }
}

/** The current device's jury votes, as the server stores them for this device's juror session. */
async function juryVotesForCurrentDevice(page: Page): Promise<any[]> {
  return (await deviceGet(page, '/api/jury/ballot')).votes
}

/** Selects a team on the jury ballot via its chip. */
async function selectTeamChip(page: Page, teamTitle: string): Promise<void> {
  await performUntil(
    page,
    () => page.locator('nav.teams button.chip').filter({ hasText: teamTitle }).first().click(),
    async () => {
      await expect(page.locator('nav.teams button.chip.active')).toHaveCount(1)
      await expect(page.locator('nav.teams button.chip.active')).toContainText(teamTitle)
    },
  )
}

/** Clicks a score button on the jury ballot; the server must store it for this device's juror. */
async function setScore(page: Page, teamTitle: string, criterionName: string, score: number): Promise<void> {
  await selectTeamChip(page, teamTitle)
  const group = page.locator(`div.scores[role=radiogroup][aria-label="${criterionName}"]`)
  await performUntil(
    page,
    () => group.getByRole('radio', { name: String(score), exact: true }).click(),
    async () => {
      await expect(group.getByRole('radio', { name: String(score), exact: true })).toHaveAttribute('aria-checked', 'true')
      // The server must agree; a chaos-dropped save reverts the optimistic state.
      const b = await deviceGet(page, '/api/jury/ballot')
      const team = b.teams.find((t: any) => t.title === teamTitle)
      const criterion = b.criteria.find((c: any) => c.name === criterionName)
      expect(team, `team ${teamTitle} on the ballot`).toBeTruthy()
      expect(criterion, `criterion ${criterionName} on the ballot`).toBeTruthy()
      const vote = b.votes.find((v: any) => v.teamId === team.id && v.criterionId === criterion.id)
      expect(vote?.score, `score for ${teamTitle} / ${criterionName}`).toBe(score)
    },
  )
}

/**
 * A visitor device for a public stage: redeems a freshly issued code at /v/<code> and waits until its ballot
 * loads. Every attempt uses a new code (a chaos-dropped redeem response consumes the code without the device
 * seeing it); a device that already votes keeps its cookie, so retries are safe.
 */
async function visitorDevice(stageId: number, screenId: string): Promise<Page> {
  const context = await deviceContext(S.browser!)
  S.deviceContexts.push(context)
  const page = await context.newPage()
  await performUntil(
    page,
    async () => {
      // Admins may issue codes for any stage through the issue API.
      const res = (await adminApi.put(`/api/issue/stages/${stageId}/screens/${screenId}`, { slots: 1 })) as any
      const code = res?.slots?.[0]?.code
      if (!code) throw new Error('no code issued')
      await page.goto(`${UI}/v/${code}`)
    },
    async () => {
      await expect(page.locator('ol.teams li.team').first()).toBeVisible({ timeout: 15_000 })
    },
  )
  return page
}

/** Gives a team an option on a voter device; the server must store it. */
async function voterVote(page: Page, teamTitle: string, optionName: string): Promise<void> {
  const team = page.locator('ol.teams li.team').filter({ has: page.locator('h2').filter({ hasText: teamTitle }) })
  const button = team.locator('button.option').filter({ hasText: optionName })
  await performUntil(
    page,
    async () => {
      // The app toggles: clicking a selected option removes the vote. A retry click would therefore undo
      // the vote the first click just stored, so only click while the option is not selected.
      if ((await button.getAttribute('aria-pressed')) === 'true') return
      await button.click()
    },
    async () => {
      await expect(button).toHaveAttribute('aria-pressed', 'true')
      const b = await deviceGet(page, '/api/public/ballot')
      const t = b.teams.find((x: any) => x.title === teamTitle)
      const o = b.options.find((x: any) => x.name === optionName)
      expect(t, `team ${teamTitle} on the voter ballot`).toBeTruthy()
      expect(o, `option ${optionName} on the voter ballot`).toBeTruthy()
      expect(b.votes.find((v: any) => v.teamId === t.id)?.optionId, `vote for ${teamTitle}`).toBe(o.id)
    },
  )
}

/** Removes a team's vote on a voter device (tapping the selected option again); the server must store null. */
async function voterUnvote(page: Page, teamTitle: string, optionName: string): Promise<void> {
  const team = page.locator('ol.teams li.team').filter({ has: page.locator('h2').filter({ hasText: teamTitle }) })
  const button = team.locator('button.option').filter({ hasText: optionName })
  await performUntil(
    page,
    async () => {
      // Same toggle as voterVote: only click while the option is selected, so a retry can't re-add the vote.
      if ((await button.getAttribute('aria-pressed')) === 'false') return
      await button.click()
    },
    async () => {
      await expect(button).toHaveAttribute('aria-pressed', 'false')
      const b = await deviceGet(page, '/api/public/ballot')
      const t = b.teams.find((x: any) => x.title === teamTitle)
      expect(t).toBeTruthy()
      expect(b.votes.find((v: any) => v.teamId === t.id), `no vote for ${teamTitle}`).toBeUndefined()
    },
  )
}

// ---------------------------------------------------------------------------
// admin form helpers (UI mutations, verified through the API)
// ---------------------------------------------------------------------------

function cardWith(page: Page, heading: RegExp): ReturnType<Page['locator']> {
  return page.locator('section.card').filter({ has: page.locator('h2').filter({ hasText: heading }) })
}

/**
 * Navigates to `url` and waits until `ready` holds, clicking chaos retry buttons in between: the app's pages
 * answer a failed initial load with an ErrorBar whose retry reloads the data.
 */
async function openUntil(page: Page, url: string, ready: () => Promise<boolean>, what: string): Promise<void> {
  await waitFor(
    async () => {
      if (!page.url().startsWith(url)) await page.goto(url).catch(() => undefined)
      if (await ready()) return true
      await clickErrorRetries(page)
      return false
    },
    what,
    120_000,
    1000,
  )
}

interface SettingsSpec {
  /** Advancement rule, or undefined to leave it. */
  rule?: 'all' | 'top' | 'minPoints' | 'minPercent'
  value?: number
  closing?: 'manual' | 'time'
  closesAt?: Date
  publicResults?: boolean
  /** Weights in form order (earlier stages, then this one); each must keep the sum at 100. */
  weights?: number[]
}

/**
 * Fills the „Einstellungen" card and saves it. The form only saves while dirty, so every run of `action`
 * re-fills; verification goes through the API.
 */
async function saveSettings(page: Page, stageId: number, spec: SettingsSpec): Promise<void> {
  const card = cardWith(page, /Einstellungen/)
  const fields = card.locator('fieldset.fields > label')
  await performUntil(
    page,
    async () => {
      if (spec.rule !== undefined) {
        await fields.filter({ hasText: /Wer kommt weiter/ }).locator('select').selectOption(spec.rule)
        if (spec.rule !== 'all' && spec.value !== undefined) {
          await fields.filter({ hasText: /Wer kommt weiter/ }).locator('input[aria-label="N"]').fill(String(spec.value))
        }
      }
      if (spec.closing !== undefined) {
        await fields.filter({ hasText: /Ende/ }).locator('select').selectOption(spec.closing)
        if (spec.closing === 'time' && spec.closesAt) {
          await setDateTimeLocal(page, card.locator('input[type="datetime-local"]'), spec.closesAt)
        }
      }
      if (spec.publicResults !== undefined) {
        await card.locator('label.check input[type="checkbox"]').setChecked(spec.publicResults)
      }
      if (spec.weights) {
        const rows = card.locator('fieldset.weights label.weight')
        expect(await rows.count(), 'weight rows').toBe(spec.weights.length)
        for (let i = 0; i < spec.weights.length; i++) {
          await rows.nth(i).locator('input[type="number"]').fill(String(spec.weights[i]))
        }
      }
      await card.locator('button.primary:has-text("Einstellungen speichern")').click()
    },
    async () => {
      const s = await stage(stageId)
      if (spec.rule !== undefined) expect(s.advancement.rule).toBe(spec.rule)
      if (spec.rule !== undefined && spec.rule !== 'all') expect(s.advancement.value).toBe(spec.value)
      if (spec.closing === 'manual') expect(s.closesAt).toBeNull()
      if (spec.closing === 'time' && spec.closesAt) {
        // The input has minute precision; compare the minute, not the instant.
        const got = new Date(s.closesAt as string)
        expect(localMinute(got)).toBe(localMinute(spec.closesAt))
      }
      if (spec.publicResults !== undefined) expect(s.publicResults).toBe(spec.publicResults)
      if (spec.weights) {
        const sum = s.weights.reduce((a: number, w: any) => a + w.weight, 0)
        expect(sum).toBeCloseTo(100, 1)
        expect(s.weights).toHaveLength(spec.weights.length)
      }
    },
  )
}

/** "YYYY-MM-DDTHH:mm" of a Date, for comparing a saved closing time at minute precision. */
function localMinute(d: Date): string {
  return new Date(d.getTime() - d.getTimezoneOffset() * 60_000).toISOString().slice(0, 16)
}

/** Fills the „Kriterien" card of a jury stage (adds rows as needed) and saves; the API is the source of truth. */
async function saveCriteria(
  page: Page,
  stageId: number,
  criteria: { name: string; description: string; weight: number; min: number; max: number }[],
): Promise<void> {
  const card = cardWith(page, /Kriterien/)
  await performUntil(
    page,
    async () => {
      // The row count may already match (a retry) or be one short (the add click was lost).
      const missing = criteria.length - (await card.locator('div.criterion').count())
      for (let i = 0; i < missing; i++) await card.locator('button:has-text("+ Kriterium hinzufügen")').click()
      const rows = card.locator('div.criterion')
      for (let i = 0; i < criteria.length; i++) {
        const row = rows.nth(i)
        await row.locator('input[placeholder^="Name"]').fill(criteria[i].name)
        await row.locator('textarea').fill(criteria[i].description)
        await row.locator('label').filter({ hasText: /Gewichtung/ }).locator('input').fill(String(criteria[i].weight))
        await row.locator('label').filter({ hasText: 'Min' }).locator('input').fill(String(criteria[i].min))
        await row.locator('label').filter({ hasText: 'Max' }).locator('input').fill(String(criteria[i].max))
      }
      await card.locator('button.primary:has-text("Kriterien speichern")').click()
    },
    async () => {
      const s = await stage(stageId)
      expect(s.criteria).toHaveLength(criteria.length)
      criteria.forEach((c, i) => {
        expect(s.criteria[i].name).toBe(c.name)
        expect(s.criteria[i].description).toBe(c.description)
        expect(s.criteria[i].weight).toBe(c.weight)
        expect(s.criteria[i].minScore).toBe(c.min)
        expect(s.criteria[i].maxScore).toBe(c.max)
      })
    },
  )
}

/** Fills the „Stimmoptionen" card of a public stage (adds/removes rows to match) and saves. */
async function saveOptions(
  page: Page,
  stageId: number,
  options: { name: string; points: number; count: number }[],
): Promise<void> {
  const card = cardWith(page, /Stimmoptionen/)
  await performUntil(
    page,
    async () => {
      // Match the row count first: add (up to 10) or remove (keep ≥ 2 is only enforced for the editor's
      // own structure rules; the server accepts any non-empty set).
      for (let guard = 0; guard < 12; guard++) {
        const rows = await card.locator('div.vote-option:not(.head)').count()
        if (rows === options.length) break
        if (rows < options.length) await card.locator('button:has-text("+ Stimmoption hinzufügen")').click()
        else await card.locator('div.vote-option:not(.head) button[title="Entfernen"]').last().click()
      }
      const rows = card.locator('div.vote-option:not(.head)')
      for (let i = 0; i < options.length; i++) {
        const row = rows.nth(i)
        await row.locator('input[aria-label="Name"]').fill(options[i].name)
        await row.locator('input[aria-label="Punkte"]').fill(String(options[i].points))
        await row.locator('input[aria-label="Teams pro abstimmender Person"]').fill(String(options[i].count))
      }
      await card.locator('button.primary:has-text("Stimmoptionen speichern")').click()
    },
    async () => {
      const s = await stage(stageId)
      expect(s.options).toHaveLength(options.length)
      options.forEach((o, i) => {
        expect(s.options[i].name).toBe(o.name)
        expect(s.options[i].points).toBe(o.points)
        expect(s.options[i].count).toBe(o.count)
      })
    },
  )
}

/**
 * Closes the current stage through the UI („Phase abschließen", last one: „& Wettbewerb beenden"; the native
 * confirm is accepted by the page's dialog handler) and verifies through the API that the stage is closed and
 * the expected follow-up state holds.
 */
async function closeStageViaUi(page: Page, stageId: number, verify: () => Promise<void>): Promise<void> {
  await performUntil(
    page,
    async () => {
      // Only click while the page still edits the intended stage. A successful close navigates to the next
      // stage, whose header carries an identical „Phase abschließen" button: a blind retry there would
      // close the wrong stage. (verify() can fail right after the click while the close is still in
      // flight, so the retry loop does run again — this guard is what makes it safe.)
      if (!new RegExp(`/admin/stages/${stageId}(?:[/?#]|$)`).test(page.url())) return
      await page.locator('button.danger').filter({ hasText: 'Phase abschließen' }).click()
    },
    verify,
    120_000,
  )
}

/** Walks a presentation: title slide, then every team slide (last rank first), then the „Alle" mode. */
async function walkPresentation(page: Page, stageId: number, expectedTitles: string[]): Promise<void> {
  await performUntil(
    page,
    async () => {
      await page.goto(`${UI}/admin/stages/${stageId}/presentation`)
    },
    async () => {
      // Title slide with the contest name.
      await expect(page.locator('.slide .contest')).toContainText(CONTEST_NAME, { timeout: 15_000 })
      // Start: first team slide (last rank first).
      await page.keyboard.press('ArrowRight')
      await expect(page.locator('.toolbar .counter')).toHaveText(`1 / ${expectedTitles.length}`)
      const seen: string[] = []
      let prevTitle: string | null = null
      for (let i = 0; i < expectedTitles.length; i++) {
        // The slides swap inside a <Transition mode="out-in">: the outgoing slide stays in the DOM until its
        // fade finishes, so reads taken right after a keypress see the stale title. Pace each press by waiting
        // for the displayed title to actually change (team titles are unique).
        if (prevTitle !== null) {
          await page.waitForFunction(
            (old: string) => {
              const el = document.querySelector('.slide .title')
              return el !== null && (el.textContent ?? '').trim() !== old
            },
            prevTitle,
            { timeout: 15_000 },
          )
        }
        await expect(page.locator('.slide .title')).toBeVisible()
        const title = (await page.locator('.slide .title').innerText()).trim()
        expect(expectedTitles).toContain(title)
        seen.push(title)
        prevTitle = title
        if (i < expectedTitles.length - 1) await page.keyboard.press('ArrowRight')
      }
      expect(new Set(seen)).toEqual(new Set(expectedTitles))
      // „Alle" mode shows every team on one slide; „P" reveals the scores.
      await page.keyboard.press('a')
      await expect(page.locator('.toolbar .counter')).toHaveText('Alle')
      const items = page.locator('.all-list li .all-title')
      await expect(items).toHaveCount(expectedTitles.length)
      await page.keyboard.press('p')
      await expect(page.locator('.all-list li .all-score').first()).toBeVisible()
      // Back to single mode (the counter restarts at the first slide), and „Beenden" returns to the stage page.
      await page.keyboard.press('a')
      await expect(page.locator('.toolbar .counter')).toHaveText(`1 / ${expectedTitles.length}`)
      await page.locator('.toolbar a:has-text("Beenden")').click()
      await page.waitForURL(`**/admin/stages/${stageId}`)
    },
    120_000,
  )
}

/** The team titles a stage's results say advance (open stage: „would advance if closed now"). */
async function advancingTitles(stageId: number): Promise<string[]> {
  const r = (await adminApi.get(`/api/admin/stages/${stageId}/results`)) as any
  return r.ranking.filter((t: any) => t.advances === true).map((t: any) => t.title)
}

// ---------------------------------------------------------------------------
// Phase 1 — jury: 3 criteria (weights 2/1/1), advancement „Die besten N" (top 4)
// ---------------------------------------------------------------------------

test('Phase 1 (jury): criteria, three jurors score, close with top-4 rule, presentation', async () => {
  const page = S.adminPage!
  const stage1 = S.stageIds[0]
  await openUntil(
    page,
    `${UI}/admin/stages/${stage1}`,
    async () => (await page.locator('h1').innerText().catch(() => '')).includes('Jury Vorentscheidung'),
    'phase 1 stage page',
  )

  // Three criteria with varied weights and score ranges.
  await saveCriteria(page, stage1, PHASE1_CRITERIA)

  // Advancement: „Die besten N" (4); closing stays manual.
  await saveSettings(page, stage1, { rule: 'top', value: 4, closing: 'manual' })

  // Three jurors join through the real one-time QR join link.
  const jurorA = await joinJuryDevice(stage1, 1)
  const jurorB = await joinJuryDevice(stage1, 2)
  const jurorC = await joinJuryDevice(stage1, 3)

  // Juror A: complete ballots for all six teams (strictly decreasing scores → a clear top 4).
  for (let i = 0; i < TEAMS.length; i++) {
    await setScore(jurorA, TEAMS[i].title, 'Innovation', 5 - i)
    await setScore(jurorA, TEAMS[i].title, 'Präsentation', 5)
    await setScore(jurorA, TEAMS[i].title, 'Kostümierung', 10 - i)
  }
  // Juror B: partial — two teams complete, a third team only on „Innovation".
  await setScore(jurorB, TEAMS[0].title, 'Innovation', 4)
  await setScore(jurorB, TEAMS[0].title, 'Präsentation', 4)
  await setScore(jurorB, TEAMS[0].title, 'Kostümierung', 8)
  await setScore(jurorB, TEAMS[1].title, 'Innovation', 3)
  await setScore(jurorB, TEAMS[1].title, 'Präsentation', 3)
  await setScore(jurorB, TEAMS[1].title, 'Kostümierung', 6)
  await setScore(jurorB, TEAMS[2].title, 'Innovation', 5)
  // Juror C never votes.

  // The server holds exactly 18 + 7 = 25 votes from three jurors.
  await waitFor(
    async () => {
      const r = (await adminApi.get(`/api/admin/stages/${stage1}/results`)) as any
      return r.votes.length === 25 && r.stage.jurors.length >= 3
    },
    'phase 1 votes (25 jury votes, 3 jurors)',
  )

  // Exactly four teams would advance under the top-4 rule.
  const advancing = (await advancingTitles(stage1)).sort()
  expect(advancing).toHaveLength(4)

  // Close through the UI: the stage closes, the next one opens with exactly the advancing teams.
  await closeStageViaUi(page, stage1, async () => {
    const s1 = await stage(stage1)
    expect(s1.status).toBe('closed')
    const s2 = await stage(S.stageIds[1])
    expect(s2.status).toBe('open')
    expect(s2.teams.map((t: any) => t.title).sort()).toEqual(advancing)
  })

  // The closed phase's results agree with what the next phase holds.
  const afterClose = (await advancingTitles(stage1)).sort()
  expect(afterClose).toEqual(advancing)

  // A juror device that was showing the ballot now shows the ended screen.
  await waitFor(async () => (await jurorC.locator('p.notice').count()) > 0, 'ended notice on a juror device')
  await expect(jurorC.locator('p.notice')).toContainText('beendet')

  // Presentation: the four advancing teams, last rank first, plus the „Alle" mode.
  await walkPresentation(page, stage1, afterClose)
})

// ---------------------------------------------------------------------------
// Phase 2 — public: 3 options (3/2/1 points, per-voter counts), publicResults, minPoints, fixed closing time
// ---------------------------------------------------------------------------

test('Phase 2 (public): options, visitors vote, auto-close at the fixed time, result screens', async () => {
  // The phase auto-closes at a fixed time (~7 min in); give the whole lifecycle room.
  test.setTimeout(25 * 60_000)
  const page = S.adminPage!
  const stage2 = S.stageIds[1]
  await openUntil(
    page,
    `${UI}/admin/stages/${stage2}`,
    async () => (await page.locator('h1').innerText().catch(() => '')).includes('Publikumsvoting I'),
    'phase 2 stage page',
  )

  // Three options replace the defaults: points 3/2/1 with per-voter count limits.
  await saveOptions(page, stage2, PHASE2_OPTIONS)

  // Settings: minPoints advancement, results visible to voters, a fixed closing time (auto-close), weights 30/70.
  const closesAt = new Date(Date.now() + 7 * 60_000)
  await saveSettings(page, stage2, { rule: 'minPoints', value: 3, closing: 'time', closesAt, publicResults: true, weights: [30, 70] })

  // The four teams that advanced from phase 1 are competing.
  const teams = ((await stage(stage2)) as any).teams.map((t: any) => t.title)
  expect(teams).toHaveLength(4)

  // Visitors: one votes for every team, one partially, one never.
  const v1 = await visitorDevice(stage2, `e2e-v1-${RUN_ID}`)
  const v2 = await visitorDevice(stage2, `e2e-v2-${RUN_ID}`)
  const v3 = await visitorDevice(stage2, `e2e-v3-${RUN_ID}`)

  // V1 (complete): Favorit (max 2 teams) to the first two, Support to the other two.
  await voterVote(v1, teams[0], 'Favorit')
  await voterVote(v1, teams[1], 'Favorit')
  await voterVote(v1, teams[2], 'Support')
  await voterVote(v1, teams[3], 'Support')
  // V2 (partial): one Favorit, one Mitläufer; the other two teams stay unvoted.
  await voterVote(v2, teams[0], 'Favorit')
  await voterVote(v2, teams[1], 'Mitläufer')
  // V3 never votes — its ballot simply stays empty.
  await waitFor(async () => (await deviceGet(v3, '/api/public/ballot')).votes.length === 0, 'V3 has not voted')

  // The server counts exactly two voters with votes, and the option totals match the taps.
  await waitFor(
    async () => {
      const r = (await adminApi.get(`/api/admin/stages/${stage2}/results`)) as any
      if (r.votersVoted !== 2) return false
      const optionName = (id: number) => r.stage.options.find((o: any) => o.id === id).name
      const countOf = (name: string) =>
        r.ranking.reduce((sum: number, t: any) => sum + t.options.filter((o: any) => optionName(o.optionId) === name).reduce((s: number, o: any) => s + o.count, 0), 0)
      return countOf('Favorit') === 3 && countOf('Support') === 2 && countOf('Mitläufer') === 1
    },
    'phase 2 public votes',
  )

  // Changing a vote works too: V2 moves its „Mitläufer" team to „Support" and back is not needed —
  // instead V2 removes a vote entirely (tap the selected option again).
  await voterUnvote(v2, teams[1], 'Mitläufer')
  await waitFor(
    async () => {
      const r = (await adminApi.get(`/api/admin/stages/${stage2}/results`)) as any
      const opt = r.stage.options.find((o: any) => o.name === 'Mitläufer')
      const total = r.ranking.reduce((s: number, t: any) => s + t.options.filter((o: any) => o.optionId === opt.id).reduce((x: number, o: any) => x + o.count, 0), 0)
      return total === 0
    },
    'V2 removed its Mitläufer vote',
  )

  // The advancing teams under the min-points rule, recorded while the stage is still open.
  const advancing = (await advancingTitles(stage2)).sort()
  expect(advancing).toHaveLength(2) // Sonnenblume (6 P.) and Nordstern (3 P.) reach the threshold

  // The fixed closing time ends the phase on its own (StageCloser runs every 5 s) — no admin action.
  await waitFor(
    async () => {
      const s = await stage(stage2)
      return s.status === 'closed'
    },
    'phase 2 auto-closes at its fixed time',
    10 * 60_000,
    2000,
  )

  // The next phase opened with exactly the advancing teams.
  const s3 = await stage(S.stageIds[2])
  expect(s3.status).toBe('open')
  expect(s3.teams.map((t: any) => t.title).sort()).toEqual(advancing)

  // Visitor screens after the close: the result is public, so voters see the ranking…
  await waitFor(async () => (await v1.locator('h1:has-text("Ergebnis")').count()) > 0, 'V1 result screen')
  await expect(v1.locator('ol.ranking li')).toHaveCount(4)
  const resultV1 = await deviceGet(v1, '/api/public/result')
  expect(resultV1.visible).toBe(true)
  expect(resultV1.ranking).toHaveLength(4)
  // …including the visitor who never voted.
  await waitFor(async () => (await v3.locator('h1:has-text("Ergebnis")').count()) > 0, 'V3 result screen')

  // Presentation of the closed phase: the advancing teams, last rank first.
  const afterClose = (await advancingTitles(stage2)).sort()
  expect(afterClose).toEqual(advancing)
  await walkPresentation(page, stage2, afterClose)
})

// ---------------------------------------------------------------------------
// Phase 3 — public: 2 options, results hidden, „Mindestens N %", manual close
// ---------------------------------------------------------------------------

test('Phase 3 (public): two options, min-percent rule, manual close, hidden result', async () => {
  const page = S.adminPage!
  const stage3 = S.stageIds[2]
  await openUntil(
    page,
    `${UI}/admin/stages/${stage3}`,
    async () => (await page.locator('h1').innerText().catch(() => '')).includes('Publikumsvoting II'),
    'phase 3 stage page',
  )

  // Two options replace the defaults.
  await saveOptions(page, stage3, PHASE3_OPTIONS)

  // Settings: min-percent advancement, results stay hidden, manual close, weights 20/20/60.
  await saveSettings(page, stage3, { rule: 'minPercent', value: 20, closing: 'manual', publicResults: false, weights: [20, 20, 60] })

  const teams = ((await stage(stage3)) as any).teams.map((t: any) => t.title)
  expect(teams).toHaveLength(2)

  // Visitors again: complete, partial, none.
  const v1 = await visitorDevice(stage3, `e2e-p3-v1-${RUN_ID}`)
  const v2 = await visitorDevice(stage3, `e2e-p3-v2-${RUN_ID}`)
  const v3 = await visitorDevice(stage3, `e2e-p3-v3-${RUN_ID}`)

  // V1 (complete): the one „Publikumsliebling" (count 1) to the first team, „Dabei gewesen" to the second.
  await voterVote(v1, teams[0], 'Publikumsliebling')
  await voterVote(v1, teams[1], 'Dabei gewesen')
  // V2 (partial): only the second team gets „Dabei gewesen" — that keeps it at 40 % of the best team,
  // above the 20 % threshold, so both teams advance (the public percent is share-of-best, not share-of-max).
  await voterVote(v2, teams[1], 'Dabei gewesen')
  // V3 never votes.

  await waitFor(
    async () => {
      const r = (await adminApi.get(`/api/admin/stages/${stage3}/results`)) as any
      if (r.votersVoted !== 2) return false
      const opt = (name: string) => r.stage.options.find((o: any) => o.name === name)
      const total = (name: string) =>
        r.ranking.reduce((s: number, t: any) => s + t.options.filter((o: any) => o.optionId === opt(name).id).reduce((x: number, o: any) => x + o.count, 0), 0)
      return total('Publikumsliebling') === 1 && total('Dabei gewesen') === 2
    },
    'phase 3 public votes',
  )

  const advancing = (await advancingTitles(stage3)).sort()
  expect(advancing).toHaveLength(2) // both teams reach the 20 % threshold

  // Manual close through the UI.
  await closeStageViaUi(page, stage3, async () => {
    const s3 = await stage(stage3)
    expect(s3.status).toBe('closed')
    const s4 = await stage(S.stageIds[3])
    expect(s4.status).toBe('open')
    expect(s4.teams.map((t: any) => t.title).sort()).toEqual(advancing)
  })

  // Visitor screens after the close: the result is private → only a thank-you, no ranking.
  await waitFor(async () => (await v1.locator('p.thanks:has-text("Danke fürs Abstimmen!")').count()) > 0, 'V1 thank-you screen')
  await expect(v1.locator('ol.ranking')).toHaveCount(0)
  await expect(v1.locator('p.muted:has-text("Die Abstimmung ist beendet.")')).toBeVisible()
  const resultV1 = await deviceGet(v1, '/api/public/result')
  expect(resultV1.visible).toBe(false)
  expect(resultV1.ranking).toHaveLength(0)
  await waitFor(async () => (await v3.locator('p.thanks').count()) > 0, 'V3 thank-you screen')

  // Presentation of the closed phase.
  const afterClose = (await advancingTitles(stage3)).sort()
  expect(afterClose).toEqual(advancing)
  await walkPresentation(page, stage3, afterClose)
})

// ---------------------------------------------------------------------------
// Phase 4 — jury (final): 2 criteria, combined weights 30/30/20/20, closing ends the contest
// ---------------------------------------------------------------------------

test('Phase 4 (jury, final): criteria, weights over all phases, close ends the contest', async () => {
  const page = S.adminPage!
  const stage4 = S.stageIds[3]
  await openUntil(
    page,
    `${UI}/admin/stages/${stage4}`,
    async () => (await page.locator('h1').innerText().catch(() => '')).includes('Finale Jury'),
    'phase 4 stage page',
  )

  // Two criteria; the last stage has no advancement rule (the ranking just ends the contest).
  await saveCriteria(page, stage4, PHASE4_CRITERIA)
  await saveSettings(page, stage4, { closing: 'manual', weights: [30, 30, 20, 20] })

  const teams = ((await stage(stage4)) as any).teams.map((t: any) => t.title)
  expect(teams).toHaveLength(2)

  // Three jurors join: complete, partial, none — the same patterns as phase 1.
  const jurorA = await joinJuryDevice(stage4, 1)
  const jurorB = await joinJuryDevice(stage4, 2)
  const jurorC = await joinJuryDevice(stage4, 3)

  // A: both teams, both criteria (4 votes). B: one criterion of one team (1 vote). C: none.
  await setScore(jurorA, teams[0], 'Gesamteindruck', 5)
  await setScore(jurorA, teams[0], 'Zukunftsfähigkeit', 4)
  await setScore(jurorA, teams[1], 'Gesamteindruck', 3)
  await setScore(jurorA, teams[1], 'Zukunftsfähigkeit', 2)
  await setScore(jurorB, teams[0], 'Gesamteindruck', 4)
  await waitFor(
    async () => {
      const r = (await adminApi.get(`/api/admin/stages/${stage4}/results`)) as any
      return r.votes.length === 5 && r.stage.jurors.length >= 3
    },
    'phase 4 votes (5 jury votes, 3 jurors)',
  )

  // The final close ends the contest: no next phase, the contest is archived.
  await closeStageViaUi(page, stage4, async () => {
    const s4 = await stage(stage4)
    expect(s4.status).toBe('closed')
    const c = await contest()
    expect(c.isOpen).toBe(false)
    expect(c.endedAt).not.toBeNull()
    expect(c.stages.filter((s: any) => s.status === 'closed')).toHaveLength(4)
  })

  // The contest list shows it as ended.
  await openUntil(
    page,
    `${UI}/admin`,
    async () => (await page.locator('body').innerText()).includes(CONTEST_NAME),
    'contest list',
  )

  // Juror devices show the ended screen.
  await waitFor(async () => (await jurorA.locator('p.notice').count()) > 0, 'ended notice on a final juror device')

  // Final presentation: every team, ranked, best first in „Alle" mode.
  const finalTitles = (await advancingTitles(stage4)).sort()
  expect(finalTitles).toHaveLength(0) // the last stage has no advancing teams…
  const pres = (await adminApi.get(`/api/admin/stages/${stage4}/presentation`)) as any
  expect(pres.isLast).toBe(true)
  expect(pres.slides).toHaveLength(2)
  await walkPresentation(page, stage4, pres.slides.map((s: any) => s.title).sort())

  // The stage page of a closed final phase keeps its results readable.
  await openUntil(
    page,
    `${UI}/admin/stages/${stage4}`,
    async () => (await page.locator('.badge').first().innerText().catch(() => '')).includes('Abgeschlossen'),
    'closed phase 4 page',
  )
})
