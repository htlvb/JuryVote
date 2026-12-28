/**
 * Playwright helpers for driving the JuryVote UI under chaos engineering.
 *
 * The app fails ~10 % of /api requests randomly (500/503, dropped connections, lost responses). The frontend
 * surfaces retryable failures as an ErrorBar with a „Erneut versuchen“ button and reverts optimistic state, so
 * every mutation in the specs goes through `performUntil`: it performs the UI action, verifies the expected
 * end state (preferably through the chaos-tolerant API client, which is the source of truth), and clicks
 * retry buttons / repeats until the state holds or the deadline passes.
 */

import type { Locator, Page } from '@playwright/test'

export const UI = process.env.UI_BASE ?? 'http://localhost:5173'

/** Native confirm() dialogs (closing a phase, removing a juror/contest) are always accepted. */
export function watchDialogs(page: Page): void {
  page.on('dialog', (dialog) => void dialog.accept())
}

/** The contest id the admin UI currently edits, from its URL — the ground truth for “the” contest. */
export function uiContestId(page: Page): number | undefined {
  const m = /\/admin\/contests\/(\d+)/.exec(page.url())
  return m ? Number(m[1]) : undefined
}

/** Clicks every visible ErrorBar retry button; chaos failures are expected, so this is routine. */
export async function clickErrorRetries(page: Page): Promise<void> {
  const buttons = page.locator('.error-bar button')
  const count = await buttons.count().catch(() => 0)
  for (let i = 0; i < count; i++) {
    const button = buttons.nth(i)
    try {
      if (await button.isVisible()) await button.click({ timeout: 1500 })
    } catch {
      // The bar may vanish while we click; the next round tries again.
    }
  }
}

/**
 * Performs `action` until `verify` passes, clicking chaos-retry buttons in between. `verify` should throw
 * while the expected state is missing. Never trusts a happy-path UI transition alone: the API confirms.
 */
export async function performUntil(
  page: Page,
  action: () => Promise<void> | void,
  verify: () => Promise<void> | void,
  timeoutMs = 90_000,
): Promise<void> {
  const deadline = Date.now() + timeoutMs
  let lastError: unknown
  // eslint-disable-next-line no-constant-condition
  while (true) {
    try {
      await action()
    } catch (e) {
      lastError = e
    }
    try {
      await verify()
      return
    } catch (e) {
      lastError = e
    }
    if (Date.now() > deadline) break
    await clickErrorRetries(page)
    await page.waitForTimeout(500)
  }
  throw lastError instanceof Error ? lastError : new Error('performUntil timed out')
}

/** Waits until `check` passes (chaos-tolerant callers supply their own retrying API client). */
export async function waitFor(check: () => Promise<boolean> | boolean, what: string, timeoutMs = 120_000, intervalMs = 1000): Promise<void> {
  const deadline = Date.now() + timeoutMs
  // eslint-disable-next-line no-constant-condition
  while (true) {
    let ok = false
    try {
      ok = await check()
    } catch {
      ok = false
    }
    if (ok) return
    if (Date.now() > deadline) throw new Error(`timed out waiting for ${what}`)
    await new Promise((r) => setTimeout(r, intervalMs))
  }
}

/** Sets an <input type="datetime-local"> the way Vue's v-model expects (value + input event). */
export async function setDateTimeLocal(page: Page, locator: Locator, date: Date): Promise<void> {
  const value = localInputValue(date)
  await locator.evaluate((el: HTMLInputElement, v: string) => {
    el.value = v
    el.dispatchEvent(new Event('input', { bubbles: true }))
    el.dispatchEvent(new Event('change', { bubbles: true }))
  }, value)
}

/** "YYYY-MM-DDTHH:mm" in the browser's time zone — the format datetime-local inputs use. */
export function localInputValue(date: Date): string {
  return new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, 16)
}

/** Text of the stage-status badge, e.g. „Geplant“, „Offen“, „Läuft“, „Abgeschlossen“. */
export async function stageBadgeText(page: Page): Promise<string> {
  return page
    .locator('.badge')
    .first()
    .innerText()
    .catch(() => '')
}
