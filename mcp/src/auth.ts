/**
 * Keycloak login for the MCP server — no GUI, everything over fetch.
 *
 * Auth modes (JURYVOTE_AUTH, default "device"):
 *   device    OAuth 2.0 device authorization grant: prints a verification URL + user code, the organizer
 *             approves in their browser; tokens are persisted to a 600-mode file and refreshed on expiry.
 *             Per-organizer identity, no Keycloak-admin involvement — the intended mode.
 *   password  Direct Grant (username/password), kept for unattended use (smoke tests, e2e).
 */

import { createHash, randomBytes } from 'node:crypto'
import { chmodSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { homedir } from 'node:os'
import { dirname, resolve } from 'node:path'

export type AuthMode = 'device' | 'password'

export interface AuthConfig {
  keycloak: string
  api: string
  realm: string
  clientId: string
  clientSecret: string
  username: string
  password: string
  mode: AuthMode
  /** Where device/password tokens are cached (mode 600). */
  tokenFile: string
}

/** Read the client secret from the API's dev settings if not given via env (mirrors the e2e helper). */
function readClientSecret(): string {
  try {
    const repo = resolve(import.meta.dirname, '..', '..', '..')
    const settings = JSON.parse(
      readFileSync(resolve(repo, 'src/JuryVote.Api/appsettings.Development.json'), 'utf8'),
    ) as { Keycloak?: { ClientSecret?: string } }
    return settings.Keycloak?.ClientSecret ?? 'dev-secret-change-me'
  } catch {
    return 'dev-secret-change-me'
  }
}

function readMode(): AuthMode {
  const mode = process.env.JURYVOTE_AUTH
  if (mode === 'password') return mode
  return 'device'
}

export function configFromEnv(): AuthConfig {
  return {
    keycloak: process.env.JURYVOTE_KEYCLOAK ?? 'http://localhost:8080',
    api: process.env.JURYVOTE_API ?? 'http://localhost:5080',
    realm: process.env.JURYVOTE_REALM ?? 'juryvote',
    clientId: process.env.JURYVOTE_CLIENT_ID ?? 'juryvote',
    clientSecret: process.env.JURYVOTE_CLIENT_SECRET ?? readClientSecret(),
    username: process.env.JURYVOTE_USER ?? 'organizer',
    password: process.env.JURYVOTE_PASSWORD ?? 'organizer',
    mode: readMode(),
    tokenFile: process.env.JURYVOTE_TOKEN_FILE ?? resolve(homedir(), '.config/juryvote-mcp/tokens.json'),
  }
}

// ---- Token cache (device & password modes) -----------------------------------------------------------

interface StoredTokens {
  access_token: string
  refresh_token?: string
  /** Unix ms; treated as expired 30 s early so a request never races the expiry. */
  expires_at: number
}

function loadTokens(file: string): StoredTokens | undefined {
  try {
    return JSON.parse(readFileSync(file, 'utf8')) as StoredTokens
  } catch {
    return undefined
  }
}

function saveTokens(file: string, tokens: StoredTokens): void {
  mkdirSync(dirname(file), { recursive: true })
  writeFileSync(file, JSON.stringify(tokens, null, 2))
  chmodSync(file, 0o600)
}

const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms))

/** OIDC endpoints for the configured realm. */
const oidc = (cfg: AuthConfig) => `${cfg.keycloak}/realms/${cfg.realm}/protocol/openid-connect`

function parseTokenResponse(json: { access_token: string; refresh_token?: string; expires_in: number }): StoredTokens {
  return {
    access_token: json.access_token,
    refresh_token: json.refresh_token,
    // Expire 30 s early so a request never races the token's actual expiry.
    expires_at: Date.now() + json.expires_in * 1000 - 30_000,
  }
}

