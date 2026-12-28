<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { api, ApiError, canRetry } from '../../api'
import ErrorBar from '../../components/ErrorBar.vue'
import { fmtPoints } from '../../format'
import type { VoterBallot, VoterResult } from '../../types'
import PollTimer from '../../components/PollTimer.vue'
import QrCamera from '../../components/QrCamera.vue'
import logo from '../../assets/logo.svg'

/**
 * Public voting for visitors (German). /v/<code> redeems a scanned code with a POST (so link previews can't use it
 * up) and continues at /v, which shows the ballot while the stage is open and the result (or a thank-you) after.
 */
const props = defineProps<{ code?: string }>()
const router = useRouter()

type Mode = 'loading' | 'ballot' | 'result' | 'noSession' | 'error'
const mode = ref<Mode>('loading')
const ballot = ref<VoterBallot | null>(null)
const result = ref<VoterResult | null>(null)
const message = ref('')
/** team id → option id */
const votes = ref(new Map<number, number>())
/** Teams whose last save failed: what the visitor wanted, why it failed, and whether trying again can help. */
const failed = ref(new Map<number, { wanted: number | null; reason: string; retryable: boolean }>())
/**
 * All saves run one after another, so the server sees them in the order of the taps. Otherwise a removal on one team
 * could arrive after a new vote on another, and the server would refuse that vote as one too many.
 */
let queue = Promise.resolve()
/** Saves per team that haven't finished yet. */
const inFlight = new Map<number, number>()
/** When a team was last tapped or a save of it finished: a poll started before that may be stale for it. */
const touchedAt = new Map<number, number>()

const connectionError = 'Keine Verbindung zum Server. Bitte erneut versuchen.'
const usedCode = 'Dieser Code ist ungültig oder wurde bereits verwendet.'
const notOurQr = 'Das ist kein QR-Code für diese Abstimmung.'
const votingClosed = 'Die Abstimmung ist bereits beendet.'
/** Messages a retry of the same code can't fix. */
const final: string[] = [usedCode, notOurQr, votingClosed]
/** The code being redeemed (for "Erneut versuchen"); none once it is redeemed. */
const currentCode = ref(props.code)
/** The camera is open to scan another code (e.g. after someone else used this one first). */
const scanning = ref(false)

function errorText(e: unknown) {
  if (!(e instanceof ApiError) || e.status === 0) return connectionError
  if (e.status === 429) return 'Zu viele Versuche. Bitte in einer Minute erneut versuchen.'
  return 'Etwas ist schiefgelaufen. Bitte erneut versuchen.'
}

async function redeem(code: string) {
  currentCode.value = code
  try {
    await api.post('/api/public/redeem', { code })
    currentCode.value = undefined
    await router.replace('/v')
    await load()
  } catch (e) {
    if (e instanceof ApiError && e.status === 404) {
      // Maybe this phone already votes: then show its ballot instead of the error.
      if (await tryBallot()) {
        await router.replace('/v')
        return
      }
      message.value = usedCode
    } else if (e instanceof ApiError && e.status === 409) message.value = votingClosed
    else message.value = errorText(e)
    mode.value = 'error'
  }
}

/** True if the visitor has a ballot (or a result) to show. */
async function tryBallot() {
  try {
    await fetchBallot()
    mode.value = 'ballot'
    return true
  } catch (e) {
    if (e instanceof ApiError && e.status === 409) {
      try {
        await loadResult()
        return true
      } catch {
        return false // transient result failure: redeem shows its error state (with retry)
      }
    }
    return false
  }
}

async function fetchBallot() {
  const requestedAt = Date.now()
  applyBallot(await api.get<VoterBallot>('/api/public/ballot'), requestedAt)
}

/**
 * Takes the server's votes, except for teams with a save in flight or touched since the request started (the answer
 * may predate it). A save shown as failed may have reached the server after all (only its response was lost): its
 * mark goes away once the server has what the visitor wanted.
 */
function applyBallot(b: VoterBallot, requestedAt: number) {
  ballot.value = b
  const server = new Map(b.votes.map((v) => [v.teamId, v.optionId]))
  const isFresh = (teamId: number) => !inFlight.get(teamId) && (touchedAt.get(teamId) ?? 0) <= requestedAt
  const updated = new Map(votes.value)
  for (const teamId of new Set([...updated.keys(), ...server.keys()])) {
    if (!isFresh(teamId)) continue
    const optionId = server.get(teamId)
    if (optionId === undefined) updated.delete(teamId)
    else updated.set(teamId, optionId)
  }
  votes.value = updated
  const f = new Map(failed.value)
  for (const [teamId, { wanted }] of failed.value) {
    if (isFresh(teamId) && (server.get(teamId) ?? null) === wanted) f.delete(teamId)
  }
  failed.value = f
}

