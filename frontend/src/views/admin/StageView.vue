<script setup lang="ts">
import { computed, inject, onMounted, ref, watch, type Ref } from 'vue'
import { useRouter } from 'vue-router'
import { api, errorMessage } from '../../api'
import { fmt, fmtDate, fmtPercent } from '../../format'
import type { Advancement, CriterionInput, Results, Stage, StageKind, VoteOptionInput } from '../../types'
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
  if (force || !optionsDirty.value) options.value = s.options.map((x) => ({ ...x }))
  if (force || !settingsDirty.value) settings.value = settingsOf(s)
  if (force || !teamsDirty.value) teamSelection.value = s.teams.map((t) => t.id)
  const names: Record<number, string> = {}
  for (const j of s.jurors)
    names[j.id] = force || jurorNames.value[j.id] === undefined ? j.name : jurorNames.value[j.id]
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
// The view is reused when navigating from one stage to another (prev/next, after closing): start over.
watch(
  () => props.id,
  () => {
    scanning.value = false
    notice.value = ''
    error.value = ''
    detailTeamId.value = null
    load(true).catch(() => {})
  },
)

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

const saveCriteria = () => run(() => api.put(`${base.value}/criteria`, { criteria: criteria.value }), 'Kriterien gespeichert.')
const renameJuror = (jurorId: number) =>
  run(
    () =>
      api.put(`${base.value}/jurors/${jurorId}/name`, {
        name: jurorNames.value[jurorId],
      }),
    'Jurymitglied umbenannt.',
  )

function removeJuror(jurorId: number, jurorName: string) {
  if (!confirm(`${jurorName} entfernen? Die Bewertungen werden gelöscht und das Gerät wird gesperrt.`)) return
  void run(() => api.del(`${base.value}/jurors/${jurorId}`), 'Jurymitglied entfernt.')
}

