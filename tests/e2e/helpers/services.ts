/**
 * Makes sure the three services the acceptance run needs are up:
 * Keycloak (:8080), the API (:5080) and the Vite dev server (:5173).
 *
 * The API is always restarted against a fresh database (the schema is migrated at startup, and the run
 * requirement is a fresh DB), so `resetDatabase()` stops any running API, deletes data/juryvote.db* and
 * starts a new one.
 */

import { spawn, execSync } from 'child_process'
import { existsSync, mkdirSync, openSync, readFileSync, writeFileSync, unlinkSync } from 'fs'
import { resolve } from 'path'

const REPO = resolve(__dirname, '..', '..', '..')
const RUN_LOGS = resolve(__dirname, '..', '.run')
const KC = process.env.KEYCLOAK_BASE ?? 'http://localhost:8080'
const API = process.env.API_BASE ?? 'http://localhost:5080'
const UI = process.env.UI_BASE ?? 'http://localhost:5173'

function portOf(base: string): string {
  return new URL(base).port
}

/** True if something answers on the given base URL (any HTTP status counts; a connection failure does not). */
export async function isUp(base: string): Promise<boolean> {
  try {
    const controller = new AbortController()
    const timer = setTimeout(() => controller.abort(), 2000)
    await fetch(base + '/', { signal: controller.signal })
    clearTimeout(timer)
    return true
  } catch {
    return false
  }
}

function sleep(ms: number): Promise<void> {
  return new Promise((r) => setTimeout(r, ms))
}

function spawnDetached(command: string, args: string[], cwd: string, logFile: string, env: NodeJS.ProcessEnv = {}) {
  mkdirSync(RUN_LOGS, { recursive: true })
  const log = openSync(logFile, 'a')
  const child = spawn(command, args, {
    cwd,
    detached: true,
    stdio: ['ignore', log, log],
    env: { ...process.env, ...env },
  })
  child.unref()
  return child.pid as number
}

function listening(port: string): boolean {
  try {
    const out = execSync(`ss -tlnH 'sport = :${port}' 2>/dev/null || true`, { encoding: 'utf8' })
    return out.trim().length > 0
  } catch {
    return false
  }
}

/** Start Keycloak if it is not reachable; returns once it answers. */
export async function ensureKeycloak(): Promise<void> {
  if (await isUp(KC)) return
  console.log(`[setup] Keycloak not reachable at ${KC}, starting docker compose…`)
  execSync('docker compose -f dev/docker-compose.yml up -d', { cwd: REPO, stdio: 'pipe' })
  const deadline = Date.now() + 120_000
  while (Date.now() < deadline) {
    if (await isUp(`${KC}/realms/${'juryvote'}/.well-known/openid-configuration`)) return
    await sleep(2000)
  }
  throw new Error(`Keycloak did not come up at ${KC}`)
}

/** Stop whatever is listening on the API port (best effort), so a fresh DB can be migrated at startup. */
export function stopApi(): void {
  const port = portOf(API)
  if (!listening(port)) return
  console.log(`[setup] stopping API on :${port} for a fresh database…`)
  try {
    execSync(`pkill -f 'JuryVote.Api' || true`, { stdio: 'pipe' })
  } catch {
    // pkill exits nonzero when nothing matched; that's fine.
  }
  const deadline = Date.now() + 20_000
  while (Date.now() < deadline && listening(port)) sleep(500)
}

export function deleteDatabase(): void {
  for (const suffix of ['', '-shm', '-wal']) {
    const file = resolve(REPO, `data/juryvote.db${suffix}`)
    if (existsSync(file)) unlinkSync(file)
  }
}

/** Force chaos engineering on (settings are re-read per request, so no restart is needed). */
export function ensureChaosEnabled(): void {
  const file = resolve(REPO, 'src/JuryVote.Api/appsettings.Development.json')
  const config = JSON.parse(readFileSync(file, 'utf8'))
  config.Chaos = config.Chaos ?? {}
  if (config.Chaos.Enabled !== true) {
    config.Chaos.Enabled = true
    writeFileSync(file, JSON.stringify(config, null, 2) + '\n')
    console.log('[setup] enabled chaos engineering in appsettings.Development.json')
  }
}

/** Start the API if nothing answers on its port; wait until it serves requests. */
export async function ensureApi(): Promise<void> {
  if (await isUp(API)) return
  console.log(`[setup] starting API on ${API}…`)
  spawnDetached(
    'dotnet',
    ['run', '--project', 'src/JuryVote.Api', '--launch-profile', 'http'],
    REPO,
    resolve(RUN_LOGS, 'api.log'),
    { DOTNET_ROLL_FORWARD: 'Major', ASPNETCORE_ENVIRONMENT: 'Development' },
  )
  const deadline = Date.now() + 180_000
  while (Date.now() < deadline) {
    if (await isUp(API)) return
    await sleep(2000)
  }
  throw new Error(`API did not come up at ${API}; see ${resolve(RUN_LOGS, 'api.log')}`)
}

/** Start the Vite dev server if needed; wait until it answers. */
export async function ensureFrontend(): Promise<void> {
  if (await isUp(UI)) return
  console.log(`[setup] starting Vite on ${UI}…`)
  spawnDetached('npm', ['run', 'dev'], resolve(REPO, 'frontend'), resolve(RUN_LOGS, 'vite.log'))
  const deadline = Date.now() + 90_000
  while (Date.now() < deadline) {
    if (await isUp(UI)) return
    await sleep(1000)
  }
  throw new Error(`frontend did not come up at ${UI}; see ${resolve(RUN_LOGS, 'vite.log')}`)
}