async function load() {
  try {
    await fetchBallot()
    mode.value = 'ballot'
  } catch (e) {
    if (e instanceof ApiError && e.status === 409) await loadResult()
    else if (e instanceof ApiError && (e.status === 401 || e.status === 403 || e.status === 404)) mode.value = 'noSession'
    else if (mode.value === 'ballot') throw e // poll: keep the ballot, the timer retries
    else {
      message.value = errorText(e)
      mode.value = 'error'
    }
  }
}

async function loadResult() {
  try {
    result.value = await api.get<VoterResult>('/api/public/result')
  } catch (e) {
    if (e instanceof ApiError && (e.status === 401 || e.status === 403 || e.status === 404)) {
      result.value = null // session ended or result unavailable: thank-you screen
    } else {
      throw e // transient (chaos/network): stay on the ballot, the poll retries (409 → loadResult again)
    }
  }
  mode.value = 'result'
}

const poll = () => load()

// ---- Scanning another code -------------------------------------------------------------------------

/** The issuing screen's QR codes hold <origin>/v/<code>; a bare code works too. */
function codeFromQr(text: string) {
  let path = text.trim()
  try {
    path = new URL(path).pathname
  } catch {
    // not a URL: maybe a bare code
  }
  return /^(?:\/v\/)?([A-Za-z0-9_-]{22})$/.exec(path)?.[1] ?? null
}

function onScan(text: string) {
  scanning.value = false
  const code = codeFromQr(text)
  if (!code) {
    message.value = notOurQr
    mode.value = 'error'
    return
  }
  mode.value = 'loading'
  void redeem(code)
}

// ---- Voting ----------------------------------------------------------------------------------

const used = computed(() => {
  const counts = new Map<number, number>()
  for (const optionId of votes.value.values()) counts.set(optionId, (counts.get(optionId) ?? 0) + 1)
  return counts
})
const left = (optionId: number, count: number) => count - (used.value.get(optionId) ?? 0)

function vote(teamId: number, optionId: number) {
  const previous = votes.value.get(teamId)
  const next = previous === optionId ? null : optionId
  const updated = new Map(votes.value)
  if (next === null) updated.delete(teamId)
  else updated.set(teamId, next)
  votes.value = updated
  const f = new Map(failed.value)
  f.delete(teamId)
  failed.value = f

  touchedAt.set(teamId, Date.now())
  inFlight.set(teamId, (inFlight.get(teamId) ?? 0) + 1)
  const run = queue.then(async () => {
    try {
      await api.put('/api/public/votes', { teamId, optionId: next })
    } catch (e) {
      // Undo the tap, unless a later tap of this team already changed it again.
      if ((votes.value.get(teamId) ?? null) === next) {
        const restored = new Map(votes.value)
        if (previous === undefined) restored.delete(teamId)
        else restored.set(teamId, previous)
        votes.value = restored
      }
      const reason =
        e instanceof ApiError && e.status === 409
          ? 'Nicht gespeichert: keine Stimmen dieser Art mehr übrig, oder die Abstimmung ist beendet.'
          : 'Nicht gespeichert.'
      failed.value = new Map(failed.value).set(teamId, { wanted: next, reason, retryable: canRetry(e) })
    } finally {
      inFlight.set(teamId, (inFlight.get(teamId) ?? 1) - 1)
      touchedAt.set(teamId, Date.now())
    }
  })
  queue = run
  // After a failure, ask the server what it actually has (the save may have arrived, or the counts differ).
  void run.then(() => {
    if (failed.value.has(teamId)) load().catch(() => {})
  })
}

/** Saves what the visitor wanted for a team again: the tap was taken back, so tap towards it once more. */
function retryVote(teamId: number) {
  const f = failed.value.get(teamId)
  if (!f) return
  const current = votes.value.get(teamId)
  if (f.wanted === null && current !== undefined) vote(teamId, current) // tapping the selected option removes it
  else if (f.wanted !== null && current !== f.wanted) vote(teamId, f.wanted)
  else {
    // The server already has it (a poll brought it in): nothing to send.
    const rest = new Map(failed.value)
    rest.delete(teamId)
    failed.value = rest
  }
  return queue
}

