/**
 * Chaos-tolerant client for the JuryVote API.
 *
 * The app runs with chaos engineering enabled: requests are randomly delayed, answered with 500/503,
 * dropped mid-request or processed with the response thrown away. Every call here therefore retries
 * retryable failures (network errors, 408, 429, 5xx) with exponential backoff and jitter. Deterministic
 * failures (400/401/403/404/409) are never retried — they mean the same thing again.
 *
 * Note: a POST whose response was lost after processing (chaos "lose response") *was* processed. Callers
 * that create resources must tolerate duplicates (unique names per run + reconciliation), see acceptance spec.
 */

export class ApiException extends Error {
  constructor(
    public readonly status: number,
    message: string,
    public readonly body?: unknown,
  ) {
    super(message)
    this.name = 'ApiException'
  }
}

const RETRYABLE_STATUS = new Set([408, 429, 500, 502, 503, 504])

function isRetryable(e: unknown): boolean {
  if (e instanceof ApiException) return RETRYABLE_STATUS.has(e.status)
  // fetch network errors: ECONNRESET, ECONNREFUSED, undici errors, aborted connections, timeouts
  return true
}

async function sleep(ms: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms))
}

export interface ApiOptions {
  /** Base URL of the API, e.g. http://localhost:5080 */
  baseUrl?: string
  /**
   * Bearer token, or a provider for one. Keycloak access tokens are short-lived and the suite outlives
   * them: with a provider, a 401 drops the cached token so the next attempt resolves a fresh one.
   */
  bearer?: string | (() => string | Promise<string>)
  /** Extra attempts beyond the first; each retry waits backoff * 2^n (+ jitter). */
  maxAttempts?: number
}

export class Api {
  private baseUrl: string
  private bearer?: string | (() => string | Promise<string>)
  private cachedBearer?: string
  private maxAttempts: number

  constructor(options: ApiOptions = {}) {
    this.baseUrl = options.baseUrl ?? process.env.API_BASE ?? 'http://localhost:5080'
    this.bearer = options.bearer
    this.maxAttempts = options.maxAttempts ?? 10
  }

  /** The bearer token: a static value, or a provider's (cached until a 401 invalidates it). */
  private async authToken(): Promise<string | undefined> {
    if (typeof this.bearer !== 'function') return this.bearer
    this.cachedBearer ??= await this.bearer()
    return this.cachedBearer
  }

  async get<T = unknown>(path: string): Promise<T> {
    return this.send<T>('GET', path)
  }

  async post<T = unknown>(path: string, body?: unknown): Promise<T> {
    return this.send<T>('POST', path, body)
  }

  async put<T = unknown>(path: string, body?: unknown): Promise<T> {
    return this.send<T>('PUT', path, body)
  }

  async delete<T = unknown>(path: string): Promise<T> {
    return this.send<T>('DELETE', path)
  }

  private async send<T>(method: string, path: string, body?: unknown): Promise<T> {
    let attempt = 0
    // eslint-disable-next-line no-constant-condition
    while (true) {
      attempt++
      try {
        const headers: Record<string, string> = { 'X-JuryVote': 'e2e' }
        const token = await this.authToken()
        if (token) headers.Authorization = `Bearer ${token}`
        if (body !== undefined) headers['Content-Type'] = 'application/json'

        const response = await fetch(this.baseUrl + path, {
          method,
          headers,
          body: body === undefined ? undefined : JSON.stringify(body),
        })

        const text = await response.text().catch(() => '')
        const json = text ? safeJson(text) : undefined

        if (!response.ok) {
          const message =
            json && typeof json === 'object' && 'error' in (json as object)
              ? String((json as { error: unknown }).error)
              : `HTTP ${response.status}`
          const ex = new ApiException(response.status, `${method} ${path} → ${response.status}: ${message}`, json)
          // A 401 from an authenticated client means the bearer token expired: drop the cache so the
          // next attempt resolves a fresh one (bounded by maxAttempts like any retryable failure).
          const expired = ex.status === 401 && typeof this.bearer === 'function'
          if (expired) this.cachedBearer = undefined
          if (attempt >= this.maxAttempts || (!expired && !isRetryable(ex))) throw ex
          // fall through to backoff
        } else {
          return json as T
        }
      } catch (e) {
        if (attempt >= this.maxAttempts || !isRetryable(e)) throw e
      }
      // Exponential backoff with jitter; chaos delays are up to ~2.5 s, so start generous.
      const backoff = Math.min(20_000, 500 * 2 ** (attempt - 1))
      await sleep(backoff / 2 + Math.random() * (backoff / 2))
    }
  }
}

function safeJson(text: string): unknown {
  try {
    return JSON.parse(text)
  } catch {
    return text
  }
}

/** Wait until `probe` succeeds (chaos-tolerant), or throw after `timeoutMs`. */
export async function waitUntil(
  probe: () => Promise<unknown>,
  what: string,
  timeoutMs = 60_000,
  intervalMs = 500,
): Promise<void> {
  const deadline = Date.now() + timeoutMs
  let lastError: unknown
  while (Date.now() < deadline) {
    try {
      await probe()
      return
    } catch (e) {
      lastError = e
      await sleep(intervalMs)
    }
  }
  throw new Error(`timed out waiting for ${what}: ${lastError instanceof Error ? lastError.message : lastError}`)
}
