import Keycloak from 'keycloak-js'

/**
 * Keycloak sign-in for the admin UI (authorization code + PKCE, public client `juryvote-web`).
 *
 * Voter, juror and issuer devices never touch this: their sessions are app-issued cookies. Only the
 * admin area needs a Keycloak identity, and the router guard is what decides when to sign in — so
 * init() runs without `onLoad` (it processes a sign-in callback if the URL carries one, and otherwise
 * stays quiet instead of forcing a login on every page load).
 */

/** Where Keycloak lives: same host as the app, port 8080 in development. Override with VITE_KEYCLOAK_URL. */
const url = import.meta.env.VITE_KEYCLOAK_URL ?? `${location.protocol}//${location.hostname}:8080`

export const keycloak = new Keycloak({
  url,
  realm: 'juryvote',
  clientId: 'juryvote-web',
})

/**
 * Resolves once the adapter has processed a sign-in callback (or established that there is none).
 * A failed init (Keycloak unreachable) leaves the app signed out; the guard then offers the login.
 */
export const keycloakReady: Promise<unknown> = keycloak
  .init({ pkceMethod: 'S256' })
  .catch((e) => {
    console.error('Keycloak initialization failed:', e)
  })

/** Sends the browser to Keycloak's sign-in page; it returns here afterwards (the guard re-runs). */
export function signIn(): void {
  void keycloak.login() // defaults: redirect back to the current page
}

/** Ends the Keycloak session and returns to the current page, which then signs in again (or shows the form). */
export function signOut(): void {
  void keycloak.logout()
}
