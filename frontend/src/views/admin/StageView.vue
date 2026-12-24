<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { api, errorMessage } from '../../api'
import { fmt, fmtDate, fmtPercent } from '../../format'
import type { CriterionInput, Results, Stage } from '../../types'
import PollTimer from '../../components/PollTimer.vue'
import EntityIcon from '../../components/EntityIcon.vue'
import NameTag from '../../components/NameTag.vue'
import JurorScanner from '../../components/JurorScanner.vue'

const props = defineProps<{ id: string }>()

const router = useRouter()
const results = ref<Results | null>(null)
const error = ref('')
const notice = ref('')
const detailTeamId = ref<number | null>(null)

// Editable copies; polling doesn't overwrite what the admin is editing.
const criteria = ref<CriterionInput[]>([])
const scanning = ref(false)
const jurorNames = ref<Record<number, string>>({})

const base = computed(() => `/api/admin/stages/${props.id}`)

function syncEditors(s: Stage, force: boolean) {
  if (force || !criteriaDirty.value) criteria.value = s.criteria.map((x) => ({ ...x }))
  const names: Record<number, string> = {}
  for (const j of s.jurors) names[j.id] = force || jurorNames.value[j.id] === undefined ? j.name : jurorNames.value[j.id]
  jurorNames.value = names
}

async function load(force = false) {
  try {
    const previous = results.value?.stage
    results.value = await api.get<Results>(`${base.value}/results`)
    error.value = ''
    syncEditors(results.value.stage, force || !previous)
    if (detailTeamId.value == null || !results.value.stage.teams.some((t) => t.id === detailTeamId.value))
      detailTeamId.value = results.value.stage.teams[0]?.id ?? null
  } catch (e) {
    error.value = errorMessage(e)
    throw e
  }
}
onMounted(() => load().catch(() => {}))

/** Runs an admin action, shows its outcome and reloads. */
async function run(action: () => Promise<unknown>, success: string) {
  error.value = ''
  notice.value = ''
  try {
    await action()
    notice.value = success
    await load(true)
  } catch (e) {
    error.value = errorMessage(e)
  }
}

const saveCriteria = () => run(() => api.put(`${base.value}/criteria`, { criteria: criteria.value }), 'Criteria saved.')
const renameJuror = (jurorId: number) =>
  run(() => api.put(`${base.value}/jurors/${jurorId}/name`, { name: jurorNames.value[jurorId] }), 'Jury member renamed.')

function removeJuror(jurorId: number, jurorName: string) {
  if (!confirm(`Remove ${jurorName}? Their votes are deleted and their device is locked.`)) return
  void run(() => api.del(`${base.value}/jurors/${jurorId}`), 'Jury member removed.')
}

async function closeStage() {
  const s = stage.value
  if (!s) return
  const message = s.isLast
    ? 'Close this stage and end the contest? Voting stops for everyone and the contest is archived. This can’t be undone.'
    : 'Close this stage? Voting stops, the advancing teams go on to the next stage, which opens now. This can’t be undone.'
  if (!confirm(message)) return
  error.value = ''
  try {
    await api.post(`${base.value}/close`)
    if (s.isLast) await load(true)
    else {
      // Continue with the stage that just opened.
      const contest = await api.get<{ stages: { id: number; position: number }[] }>(`/api/admin/contests/${s.contestId}`)
      const next = contest.stages.find((x) => x.position === s.position + 1)
      if (next) await router.push(`/admin/stages/${next.id}`)
      else await load(true)
    }
  } catch (e) {
    error.value = errorMessage(e)
  }
}

function move<T>(list: T[], index: number, offset: number) {
  const target = index + offset
  if (target < 0 || target >= list.length) return
  const [item] = list.splice(index, 1)
  list.splice(target, 0, item)
}
const addCriterion = () =>
  criteria.value.push({ id: null, name: '', description: '', weight: 1, minScore: 0, maxScore: 5 })
const criteriaDirty = computed(() => JSON.stringify(criteria.value) !== JSON.stringify(results.value?.stage.criteria ?? []))

