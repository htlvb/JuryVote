/**
 * Smoke test: connect a real MCP client (streamable HTTP) to the API's native /mcp endpoint and
 * exercise initialize / tools/list / tools/call. Run: npm run smoke:native
 *
 * Auth: obtains an access token with the password grant (same dev defaults as src/auth.ts).
 * Set JURYVOTE_TOKEN to use a token obtained elsewhere.
 */
import { readFileSync } from 'node:fs'
import { Client } from '@modelcontextprotocol/sdk/client/index.js'
import { StreamableHTTPClientTransport } from '@modelcontextprotocol/sdk/client/streamableHttp.js'

const api = process.env.JURYVOTE_API ?? 'http://localhost:5080'
const keycloak = process.env.JURYVOTE_KEYCLOAK ?? 'http://localhost:8080'
const realm = process.env.JURYVOTE_REALM ?? 'juryvote'

async function passwordGrantToken() {
  const body = new URLSearchParams({
    grant_type: 'password',
    client_id: process.env.JURYVOTE_CLIENT_ID ?? 'juryvote',
    client_secret: process.env.JURYVOTE_CLIENT_SECRET ?? readSecret(),
    username: process.env.JURYVOTE_USER ?? 'organizer',
    password: process.env.JURYVOTE_PASSWORD ?? 'organizer',
  })
  const res = await fetch(`${keycloak}/realms/${realm}/protocol/openid-connect/token`, {
    method: 'POST',
    body,
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
  })
  if (!res.ok) throw new Error(`token request failed: ${res.status} ${await res.text()}`)
  return (await res.json()).access_token
}

// The dev client secret lives in the API's Development settings (same source and fallback as src/auth.ts).
function readSecret() {
  try {
    const path = new URL('../../src/JuryVote.Api/appsettings.Development.json', import.meta.url)
    return JSON.parse(readFileSync(path, 'utf8')).Keycloak?.ClientSecret ?? 'dev-secret-change-me'
  } catch {
    return 'dev-secret-change-me'
  }
}

const token = process.env.JURYVOTE_TOKEN ?? (await passwordGrantToken())

const transport = new StreamableHTTPClientTransport(new URL(`${api}/mcp`), {
  requestInit: { headers: { Authorization: `Bearer ${token}` } },
})
const client = new Client({ name: 'smoke-native', version: '0.0.0' }, { capabilities: {} })

await client.connect(transport)
console.log('serverInfo:', JSON.stringify(client.getServerVersion()))

const { tools } = await client.listTools()
console.log('tools:', tools.length)
if (tools.length !== 23) throw new Error(`expected 23 tools, got ${tools.length}`)

const res = await client.callTool({ name: 'contests_list', arguments: {} })
const text = res.content?.[0]?.text ?? ''
console.log('contests_list isError:', res.isError ?? false, '| bytes:', text.length)

const bad = await client.callTool({ name: 'stage_get', arguments: { stageId: 999999 } })
console.log('stage_get(999999) isError:', bad.isError ?? false, '|', bad.content?.[0]?.text)
if (!(bad.isError ?? false)) throw new Error('expected an error result for a missing stage')

await client.close()
console.log('OK')