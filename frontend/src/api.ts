import { keycloak, signIn } from './keycloak'

export class ApiError extends Error {
  constructor(
    public readonly status: number,
    message: string,
  ) {
    super(message)
  }
}

/** True for responses that mean "this device has no valid juror session". */
export function isSessionError(e: unknown): boolean {
  return e instanceof ApiError && (e.status === 401 || e.status === 403 || e.status === 404 || e.status === 409)
}

/**
 * True if trying the same request again may succeed: no connection, a timeout, too many requests or a server error.
 * A rejected request (invalid input, not found, conflict, no permission) fails the same way again.
 */
export function canRetry(e: unknown): boolean {
  if (!(e instanceof ApiError)) return true
  return e.status === 0 || e.status === 408 || e.status === 429 || e.status >= 500
}

export function errorMessage(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}

function redirectToLogin(): Promise<never> {
  signIn() // Keycloak; the browser returns to this page with a token once signed in
  return new Promise<never>(() => {}) // the page is navigating away
}

/**
 * The bearer header for admin-scoped calls, refreshing the token silently while the Keycloak SSO
 * session lives. A stale token is not fatal here: the request 401s and `redirectToLogin` signs in again.
 */
async function adminAuthHeaders(): Promise<Record<string, string>> {
  if (!keycloak.authenticated) return {}
  try {
    await keycloak.updateToken(30)
  } catch {
    /* the session ended; the request will 401 and lead back to the login */
  }
  return keycloak.token ? { Authorization: `Bearer ${keycloak.token}` } : {}
}

/** Requests that carry the organizer's Keycloak identity (the API's Admin and Issuer policies accept bearer). */
function needsBearer(url: string): boolean {
  return url.startsWith('/api/admin') || url.startsWith('/api/issue')
}

/** A request that takes longer counts as a connection error (it may still reach the server, like a lost response). */
const timeoutMs = 15000

async function request<T>(method: string, url: string, body?: unknown): Promise<T> {
  const headers: Record<string, string> = { 'X-JuryVote': '1' }
  if (body !== undefined) headers['Content-Type'] = 'application/json'
  if (needsBearer(url)) Object.assign(headers, await adminAuthHeaders())

  let res: Response
  try {
    res = await fetch(url, {
      method,
      headers,
      credentials: 'same-origin',
      body: body === undefined ? undefined : JSON.stringify(body),
      signal: AbortSignal.timeout(timeoutMs),
    })
  } catch {
    // Connection refused, dropped or timed out: status 0, so it is never mistaken for a session error.
    throw new ApiError(0, 'Netzwerkfehler: Der Server ist nicht erreichbar.')
  }

  // Issuer devices have no sign-in: the issuing screen shows a message instead.
  if (res.status === 401 && url.startsWith('/api/admin')) return redirectToLogin()

  if (!res.ok) {
    // Without a message from the server (e.g. a proxy's answer): the status, so it can be looked up.
    let message = `Anfrage fehlgeschlagen (${res.status}${res.statusText ? ` ${res.statusText}` : ''}).`
    try {
      const json = await res.json()
      if (json?.error) message = json.error
      else if (json?.title) message = json.title
    } catch {
      /* no JSON body */
    }
    throw new ApiError(res.status, message)
  }

  const text = await res.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export const api = {
  get: <T>(url: string) => request<T>('GET', url),
  post: <T = void>(url: string, body?: unknown) => request<T>('POST', url, body ?? {}),
  put: <T = void>(url: string, body: unknown) => request<T>('PUT', url, body),
  del: <T = void>(url: string) => request<T>('DELETE', url),
}
