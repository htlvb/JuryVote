<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { api, errorMessage } from '../../api'
import { fmt, fmtPercent } from '../../format'
import type { Results } from '../../types'
import PollTimer from '../../components/PollTimer.vue'
import EntityIcon from '../../components/EntityIcon.vue'
import NameTag from '../../components/NameTag.vue'

const props = defineProps<{ id: string }>()

const results = ref<Results | null>(null)
const error = ref('')
const detailTeamId = ref<number | null>(null)

async function load() {
  try {
    results.value = await api.get<Results>(`/api/admin/contests/${props.id}/results`)
    error.value = ''
    if (detailTeamId.value == null || !results.value.contest.teams.some((t) => t.id === detailTeamId.value))
      detailTeamId.value = results.value.contest.teams[0]?.id ?? null
  } catch (e) {
    error.value = errorMessage(e)
    throw e
  }
}
onMounted(() => load().catch(() => {}))

/** Marks the team that is pitching now (jury devices jump to it). Clicking the marked team again clears it. */
async function setCurrentTeam(teamId: number) {
  const r = results.value
  if (!r) return
  const previous = r.contest.currentTeamId
  const next = previous === teamId ? null : teamId
  r.contest.currentTeamId = next
  error.value = ''
  try {
    await api.put(`/api/admin/contests/${props.id}/current-team`, { teamId: next })
    await load()
  } catch (e) {
    r.contest.currentTeamId = previous
    error.value = errorMessage(e)
  }
}

const contest = computed(() => results.value?.contest)
const cell = (jurorId: number, teamId: number) =>
  results.value?.cells.find((c) => c.jurorId === jurorId && c.teamId === teamId)
const score = (jurorId: number, teamId: number, criterionId: number) =>
  results.value?.votes.find((v) => v.jurorId === jurorId && v.teamId === teamId && v.criterionId === criterionId)?.score
const detailScore = computed(() => results.value?.ranking.find((r) => r.teamId === detailTeamId.value))
const average = (criterionId: number) => detailScore.value?.criteria.find((c) => c.criterionId === criterionId)?.average

function exportCsv() {
  const r = results.value
  if (!r) return
  const c = r.contest
  const quote = (v: unknown) => `"${String(v ?? '').replace(/"/g, '""')}"`
  const rows: unknown[][] = [
    ['Rank', 'Team', 'Subtitle', 'Total', 'Percent', ...c.criteria.map((x) => `Avg ${x.name} (×${x.weight})`)],
    ...r.ranking.map((t) => [
      t.rank,
      t.title,
      t.subtitle,
      t.total.toFixed(3),
      t.percent.toFixed(1),
      ...c.criteria.map((x) => t.criteria.find((a) => a.criterionId === x.id)?.average?.toFixed(3) ?? ''),
    ]),
    [],
    ['Juror', 'Team', ...c.criteria.map((x) => x.name), 'Weighted sum'],
    ...c.jurors.flatMap((j) =>
      c.teams.map((t) => [j.name, t.title, ...c.criteria.map((x) => score(j.id, t.id, x.id) ?? ''), cell(j.id, t.id)?.weightedSum ?? '']),
    ),
  ]
  const csv = rows.map((row) => row.map(quote).join(',')).join('\r\n')
  const link = document.createElement('a')
  link.href = URL.createObjectURL(new Blob(['﻿' + csv], { type: 'text/csv;charset=utf-8' }))
  link.download = `${c.name.replace(/[^\w-]+/g, '_')}_results.csv`
  link.click()
  URL.revokeObjectURL(link.href)
}
</script>

