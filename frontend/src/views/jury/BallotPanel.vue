<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { api, ApiError, canRetry, errorMessage, isSessionError } from '../../api'
import { fmt, range } from '../../format'
import type { Ballot, Criterion } from '../../types'
import PollTimer from '../../components/PollTimer.vue'
import logo from '../../assets/logo.svg'
import EntityIcon from '../../components/EntityIcon.vue'
import ErrorBar from '../../components/ErrorBar.vue'
import { useWakeLock } from '../../wakeLock'

const props = defineProps<{ initial: Ballot }>()
const emit = defineEmits<{ ended: [] }>()
// The screen stays on while the ballot is shown: jurors score during the pitches without touching the phone.
useWakeLock()

const key = (teamId: number, criterionId: number) => `${teamId}:${criterionId}`

const ballot = ref<Ballot>(props.initial)
const scores = reactive(new Map<string, number>())
/** Keys whose last save failed: the score that wasn't saved, why, and whether trying again can help. */
const failed = reactive(new Map<string, { score: number; message: string; retryable: boolean }>())
/** When a key was last tapped or a save of it finished, so a poll started earlier doesn't overwrite it. */
const changedAt = new Map<string, number>()
/** Saves per key that haven't finished yet: a poll doesn't overwrite them either. */
const inFlight = new Map<string, number>()

function applyServerVotes(b: Ballot, requestedAt: number) {
  const server = new Map(b.votes.map((v) => [key(v.teamId, v.criterionId), v.score]))
  for (const k of new Set([...scores.keys(), ...server.keys()])) {
    if (inFlight.get(k) || (changedAt.get(k) ?? 0) > requestedAt) continue
    const s = server.get(k)
    if (s === undefined) scores.delete(k)
    else scores.set(k, s)
  }
}
applyServerVotes(props.initial, 0)

const selectedTeamId = ref<number | null>(props.initial.currentTeamId ?? props.initial.teams[0]?.id ?? null)
let lastCurrentTeamId = props.initial.currentTeamId

const teamIndex = computed(() => ballot.value.teams.findIndex((t) => t.id === selectedTeamId.value))
const team = computed(() => ballot.value.teams[teamIndex.value] ?? null)

function scoredCount(teamId: number) {
  return ballot.value.criteria.filter((c) => scores.has(key(teamId, c.id))).length
}
const isComplete = (teamId: number) => scoredCount(teamId) === ballot.value.criteria.length

const teamTotal = computed(() => {
  if (!team.value) return 0
  return ballot.value.criteria.reduce((sum, c) => sum + c.weight * (scores.get(key(team.value!.id, c.id)) ?? 0), 0)
})
const maxTotal = computed(() => ballot.value.criteria.reduce((sum, c) => sum + c.weight * c.maxScore, 0))

async function poll() {
  const requestedAt = Date.now()
  try {
    const b = await api.get<Ballot>('/api/jury/ballot')
    ballot.value = b
    applyServerVotes(b, requestedAt)
    // Follow the "now pitching" marker when the admin moves it; otherwise keep the juror's selection.
    if (b.currentTeamId !== lastCurrentTeamId) {
      lastCurrentTeamId = b.currentTeamId
      if (b.currentTeamId != null) selectedTeamId.value = b.currentTeamId
    }
    if (!b.teams.some((t) => t.id === selectedTeamId.value)) selectedTeamId.value = b.teams[0]?.id ?? null
  } catch (e) {
    if (isSessionError(e)) emit('ended')
    throw e
  }
}

async function vote(criterion: Criterion, score: number, teamId = team.value?.id) {
  if (teamId === undefined) return
  const k = key(teamId, criterion.id)
  const previous = scores.get(k)
  scores.set(k, score)
  failed.delete(k)
  changedAt.set(k, Date.now())
  inFlight.set(k, (inFlight.get(k) ?? 0) + 1)
  try {
    await api.put('/api/jury/votes', { teamId, criterionId: criterion.id, score })
  } catch (e) {
    if (e instanceof ApiError && (e.status === 401 || e.status === 403)) {
      emit('ended') // session gone: contest ended or juror removed
      return
    }
    if (scores.get(k) === score) {
      if (previous === undefined) scores.delete(k)
      else scores.set(k, previous)
    }
    failed.set(k, { score, message: errorMessage(e), retryable: canRetry(e) })
  } finally {
    inFlight.set(k, (inFlight.get(k) ?? 1) - 1)
    changedAt.set(k, Date.now())
  }
}

/** The failed save of a criterion of the shown team, if any. */
const failureOf = (c: Criterion) => (team.value ? failed.get(key(team.value.id, c.id)) : undefined)
/** Sends the score that wasn't saved again, if that can help. */
function retryOf(c: Criterion) {
  const t = team.value
  const f = failureOf(c)
  return t && f?.retryable ? () => vote(c, f.score, t.id) : null
}

function go(offset: number) {
  const next = ballot.value.teams[teamIndex.value + offset]
  if (next) selectedTeamId.value = next.id
}
</script>

