/**
 * Keycloak access without any GUI: everything happens over HTTP with fetch.
 *
 * - `ensureDirectGrants()` turns on direct access grants for the `juryvote` client via the master-realm
 *   admin API (idempotent; needed after a container recreation, see dev/keycloak/juryvote-realm.json).
 * - `loginAdmin()` completes the app's OIDC authorization-code flow programmatically:
 *   it fetches Keycloak's login form, posts the credentials, follows the redirect back to the app's
 *   /signin-oidc callback and returns the app's `juryvote.admin` cookie value. No browser involved.
 */

import { readFileSync } from 'fs'
import { resolve } from 'path'

const REPO = resolve(__dirname, '..', '..', '..')
const KC = process.env.KEYCLOAK_BASE ?? 'http://localhost:8080'
const API = process.env.API_BASE ?? 'http://localhost:5080'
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

/** Minimal cookie jar for the localhost origins we talk to (everything is same-host, different ports). */
class Jar {
  private cookies = new Map<string, string>()

  absorb(response: Response) {
    const headers = (response.headers as any).getSetCookie?.() ?? []
    for (const line of headers) {
      const [pair] = line.split(';')
      const idx = pair.indexOf('=')
      if (idx > 0) this.cookies.set(pair.slice(0, idx).trim(), pair.slice(idx + 1).trim())
    }
  }

  header(): string | undefined {
    if (this.cookies.size === 0) return undefined
    return [...this.cookies.entries()].map(([k, v]) => `${k}=${v}`).join('; ')
  }

  get(name: string): string | undefined {
    return this.cookies.get(name)
  }
}

async function fetchNoRedirect(url: string, init: RequestInit = {}): Promise<Response> {
  const response = await fetch(url, { redirect: 'manual', ...init })
  return response
}

function locationOf(response: Response): string {
  const loc = response.headers.get('location')
  if (!loc) throw new Error(`expected a redirect from ${response.url} but got status ${response.status}`)
  return loc.startsWith('http') ? loc : new URL(loc, response.url).toString()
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

/** Direct grant for the app user (organizer/organizer): API-only tokens, no app cookie. */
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
 * Complete the app's OIDC login over plain HTTP and return the `juryvote.admin` cookie value.
 * Steps: app /auth/login → Keycloak authorize → login form → POST credentials → app /signin-oidc.
 */
export async function loginAdminCookie(): Promise<string> {
  const jar = new Jar()

  // 1. App starts the OIDC challenge and redirects to Keycloak's authorize endpoint.
  let url = `${API}/auth/login?returnUrl=%2Fadmin`
  let response = await fetchNoRedirect(url, { headers: { Cookie: jar.header() ?? '' } })
  jar.absorb(response)

  // 2. Keycloak redirects (authorize → login-actions/…) before it serves the login form; follow until 200.
  url = locationOf(response)
  for (let i = 0; i < 5; i++) {
    response = await fetchNoRedirect(url, { headers: { Cookie: jar.header() ?? '' } })
    jar.absorb(response)
    if (response.status >= 300 && response.status < 400) {
      url = locationOf(response)
      continue
    }
    break
  }
  if (response.status !== 200) {
    throw new Error(`Keycloak login form returned ${response.status}: ${(await response.text()).slice(0, 300)}`)
  }
  const html = await response.text()

  // 3. Parse the form (action URL + hidden fields) and post the credentials.
  const actionMatch = html.match(/<form id="kc-form-login"[^>]*action="([^"]+)"/)
  if (!actionMatch) throw new Error('Keycloak login form not found in the page')
  const action = actionMatch[1].replace(/&amp;/g, '&')

  const fields = new URLSearchParams()
  fields.set('username', 'organizer')
  fields.set('password', 'organizer')
  const hidden = html.matchAll(/<input[^>]*type="hidden"[^>]*name="([^"]+)"[^>]*value="([^"]*)"[^>]*>/g)
  for (const m of hidden) fields.set(decodeURIComponent(m[1]), decodeURIComponent(m[2]))
  // Some Keycloak themes put value before type; catch that order too.
  const hidden2 = html.matchAll(/<input[^>]*value="([^"]*)"[^>]*type="hidden"[^>]*name="([^"]+)"/g)
  for (const m of hidden2) fields.set(decodeURIComponent(m[2]), decodeURIComponent(m[1]))

  // 4. POST the credentials: Keycloak answers with a redirect to the app's callback carrying the code.
  const post = await fetchNoRedirect(action, {
    method: 'POST',
    headers: { Cookie: jar.header() ?? '', 'Content-Type': 'application/x-www-form-urlencoded' },
    body: fields.toString(),
  })
  jar.absorb(post)
  const callback = locationOf(post)

  // 5. The app's callback exchanges the code and sets the juryvote.admin cookie.
  const done = await fetchNoRedirect(callback, { headers: { Cookie: jar.header() ?? '' } })
  jar.absorb(done)
  const adminCookie = jar.get('juryvote.admin')
  if (!adminCookie) throw new Error(`login completed but no juryvote.admin cookie (final status ${done.status})`)
  return adminCookie
}