const isOpen = computed(() => results.value?.stage.status === 'open')
/** Criteria can be prepared before the stage opens and adjusted while it runs. */
const editable = computed(() => results.value?.stage.status !== 'closed')
const structureEditable = computed(() => editable.value && !results.value?.stage.structureLocked)
const statusLabel = computed(() => ({ planned: 'Not yet open', open: 'Open', closed: 'Closed' })[results.value?.stage.status ?? 'open'])

/** Marks the team that is pitching now (jury devices jump to it). Clicking the marked team again clears it. */
async function setCurrentTeam(teamId: number) {
  const r = results.value
  if (!r) return
  const previous = r.stage.currentTeamId
  const next = previous === teamId ? null : teamId
  r.stage.currentTeamId = next
  error.value = ''
  try {
    await api.put(`${base.value}/current-team`, { teamId: next })
    await load()
  } catch (e) {
    r.stage.currentTeamId = previous
    error.value = errorMessage(e)
  }
}

const stage = computed(() => results.value?.stage)
const cell = (jurorId: number, teamId: number) =>
  results.value?.cells.find((c) => c.jurorId === jurorId && c.teamId === teamId)
const score = (jurorId: number, teamId: number, criterionId: number) =>
  results.value?.votes.find((v) => v.jurorId === jurorId && v.teamId === teamId && v.criterionId === criterionId)?.score
const detailScore = computed(() => results.value?.ranking.find((r) => r.teamId === detailTeamId.value))
const average = (criterionId: number) => detailScore.value?.criteria.find((c) => c.criterionId === criterionId)?.average

function exportCsv() {
  const r = results.value
  if (!r) return
  const c = r.stage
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
  const fileName = c.stageCount > 1 ? `${c.contestName} ${c.name}` : c.contestName
  link.download = `${fileName.replace(/[^\w-]+/g, '_')}_results.csv`
  link.click()
  URL.revokeObjectURL(link.href)
}
</script>

