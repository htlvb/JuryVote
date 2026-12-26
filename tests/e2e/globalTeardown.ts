/**
 * Playwright global teardown.
 *
 * The run leaves everything behind on purpose: services keep running (they are the dev environment) and
 * the database survives so results can be inspected. The next run starts from a fresh DB anyway —
 * globalSetup deletes data/juryvote.db* before starting the API.
 */

export default async function globalTeardown(): Promise<void> {
  console.log('[teardown] acceptance run finished; services left running, database kept for inspection')
}
