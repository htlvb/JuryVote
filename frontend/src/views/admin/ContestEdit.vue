<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { api, errorMessage } from '../../api'
import { fmtDate } from '../../format'
import type { Contest, StageOverview, TeamInput } from '../../types'
import EntityIcon from '../../components/EntityIcon.vue'
import NameTag from '../../components/NameTag.vue'

const props = defineProps<{ id: string }>()

const contest = ref<Contest | null>(null)
const error = ref('')
const notice = ref('')

const name = ref('')
const teams = ref<TeamInput[]>([])

const editable = computed(() => contest.value?.isOpen ?? false)
const teamsEditable = computed(() => editable.value && !contest.value?.teamsLocked)
/** The open stage, or the last one once the contest has ended. */
const currentStage = computed(() => {
  const stages = contest.value?.stages ?? []
  return stages.find((s) => s.status === 'open' || s.status === 'running') ?? [...stages].reverse().find((s) => s.status === 'closed')
})
const statusLabel = (s: StageOverview) => ({ planned: 'Planned', open: 'Open', running: 'Running', closed: 'Closed' })[s.status]
const ruleLabel = (s: StageOverview) => {
  const a = s.advancement
  switch (a.rule) {
    case 'top':
      return `top ${a.value} advance`
    case 'minPoints':
      return `≥ ${a.value} points advance`
    case 'minPercent':
      return `≥ ${a.value} % advance`
    default:
      return 'all advance'
  }
}

function reset(c: Contest) {
  contest.value = c
  name.value = c.name
  teams.value = c.teams.map((t) => ({ id: t.id, title: t.title, subtitle: t.subtitle }))
}

async function load() {
  try {
    reset(await api.get<Contest>(`/api/admin/contests/${props.id}`))
  } catch (e) {
    error.value = errorMessage(e)
  }
}

/** Runs an admin action, shows its outcome and reloads the contest. */
async function run(action: () => Promise<unknown>, success: string) {
  error.value = ''
  notice.value = ''
  try {
    await action()
    notice.value = success
    await load()
  } catch (e) {
    error.value = errorMessage(e)
  }
}

const base = computed(() => `/api/admin/contests/${props.id}`)

const newStageName = ref('')
const newStageKind = ref<'jury' | 'public'>('jury')
const addStage = () =>
  run(async () => {
    await api.post(`${base.value}/stages`, { name: newStageName.value, kind: newStageKind.value })
    newStageName.value = ''
  }, 'Stage added. Set its criteria and rule on the stage page.')
const moveStage = (s: StageOverview, offset: number) =>
  run(() => api.post(`${base.value}/stages/${s.id}/move`, { offset }), 'Stage moved.')
function deleteStage(s: StageOverview) {
  if (!confirm(`Delete the stage “${s.name}” with its criteria?`)) return
  void run(() => api.del(`${base.value}/stages/${s.id}`), 'Stage deleted.')
}
const canMove = (s: StageOverview, offset: number) =>
  s.status === 'planned' && contest.value?.stages.find((x) => x.position === s.position + offset)?.status === 'planned'