async function closeStage() {
  const s = stage.value
  if (!s) return
  const message = s.isLast
    ? 'Diese Phase abschließen und den Wettbewerb beenden? Niemand kann mehr bewerten oder abstimmen, und der Wettbewerb wird archiviert. Das lässt sich nicht rückgängig machen.'
    : 'Diese Phase abschließen? Bewerten und Abstimmen enden, und die nächste Phase beginnt jetzt mit den Teams, die weiterkommen. Das lässt sich nicht rückgängig machen.'
  if (!confirm(message)) return
  error.value = ''
  try {
    await api.post(`${base.value}/close`)
    if (s.isLast) await load(true)
    else {
      // Continue with the stage that just opened.
      const contest = await api.get<{
        stages: { id: number; position: number }[]
      }>(`/api/admin/contests/${s.contestId}`)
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
  criteria.value.push({
    id: null,
    name: '',
    description: '',
    weight: 1,
    minScore: 0,
    maxScore: 5,
  })
const criteriaDirty = computed(
  () => JSON.stringify(criteria.value) !== JSON.stringify(results.value?.stage.criteria ?? []),
)

// ---- Public stage: vote options
const isPublic = computed(() => results.value?.stage.kind === 'public')
/** Set by the admin layout: the admin also has the issuer role. */
const isIssuer = inject<Ref<boolean>>('isIssuer', ref(false))
const options = ref<VoteOptionInput[]>([])
const optionsDirty = computed(
  () => JSON.stringify(options.value) !== JSON.stringify(results.value?.stage.options ?? []),
)
const addOption = () => options.value.push({ id: null, name: '', points: 1, count: 1 })
const saveOptions = () => run(() => api.put(`${base.value}/options`, { options: options.value }), 'Stimmoptionen gespeichert.')
const optionCount = (t: Results['ranking'][number], optionId: number) =>
  t.options.find((o) => o.optionId === optionId)?.count ?? 0

// ---- Settings (name, rule, closing time, weights)
interface SettingsForm {
  name: string
  kind: StageKind
  publicResults: boolean
  rule: Advancement['rule']
  value: number | null
  closing: 'manual' | 'time'
  closesAt: string // datetime-local
  weights: Record<number, number>
}
const settings = ref<SettingsForm | null>(null)

/** ISO → value of an <input type="datetime-local"> in the browser's time zone. */
function toLocalInput(iso: string | null) {
  if (!iso) return ''
  const d = new Date(iso)
  return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16)
}

/** Choosing "At a fixed time" without a time yet suggests the next full hour (07:31:42 → 08:00). */
function onClosingChange() {
  const f = settings.value
  if (!f || f.closing !== 'time' || f.closesAt) return
  const next = new Date()
  next.setHours(next.getHours() + 1, 0, 0, 0)
  f.closesAt = toLocalInput(next.toISOString())
}

function settingsOf(s: Stage): SettingsForm {
  const weights: Record<number, number> = {}
  for (const e of s.earlierStages) weights[e.id] = 0
  weights[s.id] = 0
  for (const w of s.weights) weights[w.stageId] = w.weight
  return {
    name: s.name,
    kind: s.kind,
    publicResults: s.publicResults,
    rule: s.advancement.rule,
    value: s.advancement.value,
    closing: s.closesAt ? 'time' : 'manual',
    closesAt: toLocalInput(s.closesAt),
    weights,
  }
}
const settingsDirty = computed(() => {
  const s = results.value?.stage
  return !!s && !!settings.value && JSON.stringify(settings.value) !== JSON.stringify(settingsOf(s))
})
const weightSum = computed(() => Object.values(settings.value?.weights ?? {}).reduce((a, b) => a + (Number(b) || 0), 0))
const isCombined = computed(() => {
  const s = results.value?.stage
  return !!s && s.weights.some((w) => w.stageId !== s.id && w.weight > 0)
})
/** An earlier stage's name, or "Diese Phase" ("diese Phase" within a sentence). */
const stageName = (id: number, inSentence = false) => {
  const s = results.value?.stage
  if (!s) return ''
  if (id === s.id) return inSentence ? 'diese Phase' : 'Diese Phase'
  return s.earlierStages.find((e) => e.id === id)?.name ?? ''
}

function saveSettings() {
  const s = results.value?.stage
  const f = settings.value
  if (!s || !f) return
  void run(
    () =>
      api.put(`${base.value}/settings`, {
        name: f.name,
        kind: f.kind,
        publicResults: f.publicResults,
        // Fixed once the stage is running: send it back unchanged (the input only has minute precision).
        closesAt: !closingEditable.value
          ? s.closesAt
          : f.closing === 'time' && f.closesAt
            ? new Date(f.closesAt).toISOString()
            : null,
        advancement: { rule: f.rule, value: f.rule === 'all' ? null : f.value },
        weights: Object.entries(f.weights).map(([stageId, weight]) => ({
          stageId: Number(stageId),
          weight: Number(weight) || 0,
        })),
      }),
    'Einstellungen gespeichert.',
  )
}

// ---- Teams of an opened later stage (until its first juror)
const teamSelection = ref<number[]>([])
const teamsEditable = computed(() => {
  const s = results.value?.stage
  return !!s && s.status === 'open' && s.position > 1 && !s.structureLocked
})
const teamsDirty = computed(
  () =>
    JSON.stringify([...teamSelection.value].sort()) !==
    JSON.stringify((results.value?.stage.teams.map((t) => t.id) ?? []).sort()),
)
const savingTeams = ref(false)
/** Saves each change of the team list right away and reloads, so ranking and counts follow immediately. */
async function saveStageTeams() {
  if (!teamSelection.value.length) return
  savingTeams.value = true
  error.value = ''
  notice.value = ''
  try {
    await api.put(`${base.value}/teams`, { teamIds: teamSelection.value })
  } catch (e) {
    error.value = errorMessage(e)
  }
  try {
    // Without force, so other editors keep their unsaved input; the team list follows the server (also after an error).
    await load()
    teamSelection.value = results.value?.stage.teams.map((t) => t.id) ?? []
  } catch {
    /* load reports its own error */
  } finally {
    savingTeams.value = false
  }
}

/** The contest's current stage (open or running): takes jury members and votes, can be closed. */
const isCurrent = computed(() => results.value?.stage.status === 'open' || results.value?.stage.status === 'running')
/** The closing mode can change until the first jury member joins. */
const closingEditable = computed(
  () => results.value?.stage.status === 'planned' || results.value?.stage.status === 'open',
)
/** Criteria can be prepared before the stage opens and adjusted while it runs. */
const editable = computed(() => results.value?.stage.status !== 'closed')
const structureEditable = computed(() => editable.value && !results.value?.stage.structureLocked)
const ruleText = computed(() => {
  const a = results.value?.stage.advancement
  if (!a) return ''
  return {
    all: 'alle Teams',
    top: `die besten ${a.value}`,
    minPoints: `mindestens ${fmt(a.value)} Punkte`,
    minPercent: `mindestens ${fmt(a.value)} %`,
  }[a.rule]
})
const statusLabel = computed(
  () =>
    ({
      planned: 'Geplant',
      open: 'Offen',
      running: 'Läuft',
      closed: 'Abgeschlossen',
    })[results.value?.stage.status ?? 'open'],
)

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
/** "1 fehlt", "2 fehlen" */
const missingText = (n: number) => `${n} ${n === 1 ? 'fehlt' : 'fehlen'}`
const average = (criterionId: number) => detailScore.value?.criteria.find((c) => c.criterionId === criterionId)?.average

function exportCsv() {
  const r = results.value
  if (!r) return
  const c = r.stage
  // German spreadsheets: semicolon-separated, decimal commas.
  const quote = (v: unknown) => `"${String(v ?? '').replace(/"/g, '""')}"`
  const num = (n: number | null | undefined, digits: number) => (n == null ? '' : n.toFixed(digits).replace('.', ','))
  const rows: unknown[][] = c.kind === 'public'
    ? [
        ['Rang', 'Team', 'Untertitel', 'Punkte', 'Prozent des besten Teams', ...c.options.map((o) => `${o.name} (${o.points} P.)`), 'Abstimmende'],
        ...r.ranking.map((t) => [
          t.rank,
          t.title,
          t.subtitle,
          t.total,
          num(t.percent, 1),
          ...c.options.map((o) => optionCount(t, o.id)),
          t.jurorsVoted,
        ]),
      ]
    : [
    ['Rang', 'Team', 'Untertitel', 'Punkte', 'Prozent', ...c.criteria.map((x) => `Ø ${x.name} (×${num(x.weight, 2)})`)],
    ...r.ranking.map((t) => [
      t.rank,
      t.title,
      t.subtitle,
      num(t.total, 3),
      num(t.percent, 1),
      ...c.criteria.map((x) => num(t.criteria.find((a) => a.criterionId === x.id)?.average, 3)),
    ]),
    [],
    ['Jurymitglied', 'Team', ...c.criteria.map((x) => x.name), 'Gewichtete Summe'],
    ...c.jurors.flatMap((j) =>
      c.teams.map((t) => [
        j.name,
        t.title,
        ...c.criteria.map((x) => score(j.id, t.id, x.id) ?? ''),
        num(cell(j.id, t.id)?.weightedSum, 3),
      ]),
    ),
      ]
  const csv = rows.map((row) => row.map(quote).join(';')).join('\r\n')
  const link = document.createElement('a')
  link.href = URL.createObjectURL(new Blob(['﻿' + csv], { type: 'text/csv;charset=utf-8' }))
  const fileName = c.stageCount > 1 ? `${c.contestName} ${c.name}` : c.contestName
  link.download = `${fileName.replace(/[^\p{L}\p{N}_-]+/gu, '_')}_Ergebnisse.csv`
  link.click()
  URL.revokeObjectURL(link.href)
}
</script>

<template>
  <p v-if="error && !results" class="error">{{ error }}</p>
  <template v-if="results && stage">
    <div class="head">
      <div>
        <p class="muted crumbs">
          <RouterLink :to="`/admin/contests/${stage.contestId}`">{{ stage.contestName }}</RouterLink>
          /
        </p>
        <div class="title-row">
          <h1>
            <template v-if="stage.stageCount > 1">Phase {{ stage.position }}: </template>{{ stage.name }}
          </h1>
          <nav v-if="stage.stageCount > 1" class="stage-nav" aria-label="Phasen">
            <RouterLink
              v-if="stage.previousStage"
              class="button"
              :to="`/admin/stages/${stage.previousStage.id}`"
              :title="`Phase ${stage.previousStage.position}: ${stage.previousStage.name}`"
              aria-label="Vorherige Phase"
              >‹</RouterLink
            >
            <span v-else class="button disabled" aria-hidden="true">‹</span>
            <RouterLink
              v-if="stage.nextStage"
              class="button"
              :to="`/admin/stages/${stage.nextStage.id}`"
              :title="`Phase ${stage.nextStage.position}: ${stage.nextStage.name}`"
              aria-label="Nächste Phase"
              >›</RouterLink
            >
            <span v-else class="button disabled" aria-hidden="true">›</span>
          </nav>
        </div>
        <p class="muted status">
          <span class="badge" :class="stage.status">{{ statusLabel }}</span>
          <template v-if="stage.openedAt"> begonnen am {{ fmtDate(stage.openedAt) }}</template>
          <template v-if="stage.closedAt"> · abgeschlossen am {{ fmtDate(stage.closedAt) }}</template>
          <template v-else-if="stage.closesAt"> · endet {{ fmtDate(stage.closesAt) }}</template>
        </p>
      </div>
      <div class="actions">
        <PollTimer v-if="isCurrent" :interval-ms="5000" :action="load" />
        <RouterLink v-if="isPublic && isCurrent && isIssuer" class="button" :to="`/issue/${stage.id}`">
          Codes ausgeben
        </RouterLink>
        <button type="button" @click="exportCsv">CSV exportieren</button>
        <RouterLink
          v-if="stage.status === 'closed'"
          class="button primary"
          :to="`/admin/stages/${stage.id}/presentation`"
        >
          Präsentation
        </RouterLink>
        <button v-if="isCurrent" type="button" class="danger" @click="closeStage">
          {{ stage.isLast ? 'Phase abschließen & Wettbewerb beenden' : 'Phase abschließen' }}
        </button>
      </div>
    </div>
    <p v-if="error" class="error">{{ error }}</p>
    <p v-if="notice" class="notice">{{ notice }}</p>
    <p v-if="stage.status === 'planned'" class="muted">
      Diese Phase beginnt, wenn die vorherige abgeschlossen ist. Ihre Teams sind die, die weiterkommen;
      {{ isPublic ? 'die Stimmoptionen' : 'die Kriterien' }} kannst du schon vorbereiten.
    </p>

    <section v-if="isCurrent && stage.teams.length" class="card">
      <h2>Pitcht gerade</h2>
      <div class="pitching" role="group" aria-label="Pitcht gerade">
        <button
          v-for="t in stage.teams"
          :key="t.id"
          type="button"
          class="pitch"
          :class="{ live: t.id === stage.currentTeamId }"
          :aria-pressed="t.id === stage.currentTeamId"
          :title="t.id === stage.currentTeamId ? 'Nochmal klicken, um die Markierung aufzuheben' : 'Als „pitcht gerade“ markieren'"
          @click="setCurrentTeam(t.id)"
        >
          <NameTag kind="team" :name="t.title" />
        </button>
      </div>
      <p class="muted small">
        {{ isPublic ? 'Die Handys der Abstimmenden heben das markierte Team hervor und scrollen hin.' : 'Die Geräte der Jury springen zum markierten Team.' }}
        Ein weiterer Klick hebt die Markierung auf.
      </p>
    </section>

    <div v-if="isPublic" class="stats">
      <div class="card stat">
        <span class="muted">Abstimmende</span><strong>{{ stage.voterCount }}</strong>
      </div>
      <div class="card stat">
        <span class="muted"><EntityIcon kind="team" /> Teams</span><strong>{{ stage.teams.length }}</strong>
      </div>
      <div class="card stat">
        <span class="muted">Haben abgestimmt</span><strong>{{ results.votersVoted }}</strong>
      </div>
      <div class="card stat">
        <span class="muted">Bestes Team</span><strong>{{ fmt(results.maxTotal) }} P.</strong>
      </div>
    </div>
    <div v-else class="stats">
      <div class="card stat">
        <span class="muted"><EntityIcon kind="juror" /> Jurymitglieder</span><strong>{{ stage.jurors.length }}</strong>
      </div>
      <div class="card stat">
        <span class="muted"><EntityIcon kind="team" /> Teams</span><strong>{{ stage.teams.length }}</strong>
      </div>
      <div class="card stat" :class="{ warn: results.missingVotes > 0 }">
        <span class="muted">Fehlende Bewertungen</span><strong>{{ results.missingVotes }}</strong>
      </div>
      <div class="card stat">
        <span class="muted">Max. Punkte</span><strong>{{ fmt(results.maxTotal) }}</strong>
      </div>
    </div>

    <section class="card">
      <h2>Rangliste</h2>
      <div class="scroll">
        <table class="ranking">
          <thead>
            <tr>
              <th class="num">#</th>
              <th><EntityIcon kind="team" /> Team</th>
              <th v-if="isCombined" class="num" title="Wert für die Rangliste: gewichtete Ergebnisse der gezählten Phasen">
                Gesamt
              </th>
              <th class="num">Punkte</th>
              <th class="num">%</th>
              <template v-if="isPublic">
                <th v-for="o in stage.options" :key="o.id" class="num" :title="`${o.name}: ${o.points} Punkte`">
                  {{ o.name }} <span class="muted">{{ o.points }} P.</span>
                </th>
                <th class="num">Abstimmende</th>
              </template>
              <template v-else>
                <th v-for="c in stage.criteria" :key="c.id" class="num" :title="c.name">
                  {{ c.name }} <span class="muted">×{{ fmt(c.weight) }}</span>
                </th>
                <th class="num">Jury vollständig</th>
              </template>
              <th v-if="!stage.isLast" class="next">
                {{ stage.status === 'closed' ? 'Weitergekommen' : 'Kommt weiter' }}
              </th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="t in results.ranking" :key="t.teamId" :class="{ out: t.advances === false }">
              <td class="num rank">{{ t.rank }}</td>
              <td>
                <div class="team-cell">
                  <NameTag kind="team" :name="t.title" />
                  <div v-if="t.subtitle" class="muted small subtitle">
                    {{ t.subtitle }}
                  </div>
                </div>
              </td>
              <td
                v-if="isCombined"
                class="num"
                :title="t.parts.map((p) => `${stageName(p.stageId)}: ${fmtPercent(p.percent)}`).join(' · ')"
              >
                <strong>{{ fmtPercent(t.rankingPercent) }}</strong>
              </td>
              <td class="num">
                <strong v-if="!isCombined">{{ fmt(t.total) }}</strong><template v-else>{{ fmt(t.total) }}</template>
              </td>
              <td class="num">{{ fmtPercent(t.percent) }}</td>
              <template v-if="isPublic">
                <td v-for="o in stage.options" :key="o.id" class="num">{{ optionCount(t, o.id) }}</td>
                <td class="num">{{ t.jurorsVoted }}</td>
              </template>
              <template v-else>
                <td v-for="a in t.criteria" :key="a.criterionId" class="num">
                  {{ fmt(a.average) }}
                </td>
                <td class="num" :class="{ missing: t.jurorsComplete < stage.jurors.length }">
                  {{ t.jurorsComplete }} / {{ stage.jurors.length }}
                </td>
              </template>
              <td v-if="!stage.isLast" class="next">
                <span v-if="t.advances" class="badge open">✓ <template v-if="t.tied">gleichauf</template></span>
                <span v-else class="muted">–</span>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <p class="muted small">
        <template v-if="isPublic">
          Punkte = Σ Punkte der Stimmoptionen, die das Team bekommen hat; % = Anteil an den Punkten des besten Teams.
        </template>
        <template v-else>
          Punkte = Σ Gewichtung × durchschnittliche Bewertung pro Kriterium (Durchschnitt über die Jurymitglieder, die es bewertet haben).
        </template>
        <template v-if="isCombined">
          Gesamt =
          {{
            stage.weights
              .filter((w) => w.weight > 0)
              .map((w) => `${fmt(w.weight)} % ${stageName(w.stageId, true)}`)
              .join(' + ')
          }}
          (Jury-Phasen in % ihres Maximums, Publikumsphasen in % ihres besten Teams); die Rangliste folgt „Gesamt“.
        </template>
        <template v-if="!stage.isLast && stage.status !== 'closed'">
          „Kommt weiter“ zeigt die Regel ({{ ruleText }}), als würde die Phase jetzt abgeschlossen; gleichauf an der Grenze kommen alle weiter.
        </template>
      </p>
    </section>

    <section v-if="!isPublic" class="card">
      <h2>Bewertungen pro Jurymitglied</h2>
      <p v-if="!stage.jurors.length" class="muted">Noch keine Jurymitglieder.</p>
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
                :title="missingText(cell(j.id, t.id)?.missing ?? 0)"
              >
                {{ cell(j.id, t.id)?.scored ? fmt(cell(j.id, t.id)?.weightedSum) : '–' }}
                <span v-if="(cell(j.id, t.id)?.missing ?? 0) > 0" class="small"
                  >({{ missingText(cell(j.id, t.id)?.missing ?? 0) }})</span
                >
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>

    <section v-if="!isPublic && stage.teams.length && stage.jurors.length" class="card">
      <div class="row">
        <h2>Details</h2>
        <EntityIcon kind="team" class="select-icon" />
        <select v-model="detailTeamId" aria-label="Team">
          <option v-for="t in stage.teams" :key="t.id" :value="t.id">
            {{ t.title }}
          </option>
        </select>
      </div>
      <div class="scroll">
        <table>
          <thead>
            <tr>
              <th aria-label="Jury"></th>
              <th v-for="c in stage.criteria" :key="c.id" class="num">
                {{ c.name }}
                <span class="muted">({{ c.minScore }}–{{ c.maxScore }})</span>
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
                :class="{
                  missing: score(j.id, detailTeamId!, c.id) === undefined,
                }"
              >
                {{ score(j.id, detailTeamId!, c.id) ?? '–' }}
              </td>
            </tr>
          </tbody>
          <tfoot>
            <tr>
              <th>Durchschnitt</th>
              <th v-for="c in stage.criteria" :key="c.id" class="num">
                {{ fmt(average(c.id)) }}
              </th>
            </tr>
          </tfoot>
        </table>
      </div>
    </section>

    <section v-if="!isPublic" class="card">
      <h2>
        <EntityIcon kind="juror" /> Jury
        <span class="muted">({{ stage.jurors.length }})</span>
      </h2>
      <p v-if="!stage.jurors.length && !scanning" class="muted">
        Noch keine Jurymitglieder.
        <template v-if="isCurrent">Mit „Jurymitglied scannen“ scannst du den Code am Gerät eines Jurymitglieds.</template>
      </p>
      <ul class="jurors">
        <li v-for="j in stage.jurors" :key="j.id" :class="{ editable: isCurrent }">
          <template v-if="isCurrent">
            <span class="name-input">
              <EntityIcon kind="juror" />
              <input v-model="jurorNames[j.id]" maxlength="100" :aria-label="`Name of ${j.name}`" />
            </span>
            <button type="button" :disabled="jurorNames[j.id] === j.name" @click="renameJuror(j.id)">Umbenennen</button>
            <button type="button" class="danger" @click="removeJuror(j.id, j.name)">Entfernen</button>
          </template>
          <NameTag v-else kind="juror" :name="j.name" />
          <span class="muted small joined">beigetreten am {{ fmtDate(j.createdAt) }}</span>
        </li>
      </ul>
      <!-- New jurors are appended to the list, so the scanner opens right below it. -->
      <!-- v-if: the camera runs only while it is shown (and stops when the stage closes). -->
      <div v-if="scanning && isCurrent" class="scanner-panel">
        <JurorScanner :stage-id="stage.id" @paired="load().catch(() => {})">
          <template #done-actions>
            <button type="button" @click="scanning = false">Fertig</button>
          </template>
        </JurorScanner>
      </div>
      <button
        v-if="isCurrent"
        type="button"
        class="add-juror"
        :class="{ primary: !scanning }"
        @click="scanning = !scanning"
      >
        {{ scanning ? 'Scanner schließen' : '+ Jurymitglied scannen' }}
      </button>
    </section>
    <section v-if="teamsEditable" class="card">
      <h2><EntityIcon kind="team" /> Teams dieser Phase</h2>
      <p class="muted">
        Die Regel hat diese Teams aus der vorherigen Phase ausgewählt. Bis {{ isPublic ? 'abgestimmt' : 'bewertet' }} wird, kannst du ein Team
        hinzufügen (z. B. eine Wildcard) oder entfernen (z. B. weil es zurückgezogen hat).
      </p>
      <ul class="team-picks">
        <li v-for="t in stage.previousTeams" :key="t.id">
          <label>
            <input
              v-model="teamSelection"
              type="checkbox"
              :value="t.id"
              :disabled="savingTeams || (teamSelection.length === 1 && teamSelection[0] === t.id)"
              @change="saveStageTeams"
            />
            <NameTag kind="team" :name="t.title" />
            <span v-if="t.subtitle" class="muted small">{{ t.subtitle }}</span>
          </label>
        </li>
      </ul>
      <p class="muted small">Änderungen werden sofort gespeichert. Eine Phase behält mindestens ein Team.</p>
    </section>

    <section v-if="isPublic" class="card">
      <h2>
        Stimmoptionen <span class="muted">({{ stage.options.length }})</span>
      </h2>
      <p class="muted">
        Jede abstimmende Person kann jede Stimmoption an bis zu „Teams“ Teams vergeben; ein Team bekommt von jeder Person höchstens eine Stimmoption.
        <template v-if="editable && stage.structureLocked">
          Es wird schon abgestimmt: Namen können sich noch ändern, Punkte, Anzahlen und die Stimmoptionen selbst nicht mehr.
        </template>
      </p>
      <div class="vote-options">
        <div class="vote-option head" aria-hidden="true">
          <span>Name</span><span>Punkte</span><span>Teams</span><span></span>
        </div>
        <div v-for="(o, i) in options" :key="o.id ?? `new-${i}`" class="vote-option">
          <input v-if="editable" v-model="o.name" placeholder="Name (z. B. Favorit)" maxlength="50" aria-label="Name" />
          <strong v-else>{{ o.name }}</strong>
          <input
            v-if="structureEditable"
            v-model.number="o.points"
            type="number"
            min="1"
            max="100"
            step="1"
            aria-label="Punkte"
          />
          <span v-else class="value">{{ o.points }}</span>
          <input
            v-if="structureEditable"
            v-model.number="o.count"
            type="number"
            min="1"
            max="100"
            step="1"
            aria-label="Teams pro abstimmender Person"
          />
          <span v-else class="value">{{ o.count }}</span>
          <span v-if="structureEditable" class="row-actions">
            <button type="button" title="Nach oben" :disabled="i === 0" @click="move(options, i, -1)">↑</button>
            <button type="button" title="Nach unten" :disabled="i === options.length - 1" @click="move(options, i, 1)">
              ↓
            </button>
            <button type="button" title="Entfernen" :disabled="options.length < 2" @click="options.splice(i, 1)">✕</button>
          </span>
          <span v-else></span>
        </div>
      </div>
      <div v-if="editable" class="row">
        <button v-if="structureEditable && options.length < 10" type="button" @click="addOption">+ Stimmoption hinzufügen</button>
        <button type="button" class="primary" :disabled="!optionsDirty" @click="saveOptions">Stimmoptionen speichern</button>
      </div>
    </section>

    <section v-else class="card">
      <h2>
        Kriterien <span class="muted">({{ stage.criteria.length }})</span>
      </h2>
      <p v-if="editable && stage.structureLocked" class="muted">
        Es wird schon bewertet: Namen, Beschreibungen und Gewichtungen können sich noch ändern, Kriterien und Punktebereiche nicht mehr.
      </p>
      <div class="criteria">
        <div v-for="(c, i) in criteria" :key="c.id ?? `new-${i}`" class="criterion">
          <div v-if="editable" class="criterion-main">
            <input v-model="c.name" placeholder="Name (z. B. Innovation & Kreativität)" maxlength="200" />
            <textarea
              v-model="c.description"
              placeholder="Beschreibung (optional, für die Jury sichtbar)"
              maxlength="1000"
              rows="2"
            />
          </div>
          <div v-else class="criterion-main">
            <strong class="text">{{ c.name }}</strong>
            <span v-if="c.description" class="text muted">{{ c.description }}</span>
          </div>
          <div class="numbers">
            <label>
              Gewichtung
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
            <button type="button" title="Nach oben" :disabled="i === 0" @click="move(criteria, i, -1)">↑</button>
            <button type="button" title="Nach unten" :disabled="i === criteria.length - 1" @click="move(criteria, i, 1)">
              ↓
            </button>
            <button type="button" title="Entfernen" @click="criteria.splice(i, 1)">✕</button>
          </span>
        </div>
      </div>
      <div v-if="editable" class="row">
        <button v-if="structureEditable" type="button" @click="addCriterion">+ Kriterium hinzufügen</button>
        <button type="button" class="primary" :disabled="!criteriaDirty" @click="saveCriteria">Kriterien speichern</button>
      </div>
    </section>

    <section v-if="editable && settings" class="card">
      <h2>Einstellungen</h2>
      <form class="settings" @submit.prevent="saveSettings">
        <label>
          Name
          <input v-model="settings.name" maxlength="100" required />
        </label>
        <label>
          Art
          <select v-if="!stage.structureLocked" v-model="settings.kind">
            <option value="jury">Jurybewertung</option>
            <option value="public">Publikumsvoting</option>
          </select>
          <span v-else class="value">
            {{ stage.kind === 'public' ? 'Publikumsvoting' : 'Jurybewertung' }}
            <span class="muted small">(fest, weil schon {{ isPublic ? 'abgestimmt' : 'bewertet' }} wird)</span>
          </span>
        </label>
        <label v-if="settings.kind === 'public'" class="check">
          <input v-model="settings.publicResults" type="checkbox" />
          Den Abstimmenden nach dem Ende das Ergebnis zeigen (sonst sehen sie „Danke für deine Stimmen!“)
        </label>
        <label v-if="!stage.isLast">
          Wer kommt weiter
          <span class="inline">
            <select v-model="settings.rule">
              <option value="all">Alle Teams</option>
              <option value="top">Die besten N</option>
              <option value="minPoints">Mindestens N Punkte</option>
              <option value="minPercent">Mindestens N % (gesamt)</option>
            </select>
            <input
              v-if="settings.rule !== 'all'"
              v-model.number="settings.value"
              type="number"
              :min="settings.rule === 'top' ? 1 : 0"
              :step="settings.rule === 'top' ? 1 : 0.1"
              required
              aria-label="N"
            />
          </span>
        </label>
        <label>
          Ende
          <template v-if="closingEditable">
            <span class="inline">
              <select v-model="settings.closing" @change="onClosingChange">
                <option value="manual">Manuell</option>
                <option value="time">Zu einer festen Zeit</option>
              </select>
              <input v-if="settings.closing === 'time'" v-model="settings.closesAt" type="datetime-local" required />
            </span>
          </template>
          <span v-else class="value">
            {{ stage.closesAt ? fmtDate(stage.closesAt) : 'Manuell' }}
            <span class="muted small">(fest, weil schon {{ isPublic ? 'abgestimmt' : 'bewertet' }} wird)</span>
          </span>
        </label>
        <fieldset v-if="stage.earlierStages.length" class="weights">
          <legend>Die Rangliste zählt</legend>
          <label v-for="id in [...stage.earlierStages.map((e) => e.id), stage.id]" :key="id" class="weight">
            <span>{{ stageName(id) }}</span>
            <span class="inline"
              ><input v-model.number="settings.weights[id]" type="number" min="0" max="100" step="1" /> %</span
            >
          </label>
          <p class="small" :class="Math.abs(weightSum - 100) > 0.01 ? 'error' : 'muted'">
            Summe {{ fmt(weightSum) }} % (muss 100 % sein). Jede Phase zählt mit ihrem Ergebnis in % ihres Maximums.
          </p>
        </fieldset>
        <div>
          <button class="primary" :disabled="!settingsDirty">Einstellungen speichern</button>
        </div>
      </form>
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
.title-row {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  flex-wrap: wrap;
}
.title-row h1 {
  margin: 0.25rem 0;
}
.stage-nav {
  display: inline-flex;
  gap: 0.25rem;
}
.stage-nav .button {
  padding: 0.1rem 0.6rem;
  font-size: 1.1rem;
  line-height: 1.4;
}
.stage-nav .disabled {
  opacity: 0.4;
  pointer-events: none;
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
tr.out td {
  color: var(--muted);
}
th.next,
td.next {
  text-align: center;
  white-space: nowrap;
}
.vote-options {
  display: grid;
  gap: 0.4rem;
  margin-bottom: 0.75rem;
}
.vote-option {
  display: grid;
  grid-template-columns: minmax(8rem, 1fr) 6rem 6rem auto;
  gap: 0.5rem;
  align-items: center;
}
.vote-option.head {
  font-size: 0.85rem;
  color: var(--muted);
}
.settings > label.check {
  display: flex;
  align-items: center;
  gap: 0.5rem;
}
.team-picks {
  list-style: none;
  padding: 0;
  margin: 0 0 0.75rem;
  display: grid;
  gap: 0.35rem;
}
.team-picks label {
  display: flex;
  align-items: baseline;
  gap: 0.5rem;
}
.settings {
  display: grid;
  gap: 0.75rem;
  max-width: 36rem;
}
.settings > label {
  display: grid;
  gap: 0.25rem;
}
.inline {
  display: flex;
  gap: 0.5rem;
  align-items: center;
}
.inline input[type='number'] {
  width: 6rem;
}
.weights {
  border: 1px solid var(--border);
  border-radius: var(--radius);
  padding: 0.5rem 0.75rem;
  display: grid;
  gap: 0.4rem;
}
.weight {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 1rem;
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