/** Retries the redeeming of the scanned code, or the ballot's load. */
const retryStart = () => (currentCode.value ? redeem(currentCode.value) : load())


// ---- Closing time ----------------------------------------------------------------------------

const now = ref(Date.now())
let clock: ReturnType<typeof setInterval> | undefined
const closingText = computed(() => {
  const at = ballot.value?.closesAt
  if (!at) return ''
  const end = new Date(at)
  const time = new Intl.DateTimeFormat('de-AT', { hour: '2-digit', minute: '2-digit' }).format(end)
  const minutes = Math.max(0, Math.ceil((end.getTime() - now.value) / 60000))
  const rest = minutes >= 60 ? `${Math.floor(minutes / 60)} Std. ${minutes % 60} Min.` : `${minutes} Min.`
  return `Abstimmung endet um ${time} · noch ${rest}`
})

// ---- Now pitching: highlight and scroll to it ----------------------------------------------------

watch(
  () => ballot.value?.currentTeamId,
  async (id, old) => {
    if (id == null || id === old) return
    await nextTick()
    document.getElementById(`team-${id}`)?.scrollIntoView({ behavior: 'smooth', block: 'center' })
  },
)

onMounted(() => {
  clock = setInterval(() => (now.value = Date.now()), 15000)
  if (props.code) void redeem(props.code)
  else void load()
})
onBeforeUnmount(() => clearInterval(clock))
</script>

<template>
  <main class="voter">
    <header class="bar">
      <img :src="logo" alt="" class="logo" />
      <div class="what">
        <strong>{{ ballot?.contestName ?? result?.stageName ?? 'Publikumsvoting' }}</strong>
        <span v-if="ballot" class="sub">{{ ballot.stageName }}</span>
      </div>
      <PollTimer v-if="mode === 'ballot'" :interval-ms="10000" :action="poll" />
    </header>

    <div v-if="mode === 'loading'" class="center muted">Einen Moment …</div>

    <div v-else-if="mode === 'error' || mode === 'noSession'" class="center stack">
      <ErrorBar v-if="mode === 'error'" class="wide" :message="message" :retry="final.includes(message) ? null : retryStart" />
      <p v-else>Zum Abstimmen bitte einen QR-Code scannen.</p>
      <!-- E.g. two visitors scanned the same tile: the slower one scans the tile's new code. -->
      <template v-if="mode === 'noSession' || message === usedCode || message === notOurQr">
        <div v-if="scanning" class="scan">
          <QrCamera hint="Den QR-Code mit der Kamera-App des Handys scannen." @scan="onScan" />
          <button type="button" @click="scanning = false">Abbrechen</button>
        </div>
        <button v-else type="button" class="primary" @click="scanning = true">Neuen QR-Code scannen</button>
      </template>
    </div>

    <template v-else-if="mode === 'ballot' && ballot">
      <section class="summary">
        <p v-if="closingText" class="closing">{{ closingText }}</p>
        <ul class="left">
          <li v-for="o in ballot.options" :key="o.id" :class="{ none: left(o.id, o.count) <= 0 }">
            {{ o.name }}: noch {{ left(o.id, o.count) }} von {{ o.count }}
          </li>
        </ul>
      </section>

      <ol class="teams">
        <li
          v-for="t in ballot.teams"
          :id="`team-${t.id}`"
          :key="t.id"
          class="team"
          :class="{ live: t.id === ballot.currentTeamId, voted: votes.has(t.id) }"
        >
          <div class="team-head">
            <div>
              <h2>{{ t.title }}</h2>
              <p v-if="t.subtitle" class="muted subtitle">{{ t.subtitle }}</p>
            </div>
            <span v-if="t.id === ballot.currentTeamId" class="badge live-badge">Pitcht gerade</span>
          </div>
          <div class="options">
            <button
              v-for="o in ballot.options"
              :key="o.id"
              type="button"
              class="option"
              :class="{ selected: votes.get(t.id) === o.id }"
              :aria-pressed="votes.get(t.id) === o.id"
              :disabled="votes.get(t.id) !== o.id && left(o.id, o.count) <= 0"
              @click="vote(t.id, o.id)"
            >
              {{ o.name }} · {{ fmtPoints(o.points) }}
            </button>
          </div>
          <ErrorBar
            v-if="failed.get(t.id)"
            class="vote-error"
            :message="failed.get(t.id)!.reason"
            :retry="failed.get(t.id)!.retryable ? () => retryVote(t.id) : null"
          />
        </li>
      </ol>
      <p class="muted hint">Die Stimmen werden sofort gespeichert und können bis zum Ende der Abstimmung geändert werden.</p>
    </template>

    <template v-else-if="mode === 'result'">
      <section v-if="result?.visible" class="result">
        <h1>Ergebnis</h1>
        <p class="muted">{{ result.stageName }}</p>
        <ol class="ranking">
          <li v-for="r in result.ranking" :key="r.title + r.rank">
            <span class="rank">{{ r.rank }}.</span>
            <span class="name">
              <strong>{{ r.title }}</strong>
              <span v-if="r.subtitle" class="muted small">{{ r.subtitle }}</span>
            </span>
            <span class="points">{{ fmtPoints(r.points) }}</span>
          </li>
        </ol>
        <p class="thanks">Danke fürs Abstimmen!</p>
      </section>
      <div v-else class="center stack">
        <p class="thanks">Danke fürs Abstimmen!</p>
        <p class="muted">Die Abstimmung ist beendet.</p>
      </div>
    </template>
  </main>
