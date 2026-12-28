/**
 * Keycloak access for the acceptance run.
 *
 * - `ensureDirectGrants()` turns on direct access grants for the `juryvote` client via the master-realm
 *   admin API (idempotent; needed after a container recreation, see dev/keycloak/juryvote-realm.json).
 * - `directGrantToken()` logs an app user in over the password grant: API-only tokens for the
 *   chaos-tolerant client, no browser involved. Access tokens are short-lived (~5 min); the suite
 *   outlives them, so `Api` re-consults this on a 401 (see helpers/api.ts).
 * - `keycloakLogin()` is the one thing that must be real: it fills Keycloak's login form in a page,
 *   exercising the app's actual keycloak-js sign-in (PKCE) the same way a human organizer does.
 */

import { readFileSync } from 'fs'
import { resolve } from 'path'
import type { Page } from '@playwright/test'
import { UI } from './ui'

const REPO = resolve(__dirname, '..', '..', '..')
const KC = process.env.KEYCLOAK_BASE ?? 'http://localhost:8080'
const REALM = 'juryvote'
const CLIENT_ID = 'juryvote'
const CLIENT_SECRET = readChaosConfig().Keycloak?.ClientSecret ?? 'dev-secret-change-me'

function readChaosConfig(): { Keycloak?: { ClientSecret?: string } } {
  try {
    return JSON.parse(readFileSync(resolve(REPO, 'src/JuryVote.Api/appsettings.Development.json'), 'utf8'))
  } catch {
    return {}
  }
}

/** Master-realm admin token (admin-cli client, admin/admin) for managing the `juryvote` client. */
export async function masterAdminToken(): Promise<string> {
  const response = await fetch(`${KC}/realms/master/protocol/openid-connect/token`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({
      grant_type: 'password',
      client_id: 'admin-cli',
      username: 'admin',
      password: 'admin',
    }),
  })
  if (!response.ok) throw new Error(`master-realm admin login failed: ${response.status} ${await response.text()}`)
  const json = (await response.json()) as { access_token: string }
  return json.access_token
}

/**
 * Idempotently enable direct access grants on the app's client so the password grant works
 * (the realm import file does not carry the setting; a recreated container loses it).
 */
export async function ensureDirectGrants(): Promise<void> {
  const token = await masterAdminToken()
  const listResponse = await fetch(`${KC}/admin/realms/${REALM}/clients?clientId=${CLIENT_ID}`, {
    headers: { Authorization: `Bearer ${token}` },
  })
  if (!listResponse.ok) throw new Error(`listing clients failed: ${listResponse.status}`)
  const clients = (await listResponse.json()) as Array<{ id: string; clientId: string; directAccessGrantsEnabled?: boolean }>
  const client = clients.find((c) => c.clientId === CLIENT_ID)
  if (!client) throw new Error(`client ${CLIENT_ID} not found in realm ${REALM}`)
  if (client.directAccessGrantsEnabled) return

  const updated = { ...client, directAccessGrantsEnabled: true }
  const put = await fetch(`${KC}/admin/realms/${REALM}/clients/${client.id}`, {
    method: 'PUT',
    headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
    body: JSON.stringify(updated),
  })
  if (put.status !== 204) throw new Error(`enabling direct grants failed: ${put.status} ${await put.text()}`)
}

/** Direct grant for an app user (organizer/organizer): API-only tokens, no browser. */
export async function directGrantToken(username = 'organizer', password = 'organizer'): Promise<string> {
  const response = await fetch(`${KC}/realms/${REALM}/protocol/openid-connect/token`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({
      grant_type: 'password',
      client_id: CLIENT_ID,
      client_secret: CLIENT_SECRET,
      username,
      password,
    }),
  })
  if (!response.ok) throw new Error(`password grant failed: ${response.status} ${await response.text()}`)
  return ((await response.json()) as { access_token: string }).access_token
}

/**
 * Signs the organizer in through Keycloak's real login form: visiting /admin unauthenticated, the app's
 * router guard sends the browser to Keycloak, which serves the form (Keycloak 26's theme uses
 * #username / #password / #kc-login). Submitting returns the browser to the app with a code that
 * keycloak-js exchanges (PKCE) — the production sign-in path, exercised on every run. The caller gets
 * a context whose cookie jar now holds Keycloak's SSO session; later pages sign in silently from it.
 */
export async function keycloakLogin(page: Page): Promise<void> {
  await page.goto(`${UI}/admin`)
  await page.waitForURL((url) => url.origin !== new URL(UI).origin, { timeout: 60_000 }) // the guard's redirect to Keycloak
  await page.fill('#username', 'organizer')
  await page.fill('#password', 'organizer')
  await page.click('#kc-login')
  await page.waitForURL((url) => url.origin === new URL(UI).origin, { timeout: 60_000 }) // back to the app, code in the URL
}
