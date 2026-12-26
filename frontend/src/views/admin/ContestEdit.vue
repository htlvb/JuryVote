<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { api } from '../../api'
import { useFailure } from '../../failure'
import { fmt, fmtDate, fmtPoints } from '../../format'
import type { Contest, StageOverview, TeamInput } from '../../types'
import EntityIcon from '../../components/EntityIcon.vue'
import NameTag from '../../components/NameTag.vue'
import ErrorBar from '../../components/ErrorBar.vue'
import LoadingBar from '../../components/LoadingBar.vue'

const props = defineProps<{ id: string }>()

const contest = ref<Contest | null>(null)
const loading = ref(false)
const { message: loadError, attempt: attemptLoad } = useFailure()
/** The last failed action, with its retry. */
const { message: error, retry, attempt: attemptAction } = useFailure()
const notice = ref('')
/** An action runs, until the contest is reloaded: the save buttons stay disabled until then. */
const busy = ref(false)

const name = ref('')
const teams = ref<TeamInput[]>([])

const editable = computed(() => contest.value?.isOpen ?? false)
const teamsEditable = computed(() => editable.value && !contest.value?.teamsLocked)
/** The open stage, or the last one once the contest has ended. */
const currentStage = computed(() => {
  const stages = contest.value?.stages ?? []
  return stages.find((s) => s.status === 'open' || s.status === 'running') ?? [...stages].reverse().find((s) => s.status === 'closed')
})
const statusLabel = (s: StageOverview) => ({ planned: 'Geplant', open: 'Offen', running: 'Läuft', closed: 'Abgeschlossen' })[s.status]
const ruleLabel = (s: StageOverview) => {
  const a = s.advancement
  switch (a.rule) {
    case 'top':
      return `die besten ${a.value} kommen weiter`
    case 'minPoints':
      return `ab ${fmtPoints(a.value, true)} weiter`
    case 'minPercent':
      return `ab ${fmt(a.value)} % weiter`
    default:
      return 'alle kommen weiter'
  }
}

function reset(c: Contest) {
  contest.value = c
  name.value = c.name
  teams.value = c.teams.map((t) => ({ id: t.id, title: t.title, subtitle: t.subtitle }))
}

/** Loads the contest; a failure shows its own error bar, so this never throws. */
async function load() {
  loading.value = true
  try {
    await attemptLoad(async () => reset(await api.get<Contest>(`/api/admin/contests/${props.id}`)), 'load')
  } finally {
    loading.value = false
  }
}

/**
 * Runs an admin action, shows its outcome and reloads the contest. A retry runs the action again, never because only
 * the reload failed (load() doesn't throw).
 */
function run(action: () => Promise<unknown>, success: string) {
  if (busy.value) return Promise.resolve(false)
  notice.value = ''
  // Busy inside the request, so a retry from the error bar disables the buttons, too.
  return attemptAction(async () => {
    busy.value = true
    try {
      await action()
      notice.value = success
      await load()
    } finally {
      busy.value = false
    }
  })
}

const base = computed(() => `/api/admin/contests/${props.id}`)

const newStageName = ref('')
const newStageKind = ref<'jury' | 'public'>('jury')
const addStage = () =>
  run(async () => {
    await api.post(`${base.value}/stages`, { name: newStageName.value, kind: newStageKind.value })
    newStageName.value = ''
  }, 'Phase hinzugefügt. Kriterien und Regel werden auf der Seite der Phase festgelegt.')
const moveStage = (s: StageOverview, offset: number) =>
  run(() => api.post(`${base.value}/stages/${s.id}/move`, { offset }), 'Phase verschoben.')
function deleteStage(s: StageOverview) {
  if (!confirm(`Die Phase „${s.name}“ mit ihren Kriterien löschen?`)) return
  void run(() => api.del(`${base.value}/stages/${s.id}`), 'Phase gelöscht.')
}
const canMove = (s: StageOverview, offset: number) =>
  s.status === 'planned' && contest.value?.stages.find((x) => x.position === s.position + offset)?.status === 'planned'

const saveName = () => run(() => api.put(`${base.value}/name`, { name: name.value }), 'Name gespeichert.')
const saveTeams = () => run(() => api.put(`${base.value}/teams`, { teams: teams.value }), 'Teams gespeichert.')