</template>

<style scoped>
.voter {
  display: flex;
  flex-direction: column;
  min-height: 100dvh;
  max-width: 44rem;
  margin: 0 auto;
  /* No double-tap zoom while tapping quickly. */
  touch-action: manipulation;
}
.bar {
  position: sticky;
  top: 0;
  z-index: 2;
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.6rem 1rem;
  background: var(--header);
  color: var(--header-text);
}
.bar .logo {
  height: 1.6rem;
  flex: none;
}
.what {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  line-height: 1.2;
}
.what strong,
.what .sub {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.what .sub {
  opacity: 0.8;
  font-size: 0.9rem;
}
/* Error bars: the full width of the column, left-aligned. */
.error-bar.wide {
  width: min(28rem, 100%);
  text-align: start;
}
.error-bar.vote-error {
  margin: 0.6rem 0 0;
}
.center {
  flex: 1;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  padding: 2rem 1.25rem;
  text-align: center;
}
.scan {
  width: min(100%, 26rem);
  display: grid;
  gap: 0.5rem;
  justify-items: center;
}
.scan .qr-camera {
  width: 100%;
}
.summary {
  position: sticky;
  top: 3rem;
  z-index: 1;
  padding: 0.5rem 1rem;
  background: var(--bg);
  border-bottom: 1px solid var(--border);
}
.closing {
  margin: 0 0 0.35rem;
  font-weight: 600;
}
.left {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-wrap: wrap;
  gap: 0.35rem 1rem;
  font-size: 0.95rem;
}
.left .none {
  color: var(--muted);
}
.teams {
  list-style: none;
  margin: 0;
  padding: 0.75rem 1rem;
  display: grid;
  gap: 0.75rem;
}
.team {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--radius);
  box-shadow: var(--shadow);
  padding: 0.75rem 0.9rem;
  scroll-margin-top: 7rem;
}
.team.voted {
  border-color: var(--accent);
}
.team.live {
  border-color: var(--live);
  box-shadow: 0 0 0 2px var(--live);
}
.team-head {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  gap: 0.5rem;
}
.team h2 {
  margin: 0;
  font-size: 1.15rem;
  font-variant-caps: normal;
  letter-spacing: 0;
}
.subtitle {
  margin: 0.15rem 0 0;
}
.live-badge {
  background: var(--live);
  color: var(--live-text);
  white-space: nowrap;
}
.options {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  margin-top: 0.6rem;
}
.option {
  flex: 1 1 9rem;
  min-height: 2.75rem;
  touch-action: manipulation;
  -webkit-tap-highlight-color: transparent;
}
.option.selected {
  background: var(--accent);
  border-color: var(--accent);
  color: var(--accent-text);
  font-weight: 600;
}
.hint {
  padding: 0 1rem 1.5rem;
  font-size: 0.9rem;
}
.result {
  padding: 1.25rem 1rem;
}
.result h1 {
  margin-bottom: 0;
}
.ranking {
  list-style: none;
  padding: 0;
  display: grid;
  gap: 0.5rem;
}
.ranking li {
  display: grid;
  grid-template-columns: 2.5rem 1fr auto;
  align-items: baseline;
  gap: 0.5rem;
  padding: 0.5rem 0.75rem;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--radius);
}
.ranking .rank {
  font-weight: 700;
  text-align: right;
}
.ranking .name {
  display: flex;
  flex-direction: column;
}
.ranking .points {
  white-space: nowrap;
}
.thanks {
  font-size: 1.3rem;
  font-weight: 600;
  text-align: center;
}
</style>