async function tokenRequest(cfg: AuthConfig, params: Record<string, string>): Promise<StoredTokens> {
  const body = new URLSearchParams(params)
  body.set('client_id', cfg.clientId)
  body.set('client_secret', cfg.clientSecret)
  const response = await fetch(`${oidc(cfg)}/token`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body,
  })
  if (!response.ok) {
    const detail = (await response.text()).slice(0, 300)
    throw new Error(`token endpoint returned ${response.status}: ${detail}`)
  }
  const tokens = parseTokenResponse((await response.json()) as Parameters<typeof parseTokenResponse>[0])
  saveTokens(cfg.tokenFile, tokens)
  return tokens
}

/** OAuth 2.0 device authorization grant (RFC 8628). Blocks until the user approves in their browser. */
async function deviceLogin(cfg: AuthConfig): Promise<StoredTokens> {
  // The client enforces PKCE (pkce.code.challenge.method), which Keycloak applies to the device flow too:
  // the authorize request needs a real S256 challenge and the token polling needs the matching verifier.
  const verifier = randomBytes(32).toString('base64url')
  const challenge = createHash('sha256').update(verifier).digest('base64url')
  const start = await fetch(`${oidc(cfg)}/auth/device`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({
      client_id: cfg.clientId,
      client_secret: cfg.clientSecret,
      scope: 'openid',
      code_challenge_method: 'S256',
      code_challenge: challenge,
    }),
  })
  if (!start.ok) {
    throw new Error(`device authorization returned ${start.status}: ${(await start.text()).slice(0, 300)}`)
  }
  const device = (await start.json()) as {
    device_code: string
    user_code: string
    verification_uri_complete: string
    expires_in: number
    interval: number
  }

  process.stderr.write(
    `\n[JuryVote MCP] Open ${device.verification_uri_complete}\n` +
      `[JuryVote MCP] and confirm the code: ${device.user_code}\n` +
      `[JuryVote MCP] (waiting up to ${device.expires_in}s, checking every ${device.interval}s)\n`,
  )

  const deadline = Date.now() + device.expires_in * 1000
  let interval = Math.max(device.interval, 1)
  while (Date.now() < deadline) {
    await sleep(interval * 1000)
    const response = await fetch(`${oidc(cfg)}/token`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      body: new URLSearchParams({
        grant_type: 'urn:ietf:params:oauth:grant-type:device_code',
        client_id: cfg.clientId,
        client_secret: cfg.clientSecret,
        device_code: device.device_code,
        code_verifier: verifier,
      }),
    })
    if (response.ok) {
      const tokens = parseTokenResponse((await response.json()) as Parameters<typeof parseTokenResponse>[0])
      saveTokens(cfg.tokenFile, tokens)
      return tokens
    }
    const errBody = (await response.json().catch(() => ({}))) as { error?: string; error_description?: string }
    if (errBody.error === 'authorization_pending') continue
    if (errBody.error === 'slow_down') {
      interval += 5
      continue
    }
    if (errBody.error === 'expired_token') throw new Error('the device code expired before approval — run the login again')
    throw new Error(
      `device flow failed: ${errBody.error ?? `HTTP ${response.status}`}` +
        (errBody.error_description ? ` (${errBody.error_description})` : ''),
    )
  }
  throw new Error('device flow timed out waiting for approval')
}

/** Direct Grant (Resource Owner Password Credentials) — unattended fallback, mirrors the e2e helper. */
async function passwordLogin(cfg: AuthConfig): Promise<StoredTokens> {
  return tokenRequest(cfg, {
    grant_type: 'password',
    username: cfg.username,
    password: cfg.password,
    scope: 'openid',
  })
}

/**
 * Return a valid access token, refreshing (or re-running the login) as needed.
 */
export async function accessToken(cfg: AuthConfig): Promise<string> {
  const cached = loadTokens(cfg.tokenFile)
  if (cached && cached.expires_at > Date.now()) return cached.access_token

  if (cached?.refresh_token) {
    try {
      return (await tokenRequest(cfg, { grant_type: 'refresh_token', refresh_token: cached.refresh_token }))
        .access_token
    } catch {
      // Refresh token rejected (revoked/expired): fall through to a fresh login.
    }
  }
  return cfg.mode === 'password' ? (await passwordLogin(cfg)).access_token : (await deviceLogin(cfg)).access_token
}