const saveName = () => run(() => api.put(`${base.value}/name`, { name: name.value }), 'Name saved.')
const saveTeams = () => run(() => api.put(`${base.value}/teams`, { teams: teams.value }), 'Teams saved.')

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
  <p v-if="!contest && error" class="error">{{ error }}</p>
  <template v-if="contest">
    <div class="head">
      <div>
        <h1>{{ contest.name }}</h1>
        <p class="muted">
          <span class="badge" :class="contest.isOpen ? 'open' : 'ended'">{{ contest.isOpen ? 'Open' : 'Ended' }}</span>
          created {{ fmtDate(contest.createdAt) }}
          <template v-if="contest.endedAt"> · ended {{ fmtDate(contest.endedAt) }}</template>
        </p>
      </div>
      <div class="actions">
        <RouterLink v-if="currentStage" class="button primary" :to="`/admin/stages/${currentStage.id}`">
          {{ contest.isOpen ? 'Open stage' : 'Results' }}
        </RouterLink>
      </div>
    </div>

    <p v-if="error" class="error">{{ error }}</p>
    <p v-if="notice" class="notice">{{ notice }}</p>

    <section v-if="editable" class="card">
      <h2>General</h2>
      <form class="row" @submit.prevent="saveName">
        <input v-model="name" maxlength="200" required aria-label="Contest name" />
        <button :disabled="name === contest.name">Save name</button>
      </form>
    </section>

    <section class="card">
      <h2><EntityIcon kind="team" /> Teams <span class="muted">({{ contest.teams.length }})</span></h2>
      <p v-if="editable && contest.teamsLocked" class="muted">Teams are fixed because the first stage has jury members.</p>
      <p v-if="teamsEditable && !teams.length" class="muted">Add the teams in pitch order.</p>
      <ol class="editor">
        <li v-for="(t, i) in teams" :key="t.id ?? `new-${i}`" class="editor-row">
          <span class="index">{{ i + 1 }}</span>
          <template v-if="teamsEditable">
            <input v-model="t.title" placeholder="Title (e.g. product name)" maxlength="200" />
            <input v-model="t.subtitle" placeholder="Subtitle (e.g. team members)" maxlength="300" />
          </template>
          <template v-else>
            <NameTag kind="team" :name="t.title" class="text" />
            <span class="text muted">{{ t.subtitle }}</span>
          </template>
          <span v-if="teamsEditable" class="row-actions">
            <button type="button" title="Move up" :disabled="i === 0" @click="move(teams, i, -1)">↑</button>
            <button type="button" title="Move down" :disabled="i === teams.length - 1" @click="move(teams, i, 1)">↓</button>
            <button type="button" title="Remove" @click="teams.splice(i, 1)">✕</button>
          </span>
        </li>
      </ol>
      <div v-if="teamsEditable" class="row">
        <button type="button" @click="addTeam">+ Add team</button>
        <button type="button" class="primary" :disabled="!teamsDirty" @click="saveTeams">Save teams</button>
      </div>
    </section>

    <section class="card">
      <h2>Stages <span class="muted">({{ contest.stages.length }})</span></h2>
      <ol class="stages">
        <li v-for="s in contest.stages" :key="s.id" class="stage" :class="s.status">
          <span class="index">{{ s.position }}</span>
          <RouterLink :to="`/admin/stages/${s.id}`" class="stage-name">{{ s.name }}</RouterLink>
          <span class="badge" :class="s.status">{{ statusLabel(s) }}</span>
          <span class="muted small">
            {{ s.kind === 'jury' ? 'Jury vote' : 'Public voting' }}
            <template v-if="s.status !== 'planned'">
              · <EntityIcon kind="team" /> {{ s.teamCount }} ·
              <template v-if="s.kind === 'public'">{{ s.jurorCount }} voters</template>
              <template v-else><EntityIcon kind="juror" /> {{ s.jurorCount }}</template>
            </template>
            <template v-if="s.position < contest.stages.length"> · {{ ruleLabel(s) }}</template>
            <template v-if="s.closesAt && s.status !== 'closed'"> · closes {{ fmtDate(s.closesAt) }}</template>
          </span>
          <span v-if="editable && s.status === 'planned'" class="row-actions">
            <button type="button" title="Move up" :disabled="!canMove(s, -1)" @click="moveStage(s, -1)">↑</button>
            <button type="button" title="Move down" :disabled="!canMove(s, 1)" @click="moveStage(s, 1)">↓</button>
            <button type="button" title="Delete" :disabled="contest.stages.length < 2" @click="deleteStage(s)">✕</button>
          </span>
        </li>
      </ol>
      <form v-if="editable" class="row add-stage" @submit.prevent="addStage">
        <input v-model="newStageName" placeholder="Name of a new stage (e.g. Final)" maxlength="100" required />
        <select v-model="newStageKind" aria-label="Kind" class="kind">
          <option value="jury">Jury vote</option>
          <option value="public">Public voting</option>
        </select>
        <button :disabled="!newStageName.trim()">+ Add stage</button>
      </form>
      <p class="muted small">
        Stages run one after another. Closing a stage opens the next one with the teams its rule selects.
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
