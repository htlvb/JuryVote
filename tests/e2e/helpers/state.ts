/**
 * Shared state for the acceptance specs: the admin cookie obtained by globalSetup (programmatic Keycloak
 * login), an API client for admin calls and verification, and helpers to give browser contexts the admin
 * session. Juror and voter devices get their sessions through the real UI flows (/i/<token>, /v/<code>),
 * each in its own browser context (separate cookie jars).
 */

import { readFileSync } from 'fs'
import { resolve } from 'path'
import type { Browser, BrowserContext } from '@playwright/test'
import { Api } from './api'

const ADMIN_COOKIE_FILE = resolve(__dirname, '..', '.auth', 'admin-cookie.txt')

/** The app's admin cookie value, as obtained by globalSetup's programmatic Keycloak login. */
export function adminCookie(): string {
  return readFileSync(ADMIN_COOKIE_FILE, 'utf8').trim()
}

/** API client authenticated as the organizer (chaos-tolerant). The header needs the cookie's name. */
export const adminApi = new Api({ cookie: `juryvote.admin=${adminCookie()}` })

/** Give a fresh browser context the organizer's admin session (cookies are per-domain: localhost). */
export async function adminContext(browser: Browser): Promise<BrowserContext> {
  const context = await browser.newContext({ baseURL: 'http://localhost:5173' })
  await context.addCookies([
    {
      name: 'juryvote.admin',
      value: adminCookie(),
      domain: 'localhost',
      path: '/',
      httpOnly: false,
      secure: false,
      sameSite: 'Lax',
    },
  ])
  return context
}

/** A fresh device (juror or voter): its own cookie jar, no admin session. */
export async function deviceContext(browser: Browser): Promise<BrowserContext> {
  return browser.newContext({ baseURL: 'http://localhost:5173' })
}