<template>
  <p v-if="error && !results" class="error">{{ error }}</p>
  <template v-if="results && stage">
    <div class="head">
      <div>
        <p class="muted crumbs"><RouterLink :to="`/admin/contests/${stage.contestId}`">{{ stage.contestName }}</RouterLink> /</p>
        <h1>
          <template v-if="stage.stageCount > 1">Stage {{ stage.position }}: </template>{{ stage.name }}
        </h1>
        <p class="muted status">
          <span class="badge" :class="stage.status">{{ statusLabel }}</span>
          <template v-if="stage.openedAt"> opened {{ fmtDate(stage.openedAt) }}</template>
          <template v-if="stage.closedAt"> · closed {{ fmtDate(stage.closedAt) }}</template>
        </p>
      </div>
      <div class="actions">
        <PollTimer v-if="isOpen" :interval-ms="5000" :action="load" />
        <button type="button" @click="exportCsv">Export CSV</button>
        <RouterLink v-if="stage.status === 'closed'" class="button primary" :to="`/admin/stages/${stage.id}/presentation`">
          Presentation
        </RouterLink>
        <button v-if="isOpen" type="button" class="danger" @click="closeStage">
          {{ stage.isLast ? 'Close stage & end contest' : 'Close stage' }}
        </button>
      </div>
    </div>
    <p v-if="error" class="error">{{ error }}</p>
    <p v-if="notice" class="notice">{{ notice }}</p>
    <p v-if="stage.status === 'planned'" class="muted">
      This stage opens when the previous one closes. Its teams are the ones that advance; criteria can be prepared now.
    </p>

    <section v-if="isOpen && stage.teams.length" class="card">
      <h2>Now pitching</h2>
      <div class="pitching" role="group" aria-label="Now pitching">
        <button
          v-for="t in stage.teams"
          :key="t.id"
          type="button"
          class="pitch"
          :class="{ live: t.id === stage.currentTeamId }"
          :aria-pressed="t.id === stage.currentTeamId"
          :title="t.id === stage.currentTeamId ? 'Click again to clear' : 'Mark as pitching now'"
          @click="setCurrentTeam(t.id)"
        >
          <NameTag kind="team" :name="t.title" />
        </button>
      </div>
      <p class="muted small">Jury devices jump to the marked team. Click it again to clear the mark.</p>
    </section>

    <div class="stats">
      <div class="card stat">
        <span class="muted"><EntityIcon kind="juror" /> Jury members</span><strong>{{ stage.jurors.length }}</strong>
      </div>
      <div class="card stat">
        <span class="muted"><EntityIcon kind="team" /> Teams</span><strong>{{ stage.teams.length }}</strong>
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
              <th v-for="c in stage.criteria" :key="c.id" class="num" :title="c.name">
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
              <td class="num" :class="{ missing: t.jurorsComplete < stage.jurors.length }">
                {{ t.jurorsComplete }} / {{ stage.jurors.length }}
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
      <p v-if="!stage.jurors.length" class="muted">No jury members yet.</p>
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
              <th v-for="t in stage.teams" :key="t.id" class="num team-col">
                <NameTag kind="team" :name="t.title" />
              </th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="j in stage.jurors" :key="j.id">
              <td><NameTag kind="juror" :name="j.name" /></td>
              <td
                v-for="t in stage.teams"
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

    <section v-if="stage.teams.length && stage.jurors.length" class="card">
      <div class="row">
        <h2>Details</h2>
        <EntityIcon kind="team" class="select-icon" />
        <select v-model="detailTeamId" aria-label="Team">
          <option v-for="t in stage.teams" :key="t.id" :value="t.id">{{ t.title }}</option>
        </select>
      </div>
      <div class="scroll">
        <table>
          <thead>
            <tr>
              <th aria-label="Jury"></th>
              <th v-for="c in stage.criteria" :key="c.id" class="num">
                {{ c.name }} <span class="muted">({{ c.minScore }}–{{ c.maxScore }})</span>
              </th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="j in stage.jurors" :key="j.id">
              <td><NameTag kind="juror" :name="j.name" /></td>
              <td
                v-for="c in stage.criteria"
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
              <th v-for="c in stage.criteria" :key="c.id" class="num">{{ fmt(average(c.id)) }}</th>
            </tr>
          </tfoot>
        </table>
      </div>
    </section>

    <section class="card">
      <h2><EntityIcon kind="juror" /> Jury <span class="muted">({{ stage.jurors.length }})</span></h2>
      <p v-if="!stage.jurors.length && !scanning" class="muted">
        No jury members yet.
        <template v-if="isOpen">Use “Scan juror” to scan the code shown on a juror’s device.</template>
      </p>
      <ul class="jurors">
        <li v-for="j in stage.jurors" :key="j.id" :class="{ editable: isOpen }">
          <template v-if="isOpen">
            <span class="name-input">
              <EntityIcon kind="juror" />
              <input v-model="jurorNames[j.id]" maxlength="100" :aria-label="`Name of ${j.name}`" />
            </span>
            <button type="button" :disabled="jurorNames[j.id] === j.name" @click="renameJuror(j.id)">Rename</button>
            <button type="button" class="danger" @click="removeJuror(j.id, j.name)">Remove</button>
          </template>
          <NameTag v-else kind="juror" :name="j.name" />
          <span class="muted small joined">joined {{ fmtDate(j.createdAt) }}</span>
        </li>
      </ul>
      <!-- New jurors are appended to the list, so the scanner opens right below it. -->
      <!-- v-if: the camera runs only while it is shown (and stops when the stage closes). -->
      <div v-if="scanning && isOpen" class="scanner-panel">
        <JurorScanner :stage-id="stage.id" @paired="load().catch(() => {})">
          <template #done-actions>
            <button type="button" @click="scanning = false">Done</button>
          </template>
        </JurorScanner>
      </div>
      <button v-if="isOpen" type="button" class="add-juror" :class="{ primary: !scanning }" @click="scanning = !scanning">
        {{ scanning ? 'Close scanner' : '+ Scan juror' }}
      </button>
    </section>
    <section class="card">
      <h2>Criteria <span class="muted">({{ stage.criteria.length }})</span></h2>
      <p v-if="editable && stage.structureLocked" class="muted">
        Jury members have been added: names, descriptions and weights can still change, criteria and score ranges can't.
      </p>
      <div class="criteria">
        <div v-for="(c, i) in criteria" :key="c.id ?? `new-${i}`" class="criterion">
          <div v-if="editable" class="criterion-main">
            <input v-model="c.name" placeholder="Name (e.g. Innovation & creativity)" maxlength="200" />
            <textarea v-model="c.description" placeholder="Description (optional, shown to the jury)" maxlength="1000" rows="2" />
          </div>
          <div v-else class="criterion-main">
            <strong class="text">{{ c.name }}</strong>
            <span v-if="c.description" class="text muted">{{ c.description }}</span>
          </div>
          <div class="numbers">
            <label>
              Weight
              <input v-if="editable" v-model.number="c.weight" type="number" min="0.1" max="100" step="0.1" />
              <span v-else class="value">{{ c.weight }}</span>
            </label>
            <label>
              Min
              <input v-if="structureEditable" v-model.number="c.minScore" type="number" min="0" step="1" />
              <span v-else class="value">{{ c.minScore }}</span>
            </label>
            <label>
              Max
              <input v-if="structureEditable" v-model.number="c.maxScore" type="number" min="1" step="1" />
              <span v-else class="value">{{ c.maxScore }}</span>
            </label>
          </div>
          <span v-if="structureEditable" class="row-actions">
            <button type="button" title="Move up" :disabled="i === 0" @click="move(criteria, i, -1)">↑</button>
            <button type="button" title="Move down" :disabled="i === criteria.length - 1" @click="move(criteria, i, 1)">↓</button>
            <button type="button" title="Remove" @click="criteria.splice(i, 1)">✕</button>
          </span>
        </div>
      </div>
      <div v-if="editable" class="row">
        <button v-if="structureEditable" type="button" @click="addCriterion">+ Add criterion</button>
        <button type="button" class="primary" :disabled="!criteriaDirty" @click="saveCriteria">Save criteria</button>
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
/* Criteria editor and jury list (moved from the contest page) */
.row-actions {
  display: flex;
  gap: 0.25rem;
}
.row-actions button {
  padding: 0.3rem 0.55rem;
}
.text {
  overflow-wrap: anywhere;
  min-width: 0;
}
.value {
  color: var(--text);
  font-size: 1rem;
}
.criteria {
  display: grid;
  gap: 0.6rem;
  margin-bottom: 0.75rem;
}
.criterion {
  display: grid;
  grid-template-columns: 1fr auto auto;
  gap: 0.6rem;
  align-items: start;
  padding: 0.6rem;
  border: 1px solid var(--border);
  border-radius: var(--radius);
}
.criterion-main {
  display: grid;
  gap: 0.4rem;
}
.numbers {
  display: grid;
  grid-template-columns: repeat(3, 5.5rem);
  gap: 0.4rem;
}
.numbers label {
  display: grid;
  font-size: 0.8rem;
  color: var(--muted);
}
.jurors {
  list-style: none;
  padding: 0;
  margin: 0;
  display: grid;
  gap: 0.4rem;
}
.jurors li {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.5rem;
}
.add-juror {
  margin-top: 0.75rem;
}
.scanner-panel {
  padding: 0.75rem;
  margin-top: 0.75rem;
  border: 1px solid var(--border);
  border-radius: var(--radius);
}
.joined {
  white-space: nowrap;
}
/* Narrow screens: name input on its own line, buttons and "joined" below. */
.jurors li.editable .name-input {
  flex: 1 1 100%;
  display: flex;
  align-items: center;
  gap: 0.4rem;
  min-width: 0;
}
/* Wide screens: name input, Rename, Remove and "joined" in one row, aligned across jurors. */
@media (min-width: 40rem) {
  .jurors li.editable {
    display: grid;
    grid-template-columns: minmax(0, 22rem) auto auto 1fr;
  }
}
@media (max-width: 40rem) {
  .criterion {
    grid-template-columns: 1fr;
  }
}
.status {
  margin: 0.25rem 0 1rem;
}
</style>
