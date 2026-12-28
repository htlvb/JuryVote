/**
 * Smoke test for the MCP server: spawns it over stdio, lists tools, and exercises a few admin calls.
 * Requires the app stack to be up (API :5080 + Keycloak :8080), same as the e2e suite.
 *
 *   npm run smoke
 */

import { spawn } from 'node:child_process'
import { resolve } from 'node:path'

const child = spawn(process.execPath, [resolve(import.meta.dirname, '..', 'src', 'index.ts')], {
  // The smoke test must run unattended, so use the Direct Grant fallback instead of the interactive device flow.
  env: { ...process.env, JURYVOTE_AUTH: 'password' },
  stdio: ['pipe', 'pipe', 'inherit'],
})

let buffer = ''
const pending = new Map<number, { resolve: (v: unknown) => void; reject: (e: Error) => void }>()

child.stdout.on('data', (chunk: Buffer) => {
  buffer += chunk.toString()
  let nl: number
  while ((nl = buffer.indexOf('\n')) >= 0) {
    const line = buffer.slice(0, nl).trim()
    buffer = buffer.slice(nl + 1)
    if (!line) continue
    const msg = JSON.parse(line) as { id?: number; result?: unknown; error?: { message?: string } }
    if (msg.id !== undefined && pending.has(msg.id)) {
      const { resolve, reject } = pending.get(msg.id)!
      pending.delete(msg.id)
      if (msg.error) reject(new Error(msg.error.message ?? JSON.stringify(msg.error)))
      else resolve(msg.result)
    }
  }
})

let nextId = 1
function request(method: string, params?: unknown): Promise<unknown> {
  const id = nextId++
  return new Promise((resolve, reject) => {
    pending.set(id, { resolve, reject })
    child.stdin.write(JSON.stringify({ jsonrpc: '2.0', id, method, params }) + '\n')
    setTimeout(() => {
      if (pending.delete(id)) reject(new Error(`timeout waiting for ${method}`))
    }, 60_000)
  })
}

function notification(method: string, params?: unknown): void {
  child.stdin.write(JSON.stringify({ jsonrpc: '2.0', method, params }) + '\n')
}

function text(result: unknown): string {
  const r = result as { content?: Array<{ type: string; text?: string }> }
  return (r.content ?? []).map((c) => c.text ?? '').join('\n')
}

async function main(): Promise<void> {
  await request('initialize', {
    protocolVersion: '2025-03-26',
    capabilities: {},
    clientInfo: { name: 'smoke', version: '0.0.0' },
  })
  notification('notifications/initialized')

  const tools = (await request('tools/list')) as { tools: Array<{ name: string }> }
  console.log(`tools/list → ${tools.tools.length} tools: ${tools.tools.map((t) => t.name).join(', ')}`)

  // 1. Read-only call proves the Keycloak login + bearer auth works end to end.
  const me = await request('tools/call', { name: 'contests_list' })
  console.log('contests_list →', text(me).slice(0, 200).replace(/\n/g, ' '))

  // 2. Create a throwaway contest, then delete it: write path + CSRF header.
  const runId = Date.now().toString(36)
  const created = await request('tools/call', {
    name: 'contest_create',
    arguments: {
      name: `MCP smoke ${runId}`,
      teams: [{ title: 'Team A', subtitle: '' }],
    },
  })
  const createdBody = JSON.parse(text(created)) as { id?: number }
  if (typeof createdBody.id !== 'number') throw new Error(`contest_create returned no id: ${text(created)}`)
  console.log(`contest_create → id ${createdBody.id}`)

  const deleted = await request('tools/call', {
    name: 'contest_delete',
    arguments: { id: createdBody.id },
  })
  console.log('contest_delete →', text(deleted).slice(0, 120).replace(/\n/g, ' ') || '(no content)')

  console.log('SMOKE OK')
  child.kill()
  process.exit(0)
}

main().catch((e) => {
  console.error('SMOKE FAILED:', e)
  child.kill()
  process.exit(1)
})
