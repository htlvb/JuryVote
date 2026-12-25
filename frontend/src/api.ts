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

export function errorMessage(e: unknown): string {
  return e instanceof Error ? e.message : String(e)
}

function redirectToLogin(): Promise<never> {
  const returnUrl = location.pathname + location.search
  location.href = `/auth/login?returnUrl=${encodeURIComponent(returnUrl)}`
  return new Promise<never>(() => {}) // the page is navigating away
}

/** A request that takes longer counts as a connection error (it may still reach the server, like a lost response). */
const timeoutMs = 15000

async function request<T>(method: string, url: string, body?: unknown): Promise<T> {
  const headers: Record<string, string> = { 'X-JuryVote': '1' }
  if (body !== undefined) headers['Content-Type'] = 'application/json'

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
    let message = res.statusText || `Anfrage fehlgeschlagen (${res.status})`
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
