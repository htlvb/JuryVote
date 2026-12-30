import Keycloak from 'keycloak-js'

/**
 * Keycloak sign-in for the admin UI (authorization code + PKCE, public client `juryvote`).
 *
 * Voter, juror and issuer devices never touch this: their sessions are app-issued cookies. Only the
 * admin area needs a Keycloak identity, and the router guard is what decides when to sign in — so
 * init() runs without `onLoad` (it processes a sign-in callback if the URL carries one, and otherwise
 * stays quiet instead of forcing a login on every page load).
 */

/**
 * Where Keycloak lives and which realm/client to use. All three are Vite build-time variables
 * (VITE_KEYCLOAK_URL, VITE_KEYCLOAK_REALM, VITE_KEYCLOAK_CLIENT_ID); the GitHub workflow sets
 * them for the production image, and the defaults suit local development (Keycloak on :8080,
 * realm and client `juryvote`, imported from dev/keycloak/juryvote-realm.json).
 */
const url = import.meta.env.VITE_KEYCLOAK_URL ?? `${location.protocol}//${location.hostname}:8080`
const realm = import.meta.env.VITE_KEYCLOAK_REALM ?? 'juryvote'
const clientId = import.meta.env.VITE_KEYCLOAK_CLIENT_ID ?? 'juryvote'

export const keycloak = new Keycloak({
  url,
  realm,
  clientId,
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