<template>
  <section class="ballot">
    <header class="bar">
      <img :src="logo" alt="" class="logo" />
      <div class="who">
        <strong>{{ ballot.contestName }}<template v-if="ballot.stageCount > 1"> · {{ ballot.stageName }}</template></strong>
      </div>
      <PollTimer :interval-ms="10000" :action="poll" />
    </header>

    <nav class="teams" aria-label="Teams">
      <button
        v-for="t in ballot.teams"
        :key="t.id"
        type="button"
        class="chip"
        :class="{ active: t.id === selectedTeamId, done: isComplete(t.id) }"
        @click="selectedTeamId = t.id"
      >
        <span v-if="t.id === ballot.currentTeamId" class="live" title="Pitcht gerade">●</span>
        {{ t.title }}
        <span v-if="isComplete(t.id)" aria-label="vollständig">✓</span>
      </button>
    </nav>

    <div v-if="!team" class="muted empty">Noch keine Teams.</div>

    <article v-else class="team">
      <div class="team-head">
        <div>
          <h1><EntityIcon kind="team" /> {{ team.title }}</h1>
          <p v-if="team.subtitle" class="muted subtitle">{{ team.subtitle }}</p>
        </div>
        <span v-if="team.id === ballot.currentTeamId" class="badge live-badge">Pitcht gerade</span>
      </div>

      <div v-for="c in ballot.criteria" :key="c.id" class="criterion" :class="{ failed: failed.has(key(team.id, c.id)) }">
        <div class="criterion-head">
          <h2>{{ c.name }}</h2>
          <span class="muted weight">× {{ fmt(c.weight) }}</span>
        </div>
        <p v-if="c.description" class="muted description">{{ c.description }}</p>
        <div class="scores" role="radiogroup" :aria-label="c.name">
          <button
            v-for="s in range(c.minScore, c.maxScore)"
            :key="s"
            type="button"
            role="radio"
            :aria-checked="scores.get(key(team.id, c.id)) === s"
            class="score"
            :class="{ selected: scores.get(key(team.id, c.id)) === s }"
            @click="vote(c, s)"
          >
            {{ s }}
          </button>
        </div>
        <ErrorBar
          v-if="failureOf(c)"
          class="vote-error"
          :message="`Bewertung ${failureOf(c)!.score} nicht gespeichert: ${failureOf(c)!.message}`"
          :retry="retryOf(c)"
        />
      </div>

      <p class="muted total">
        Vergebene Punkte: <strong>{{ fmt(teamTotal) }}</strong> / {{ fmt(maxTotal) }} · {{ scoredCount(team.id) }} von
        {{ ballot.criteria.length }} bewertet
      </p>
    </article>

    <footer v-if="team" class="pager">
      <button type="button" :disabled="teamIndex <= 0" @click="go(-1)">‹ Zurück</button>
      <span class="muted">{{ teamIndex + 1 }} / {{ ballot.teams.length }}</span>
      <button type="button" :disabled="teamIndex >= ballot.teams.length - 1" @click="go(1)">Weiter ›</button>
    </footer>
  </section>
</template>

<style scoped>
.ballot {
  display: flex;
  flex-direction: column;
  min-height: 100dvh;
  max-width: 44rem;
  width: 100%;
  margin: 0 auto;
}
.bar {
  position: sticky;
  top: 0;
  z-index: 2;
  display: flex;
  justify-content: space-between;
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
.who {
  flex: 1;
  display: flex;
  flex-direction: column;
  line-height: 1.2;
  min-width: 0;
}
.who .muted {
  color: inherit;
  opacity: 0.75;
}
.who strong {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.teams {
  display: flex;
  gap: 0.4rem;
  overflow-x: auto;
  padding: 0.6rem 1rem;
  scrollbar-width: thin;
}
.chip {
  flex: none;
  border: 1px solid var(--border);
  background: var(--surface);
  border-radius: 999px;
  padding: 0.35rem 0.8rem;
  font-size: 0.9rem;
}
.chip.active {
  background: var(--accent);
  border-color: var(--accent);
  color: var(--accent-text);
}
.chip.done:not(.active) {
  border-color: var(--ok);
}
.live {
  color: var(--live);
}
.chip.active .live {
  color: inherit;
}
.team {
  padding: 0 1rem 1rem;
  flex: 1;
}
.team-head {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  gap: 0.5rem;
  margin: 0.5rem 0 1rem;
}
.team-head h1 {
  margin: 0;
  font-size: 1.6rem;
}
.team-head .subtitle {
  padding-left: 2.1rem; /* aligned with the team name, after the icon */
}
.team-head p {
  margin: 0.2rem 0 0;
}
.live-badge {
  background: var(--live);
  color: var(--live-text);
}
.criterion {
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--radius);
  padding: 0.8rem;
  margin-bottom: 0.75rem;
}
.error-bar.vote-error {
  margin: 0.6rem 0 0;
}
.criterion.failed {
  border-color: var(--danger);
}
.criterion-head {
  display: flex;
  justify-content: space-between;
  align-items: baseline;
  gap: 0.5rem;
}
.criterion h2 {
  font-size: 1.05rem;
  margin: 0;
}
.description {
  margin: 0.25rem 0 0;
  font-size: 0.9rem;
}
.scores {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(2.9rem, 1fr));
  gap: 0.4rem;
  margin-top: 0.6rem;
}
.score {
  /* No double-tap zoom while tapping scores quickly. */
  touch-action: manipulation;
  height: 2.9rem;
  font-size: 1.1rem;
  font-weight: 600;
  border-radius: 10px;
  border: 1px solid var(--border);
  background: var(--bg);
}
.score.selected {
  background: var(--accent);
  border-color: var(--accent);
  color: var(--accent-text);
}
.small {
  font-size: 0.85rem;
  margin: 0.4rem 0 0;
}
.total {
  text-align: center;
}
.pager {
  position: sticky;
  bottom: 0;
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 0.6rem 1rem calc(0.6rem + env(safe-area-inset-bottom));
  background: var(--bg);
  border-top: 1px solid var(--border);
}
.empty {
  padding: 2rem;
  text-align: center;
}
</style>
