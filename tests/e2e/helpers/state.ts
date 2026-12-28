/**
 * Shared state for the acceptance specs: the organizer's Keycloak identity — a direct-grant bearer
 * token for the API client (re-resolved when a token expires) and a real browser sign-in for admin
 * contexts — plus helpers to give browser contexts the admin session. Juror and voter devices get
 * their sessions through the real UI flows (/i/<token>, /v/<code>), each in its own browser context.
 */

import type { Browser, BrowserContext } from '@playwright/test'
import { Api } from './api'
import { directGrantToken, keycloakLogin } from './keycloak'

/** API client authenticated as the organizer (chaos-tolerant). Keycloak access tokens are short-lived, so the bearer is a provider: the client re-authenticates on a 401. */
export const adminApi = new Api({ bearer: () => directGrantToken() })

/**
 * Give a fresh browser context the organizer's admin session: a real Keycloak form sign-in (the app's
 * router guard sends the unauthenticated visit there), then the login page is closed. Keycloak's SSO
 * cookie stays in the context's jar, so the spec's own page signs in silently on its first visit.
 */
export async function adminContext(browser: Browser): Promise<BrowserContext> {
  const context = await browser.newContext({ baseURL: 'http://localhost:5173' })
  const page = await context.newPage()
  await keycloakLogin(page)
  await page.close()
  return context
}

/** A fresh device (juror or voter): its own cookie jar, no admin session. */
export async function deviceContext(browser: Browser): Promise<BrowserContext> {
  return browser.newContext({ baseURL: 'http://localhost:5173' })
}