<template>
  <p v-if="error && !results" class="error">{{ error }}</p>
  <template v-if="results && contest">
    <div class="head">
      <div>
        <p class="muted crumbs"><RouterLink :to="`/admin/contests/${contest.id}`">{{ contest.name }}</RouterLink> /</p>
        <h1>Results</h1>
      </div>
      <div class="actions">
        <PollTimer v-if="contest.isOpen" :interval-ms="5000" :action="load" />
        <span v-else class="badge ended">Ended</span>
        <button type="button" @click="exportCsv">Export CSV</button>
        <RouterLink v-if="!contest.isOpen" class="button primary" :to="`/admin/contests/${contest.id}/presentation`">
          Presentation
        </RouterLink>
      </div>
    </div>
    <p v-if="error" class="error">{{ error }}</p>

    <section v-if="contest.isOpen && contest.teams.length" class="card">
      <h2>Now pitching</h2>
      <div class="pitching" role="group" aria-label="Now pitching">
        <button
          v-for="t in contest.teams"
          :key="t.id"
          type="button"
          class="pitch"
          :class="{ live: t.id === contest.currentTeamId }"
          :aria-pressed="t.id === contest.currentTeamId"
          :title="t.id === contest.currentTeamId ? 'Click again to clear' : 'Mark as pitching now'"
          @click="setCurrentTeam(t.id)"
        >
          <NameTag kind="team" :name="t.title" />
        </button>
      </div>
      <p class="muted small">Jury devices jump to the marked team. Click it again to clear the mark.</p>
    </section>

    <div class="stats">
      <div class="card stat">
        <span class="muted"><EntityIcon kind="juror" /> Jury members</span><strong>{{ contest.jurors.length }}</strong>
      </div>
      <div class="card stat">
        <span class="muted"><EntityIcon kind="team" /> Teams</span><strong>{{ contest.teams.length }}</strong>
      </div>
      <div class="card stat" :class="{ warn: results.missingVotes > 0 }">
        <span class="muted">Missing votes</span><strong>{{ results.missingVotes }}</strong>
      </div>
      <div class="card stat"><span class="muted">Max. points</span><strong>{{ fmt(results.maxTotal) }}</strong></div>
    </div>

    <section class="card">
      <h2>Ranking</h2>
      <div class="scroll">
        <table class="ranking">
          <thead>
            <tr>
              <th class="num">#</th>
              <th><EntityIcon kind="team" /> Team</th>
              <th class="num">Points</th>
              <th class="num">%</th>
              <th v-for="c in contest.criteria" :key="c.id" class="num" :title="c.name">
                {{ c.name }} <span class="muted">×{{ fmt(c.weight) }}</span>
              </th>
              <th class="num">Jury complete</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="t in results.ranking" :key="t.teamId">
              <td class="num rank">{{ t.rank }}</td>
              <td>
                <div class="team-cell">
                  <NameTag kind="team" :name="t.title" />
                  <div v-if="t.subtitle" class="muted small subtitle">{{ t.subtitle }}</div>
                </div>
              </td>
              <td class="num"><strong>{{ fmt(t.total) }}</strong></td>
              <td class="num">{{ fmtPercent(t.percent) }}</td>
              <td v-for="a in t.criteria" :key="a.criterionId" class="num">{{ fmt(a.average) }}</td>
              <td class="num" :class="{ missing: t.jurorsComplete < contest.jurors.length }">
                {{ t.jurorsComplete }} / {{ contest.jurors.length }}
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <p class="muted small">
        Points = Σ weight × average score per criterion (averaged over the jury members who scored it).
      </p>
    </section>

    <section class="card">
      <h2>Votes per jury member</h2>
      <p v-if="!contest.jurors.length" class="muted">No jury members yet.</p>
      <div v-else class="scroll">
        <table>
          <thead>
            <tr>
              <th class="corner">
                <div class="axes">
                  <span><EntityIcon kind="juror" /> Jury ↓</span>
                  <span><EntityIcon kind="team" /> Team →</span>
                </div>
              </th>
              <th v-for="t in contest.teams" :key="t.id" class="num team-col">
                <NameTag kind="team" :name="t.title" />
              </th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="j in contest.jurors" :key="j.id">
              <td><NameTag kind="juror" :name="j.name" /></td>
              <td
                v-for="t in contest.teams"
                :key="t.id"
                class="num"
                :class="{ missing: (cell(j.id, t.id)?.missing ?? 0) > 0 }"
                :title="`${cell(j.id, t.id)?.missing ?? 0} missing`"
              >
                {{ cell(j.id, t.id)?.scored ? fmt(cell(j.id, t.id)?.weightedSum) : '–' }}
                <span v-if="(cell(j.id, t.id)?.missing ?? 0) > 0" class="small">({{ cell(j.id, t.id)?.missing }} missing)</span>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>

    <section v-if="contest.teams.length && contest.jurors.length" class="card">
      <div class="row">
        <h2>Details</h2>
        <EntityIcon kind="team" class="select-icon" />
        <select v-model="detailTeamId" aria-label="Team">
          <option v-for="t in contest.teams" :key="t.id" :value="t.id">{{ t.title }}</option>
        </select>
      </div>
      <div class="scroll">
        <table>
          <thead>
            <tr>
              <th aria-label="Jury"></th>
              <th v-for="c in contest.criteria" :key="c.id" class="num">
                {{ c.name }} <span class="muted">({{ c.minScore }}–{{ c.maxScore }})</span>
              </th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="j in contest.jurors" :key="j.id">
              <td><NameTag kind="juror" :name="j.name" /></td>
              <td
                v-for="c in contest.criteria"
                :key="c.id"
                class="num"
                :class="{ missing: score(j.id, detailTeamId!, c.id) === undefined }"
              >
                {{ score(j.id, detailTeamId!, c.id) ?? '–' }}
              </td>
            </tr>
          </tbody>
          <tfoot>
            <tr>
              <th>Average</th>
              <th v-for="c in contest.criteria" :key="c.id" class="num">{{ fmt(average(c.id)) }}</th>
            </tr>
          </tfoot>
        </table>
      </div>
    </section>
  </template>