function move<T>(list: T[], index: number, offset: number) {
  const target = index + offset
  if (target < 0 || target >= list.length) return
  const [item] = list.splice(index, 1)
  list.splice(target, 0, item)
}

const addTeam = () => teams.value.push({ id: null, title: '', subtitle: '' })

const teamsDirty = computed(
  () =>
    JSON.stringify(teams.value) !==
    JSON.stringify(contest.value?.teams.map((t) => ({ id: t.id, title: t.title, subtitle: t.subtitle })) ?? []),
)

watch(() => props.id, load, { immediate: true })
</script>

<template>
  <ErrorBar v-if="loadError" :message="`Der Wettbewerb konnte nicht geladen werden: ${loadError}`" :retry="load" :busy="loading" />
  <LoadingBar v-else-if="!contest" label="Wettbewerb wird geladen …" show-label />
  <template v-if="contest">
    <div class="head">
      <div>
        <h1>{{ contest.name }}</h1>
        <p class="muted">
          <span class="badge" :class="contest.isOpen ? 'open' : 'ended'">{{ contest.isOpen ? 'Offen' : 'Beendet' }}</span>
          erstellt am {{ fmtDate(contest.createdAt) }}
          <template v-if="contest.endedAt"> · beendet am {{ fmtDate(contest.endedAt) }}</template>
        </p>
      </div>
      <div class="actions">
        <RouterLink v-if="currentStage" class="button primary" :to="`/admin/stages/${currentStage.id}`">
          {{ contest.isOpen ? 'Aktuelle Phase' : 'Ergebnisse' }}
        </RouterLink>
      </div>
    </div>

    <ErrorBar v-if="error" :message="error" :retry="retry" />
    <p v-else-if="notice" class="notice">{{ notice }}</p>

    <section v-if="editable" class="card">
      <h2>Allgemein</h2>
      <form class="row" @submit.prevent="saveName">
        <input v-model="name" maxlength="200" required aria-label="Name des Wettbewerbs" />
        <button :disabled="name === contest.name || busy">Name speichern</button>
      </form>
    </section>

    <section class="card">
      <h2><EntityIcon kind="team" /> Teams <span class="muted">({{ contest.teams.length }})</span></h2>
      <p v-if="editable && contest.teamsLocked" class="muted">Die Teams stehen fest, weil in der ersten Phase schon bewertet oder abgestimmt wird.</p>
      <p v-if="teamsEditable && !teams.length" class="muted">Die Teams bitte in der Reihenfolge der Pitches anlegen.</p>
      <ol class="editor">
        <li v-for="(t, i) in teams" :key="t.id ?? `new-${i}`" class="editor-row">
          <span class="index">{{ i + 1 }}</span>
          <template v-if="teamsEditable">
            <input v-model="t.title" placeholder="Name (z. B. Produktname)" maxlength="200" />
            <input v-model="t.subtitle" placeholder="Untertitel (z. B. Teammitglieder)" maxlength="300" />
          </template>
          <template v-else>
            <NameTag kind="team" :name="t.title" class="text" />
            <span class="text muted">{{ t.subtitle }}</span>
          </template>
          <span v-if="teamsEditable" class="row-actions">
            <button type="button" title="Nach oben" :disabled="i === 0" @click="move(teams, i, -1)">↑</button>
            <button type="button" title="Nach unten" :disabled="i === teams.length - 1" @click="move(teams, i, 1)">↓</button>
            <button type="button" title="Entfernen" @click="teams.splice(i, 1)">✕</button>
          </span>
        </li>
      </ol>
      <div v-if="teamsEditable" class="row">
        <button type="button" @click="addTeam">+ Team hinzufügen</button>
        <button type="button" class="primary" :disabled="!teamsDirty || busy" @click="saveTeams">Teams speichern</button>
      </div>
    </section>

    <section class="card">
      <h2>Phasen <span class="muted">({{ contest.stages.length }})</span></h2>
      <p v-if="!contest.stages.length" class="muted">
        Noch keine Phase. Die erste hinzugefügte Phase beginnt sofort mit allen Teams.
      </p>
      <ol v-else class="stages">
        <li v-for="s in contest.stages" :key="s.id" class="stage" :class="s.status">
          <span class="index">{{ s.position }}</span>
          <RouterLink :to="`/admin/stages/${s.id}`" class="stage-name">{{ s.name }}</RouterLink>
          <span class="badge" :class="s.status">{{ statusLabel(s) }}</span>
          <span class="muted small">
            {{ s.kind === 'jury' ? 'Jurybewertung' : 'Publikumsvoting' }}
            <template v-if="s.status !== 'planned'">
              · <EntityIcon kind="team" /> {{ s.teamCount }} ·
              <template v-if="s.kind === 'public'">{{ s.jurorCount }} Abstimmende</template>
              <template v-else><EntityIcon kind="juror" /> {{ s.jurorCount }}</template>
            </template>
            <template v-if="s.position < contest.stages.length"> · {{ ruleLabel(s) }}</template>
            <template v-if="s.closesAt && s.status !== 'closed'"> · endet {{ fmtDate(s.closesAt) }}</template>
          </span>
          <span v-if="editable && s.status === 'planned'" class="row-actions">
            <button type="button" title="Nach oben" :disabled="!canMove(s, -1) || busy" @click="moveStage(s, -1)">↑</button>
            <button type="button" title="Nach unten" :disabled="!canMove(s, 1) || busy" @click="moveStage(s, 1)">↓</button>
            <button type="button" title="Löschen" :disabled="busy" @click="deleteStage(s)">✕</button>
          </span>
        </li>
      </ol>
      <form v-if="editable" class="row add-stage" @submit.prevent="addStage">
        <input v-model="newStageName" placeholder="Name einer neuen Phase (z. B. Finale)" maxlength="100" required />
        <select v-model="newStageKind" aria-label="Art" class="kind">
          <option value="jury">Jurybewertung</option>
          <option value="public">Publikumsvoting</option>
        </select>
        <button :disabled="!newStageName.trim() || busy">+ Phase hinzufügen</button>
      </form>
      <p class="muted small">
        Die Phasen laufen nacheinander. Wird eine Phase abgeschlossen, beginnt die nächste mit den Teams, die nach ihrer Regel weiterkommen.
      </p>
    </section>
  </template>
