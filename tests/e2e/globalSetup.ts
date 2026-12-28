/**
 * Playwright global setup for the acceptance run:
 *
 * 1. Keycloak up (docker compose) and direct access grants enabled on the `juryvote` client (API only).
 * 2. Fresh database: stop any running API, delete data/juryvote.db*, restart the API (migrates at startup).
 * 3. Chaos engineering forced on in appsettings.Development.json (read per request).
 * 4. Frontend dev server up.
 * 5. The organizer's direct grant verified (fail fast on broken credentials); admin browser contexts
 *    sign in through Keycloak's real login form themselves (see helpers/state.ts).
 */

import {
  ensureKeycloak,
  ensureApi,
  ensureFrontend,
  stopApi,
  deleteDatabase,
  ensureChaosEnabled,
} from './helpers/services'
import { ensureDirectGrants, directGrantToken } from './helpers/keycloak'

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

  await directGrantToken() // fail fast if the organizer login or the grant is broken
  console.log('[setup] organizer direct grant verified')
}