</template>

<style scoped>
.head {
  display: flex;
  flex-wrap: wrap;
  justify-content: space-between;
  align-items: flex-end;
  gap: 1rem;
}
.crumbs {
  margin: 0;
}
.actions {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  align-items: center;
  margin-bottom: 1rem;
}
/* Matrix: which axis is which */
.corner {
  vertical-align: bottom;
}
.corner .axes {
  display: flex;
  justify-content: space-between;
  gap: 1.5rem;
  font-weight: 400;
  color: var(--muted);
  white-space: nowrap;
}
.team-col {
  background: var(--accent-soft);
  vertical-align: bottom;
}
/* Ranking: rather scroll horizontally than wrap team names over several lines */
.team-cell {
  /* natural width up to 36rem: names only wrap beyond that, the table scrolls instead */
  width: max-content;
  min-width: 12rem;
  max-width: 36rem;
}
.ranking td.num,
.ranking th.num {
  white-space: nowrap;
}
.subtitle {
  padding-left: 1.4em; /* aligned with the team name, after the icon */
}
.row .select-icon {
  margin-right: -0.5rem;
}
.row select {
  width: auto;
}
.pitching {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
}
.pitch {
  max-width: 100%;
  overflow-wrap: anywhere;
  text-align: left;
}
.pitch.live,
.pitch.live:hover:not(:disabled) {
  background: var(--live);
  border-color: var(--live);
  color: var(--live-text);
  font-weight: 600;
}
.stats {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(9rem, 1fr));
  gap: 0.75rem;
  margin-bottom: 1rem;
}
.stat {
  display: flex;
  flex-direction: column;
  margin: 0;
}
.stat strong {
  font-size: 1.6rem;
}
.stat.warn strong {
  color: var(--warn);
}
.scroll {
  overflow-x: auto;
}
.rank {
  font-weight: 700;
  font-size: 1.1rem;
}
.missing {
  background: var(--warn-bg);
}
.small {
  font-size: 0.8rem;
}
.row {
  display: flex;
  gap: 1rem;
  align-items: center;
}
.row h2 {
  margin: 0;
}
</style>