</template>

<style scoped>
.head {
  display: flex;
  flex-wrap: wrap;
  justify-content: space-between;
  align-items: flex-start;
  gap: 1rem;
}
.head h1 {
  margin-bottom: 0.25rem;
}
.actions {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
}
.row {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  align-items: center;
}
.row input {
  flex: 1;
  min-width: 12rem;
}
.editor {
  list-style: none;
  padding: 0;
  margin: 0 0 0.75rem;
  display: grid;
  gap: 0.4rem;
}
.editor-row {
  display: grid;
  grid-template-columns: 1.5rem 1fr 1fr auto;
  gap: 0.4rem;
  align-items: center;
}
.index {
  color: var(--muted);
  text-align: right;
}
.row-actions {
  display: flex;
  gap: 0.25rem;
}
.row-actions button {
  padding: 0.3rem 0.55rem;
}
/* Read-only values: plain text wraps (inputs can't), long single words included. */
.text {
  overflow-wrap: anywhere;
  min-width: 0;
}
.stages {
  list-style: none;
  padding: 0;
  margin: 0;
  display: grid;
  gap: 0.4rem;
}
.stage {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.25rem 0.6rem;
}
.stage .index {
  width: 1.5rem;
}
.stage-name {
  font-weight: 600;
}
.stage .row-actions button {
  padding: 0.15rem 0.45rem;
}
.add-stage {
  margin-top: 0.75rem;
}
.add-stage .kind {
  width: auto;
  flex: none;
}
.stage.planned .stage-name {
  font-weight: 400;
}
.small {
  font-size: 0.85rem;
}
@media (max-width: 40rem) {
  .editor-row {
    grid-template-columns: 1.5rem 1fr;
  }
  .editor-row input:nth-of-type(2),
  .editor-row .text.muted,
  .editor-row .row-actions {
    grid-column: 2;
  }
}
</style>
