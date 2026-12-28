/**
 * Chaos-tolerant client for the JuryVote admin API, mirroring tests/e2e/helpers/api.ts.
 *
 * The app runs with chaos engineering enabled: requests are randomly delayed, answered with 500/503,
 * dropped mid-request or processed with the response thrown away. Every call therefore retries retryable
 * failures (network errors, 408, 429, 5xx) with exponential backoff and jitter. Deterministic failures
 * (400/401/403/404/409) are not retried by the backoff loop; a 401 triggers exactly one fresh login.
 *
 * Auth: the API accepts Keycloak bearer access tokens (device flow / password grant), plus the CSRF
 * header `X-JuryVote` on every request (the API requires it on every unsafe /api request; browsers
 * send it via CORS preflight, but this server is not a browser, so we set it directly). Which grant
 * obtains the token depends on JURYVOTE_AUTH — see auth.ts.
 */

import { accessToken, type AuthConfig } from './auth.ts'

export class ApiException extends Error {
  readonly status: number
  readonly body: unknown

  constructor(status: number, message: string, body?: unknown) {
    super(message)
    this.name = 'ApiException'
    this.status = status
    this.body = body
  }
}

const RETRYABLE_STATUS = new Set([408, 429, 500, 502, 503, 504])

function isRetryable(e: unknown): boolean {
  if (e instanceof ApiException) return RETRYABLE_STATUS.has(e.status)
  // fetch rejects on network errors / aborted requests (chaos "abort" and "lose response" land here)
  return e instanceof Error && !/status \d{3}/.test(e.message)
}

export interface CallOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE' | 'PATCH'
  body?: unknown
  /** Max attempts including the first one; defaults to 6. */
  maxAttempts?: number
}

export class AdminClient {
  private token: string | undefined
  private cfg: AuthConfig

  constructor(cfg: AuthConfig) {
    this.cfg = cfg
  }

  /**
   * Log in (again): returns the access token (reusing the cached one while it is valid, refreshing or
   * re-running the login otherwise).
   */
  async relogin(): Promise<string> {
    this.token = await accessToken(this.cfg)
    if (!this.token) throw new ApiException(401, 'no access token obtained')
    return this.token
  }

  private credentialOrThrow(): string {
    if (!this.token) throw new ApiException(401, 'not logged in yet — call relogin() first')
    return this.token
  }

  /**
   * Call an API path (e.g. `/api/admin/contests`), returning the parsed JSON body (or undefined for 204).
   * Retries chaos failures; on 401 re-logs in once and replays the request.
   */
  async call<T = unknown>(path: string, opts: CallOptions = {}): Promise<T> {
    const maxAttempts = opts.maxAttempts ?? 6
    let lastError: unknown
    for (let attempt = 1; attempt <= maxAttempts; attempt++) {
      try {
        return await this.callOnce<T>(path, opts)
      } catch (e) {
        lastError = e
        if (e instanceof ApiException && e.status === 401) {
          // One fresh login, then replay — but only once per call, not once per attempt.
          await this.relogin()
          return await this.callOnce<T>(path, opts)
        }
        if (!isRetryable(e) || attempt === maxAttempts) throw e
        await backoff(attempt)
      }
    }
    throw lastError
  }

  private async callOnce<T>(path: string, opts: CallOptions): Promise<T> {
    const method = opts.method ?? 'GET'
    const headers: Record<string, string> = { 'X-JuryVote': '1', Authorization: `Bearer ${this.credentialOrThrow()}` }
    if (opts.body !== undefined) headers['Content-Type'] = 'application/json'

    let response: Response
    try {
      response = await fetch(this.cfg.api + path, {
        method,
        headers,
        body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined,
      })
    } catch (e) {
      throw new Error(`request to ${this.cfg.api}${path} failed: ${(e as Error).message}`)
    }

    if (response.status === 204) return undefined as T
    const text = await response.text()
    let body: unknown
    try {
      body = text.length > 0 ? JSON.parse(text) : undefined
    } catch {
      body = text
    }
    if (!response.ok) {
      throw new ApiException(response.status, `${method} ${path} → ${response.status}`, body)
    }
    return body as T
  }
}

/** Exponential backoff with full jitter, like the e2e client. */
async function backoff(attempt: number): Promise<void> {
  const base = Math.min(100 * 2 ** (attempt - 1), 5000)
  const jitter = Math.random() * base
  await new Promise((r) => setTimeout(r, jitter))
}
