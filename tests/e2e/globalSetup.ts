/**
 * Playwright global setup for the acceptance run:
 *
 * 1. Keycloak up (docker compose) and direct access grants enabled on the `juryvote` client (API only).
 * 2. Fresh database: stop any running API, delete data/juryvote.db*, restart the API (migrates at startup).
 * 3. Chaos engineering forced on in appsettings.Development.json (read per request).
 * 4. Frontend dev server up.
 * 5. Programmatic Keycloak login (pure HTTP, no GUI) → admin cookie stored in .auth/admin-cookie.txt
 *    for the spec files (and injectable into browser contexts via context.addCookies).
 */

import { mkdirSync, writeFileSync } from 'fs'
import { resolve } from 'path'
import {
  ensureKeycloak,
  ensureApi,
  ensureFrontend,
  stopApi,
  deleteDatabase,
  ensureChaosEnabled,
} from './helpers/services'
import { ensureDirectGrants, loginAdminCookie } from './helpers/keycloak'

export default async function globalSetup(): Promise<void> {
  console.log('[setup] acceptance run starting…')

  await ensureKeycloak()
  await ensureDirectGrants()
  console.log('[setup] Keycloak ready, direct access grants enabled')

  stopApi()
  deleteDatabase()
  ensureChaosEnabled()
  await ensureApi()
  console.log('[setup] API ready on a fresh database with chaos enabled')

  await ensureFrontend()
  console.log('[setup] frontend ready')

  const adminCookie = await loginAdminCookie()
  const dir = resolve(__dirname, '.auth')
  mkdirSync(dir, { recursive: true })
  writeFileSync(resolve(dir, 'admin-cookie.txt'), adminCookie)
  console.log('[setup] organizer logged in via Keycloak API, admin cookie stored')
}
