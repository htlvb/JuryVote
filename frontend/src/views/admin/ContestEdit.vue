<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { api, errorMessage } from '../../api'
import { fmtDate } from '../../format'
import type { Contest, CriterionInput, TeamInput } from '../../types'

const props = defineProps<{ id: string }>()

const contest = ref<Contest | null>(null)
const error = ref('')
const notice = ref('')

const name = ref('')
const teams = ref<TeamInput[]>([])
const criteria = ref<CriterionInput[]>([])
const jurorNames = ref<Record<number, string>>({})

const editable = computed(() => contest.value?.isOpen ?? false)
const structureEditable = computed(() => editable.value && !contest.value?.structureLocked)

function reset(c: Contest) {
  contest.value = c
  name.value = c.name
  teams.value = c.teams.map((t) => ({ id: t.id, title: t.title, subtitle: t.subtitle }))
  criteria.value = c.criteria.map((x) => ({ ...x }))
  jurorNames.value = Object.fromEntries(c.jurors.map((j) => [j.id, j.name]))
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

const saveName = () => run(() => api.put(`${base.value}/name`, { name: name.value }), 'Name saved.')
const saveTeams = () => run(() => api.put(`${base.value}/teams`, { teams: teams.value }), 'Teams saved.')
const saveCriteria = () => run(() => api.put(`${base.value}/criteria`, { criteria: criteria.value }), 'Criteria saved.')
const setCurrentTeam = (teamId: number | null) =>
  run(() => api.put(`${base.value}/current-team`, { teamId }), teamId ? 'Now pitching updated.' : 'Now pitching cleared.')
const renameJuror = (jurorId: number) =>
  run(() => api.put(`${base.value}/jurors/${jurorId}/name`, { name: jurorNames.value[jurorId] }), 'Jury member renamed.')

function removeJuror(jurorId: number, jurorName: string) {
  if (!confirm(`Remove ${jurorName}? Their votes are deleted and their device is locked.`)) return
  void run(() => api.del(`${base.value}/jurors/${jurorId}`), 'Jury member removed.')
}

function endContest() {
  if (!confirm('End this contest? Voting stops for everyone and the contest is archived. This can’t be undone.')) return
  void run(() => api.post(`${base.value}/end`), 'Contest ended.')
}

function move<T>(list: T[], index: number, offset: number) {
  const target = index + offset
  if (target < 0 || target >= list.length) return
  const [item] = list.splice(index, 1)
  list.splice(target, 0, item)
}

const addTeam = () => teams.value.push({ id: null, title: '', subtitle: '' })
const addCriterion = () =>
  criteria.value.push({ id: null, name: '', description: '', weight: 1, minScore: 0, maxScore: 5 })

const teamsDirty = computed(
  () =>
    JSON.stringify(teams.value) !==
    JSON.stringify(contest.value?.teams.map((t) => ({ id: t.id, title: t.title, subtitle: t.subtitle })) ?? []),
)
const criteriaDirty = computed(() => JSON.stringify(criteria.value) !== JSON.stringify(contest.value?.criteria ?? []))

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
        <RouterLink class="button" :to="`/admin/contests/${contest.id}/results`">Results</RouterLink>
        <RouterLink v-if="!contest.isOpen" class="button" :to="`/admin/contests/${contest.id}/presentation`">
          Presentation
        </RouterLink>
        <RouterLink v-if="contest.isOpen" class="button primary" :to="`/admin/pair?contest=${contest.id}`">
          Add juror (scan)
        </RouterLink>
        <button v-if="contest.isOpen" type="button" class="danger" @click="endContest">End contest</button>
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
      <label v-if="contest.teams.length" class="row now">
        <span>Now pitching</span>
        <select
          :value="contest.currentTeamId ?? ''"
          @change="setCurrentTeam(($event.target as HTMLSelectElement).value ? Number(($event.target as HTMLSelectElement).value) : null)"
        >
          <option value="">– none –</option>
          <option v-for="t in contest.teams" :key="t.id" :value="t.id">{{ t.title }}</option>
        </select>
      </label>
    </section>

    <section class="card">
      <h2>Teams <span class="muted">({{ contest.teams.length }})</span></h2>
      <p v-if="editable && contest.structureLocked" class="muted">Teams are fixed because jury members have been added.</p>
      <p v-if="structureEditable && !teams.length" class="muted">Add the teams in pitch order.</p>
      <ol class="editor">
        <li v-for="(t, i) in teams" :key="t.id ?? `new-${i}`" class="editor-row">
          <span class="index">{{ i + 1 }}</span>
          <template v-if="structureEditable">
            <input v-model="t.title" placeholder="Title (e.g. product name)" maxlength="200" />
            <input v-model="t.subtitle" placeholder="Subtitle (e.g. team members)" maxlength="300" />
          </template>
          <template v-else>
            <strong class="text">{{ t.title }}</strong>
            <span class="text muted">{{ t.subtitle }}</span>
          </template>
          <span v-if="structureEditable" class="row-actions">
            <button type="button" title="Move up" :disabled="i === 0" @click="move(teams, i, -1)">↑</button>
            <button type="button" title="Move down" :disabled="i === teams.length - 1" @click="move(teams, i, 1)">↓</button>
            <button type="button" title="Remove" @click="teams.splice(i, 1)">✕</button>
          </span>
        </li>
      </ol>
      <div v-if="structureEditable" class="row">
        <button type="button" @click="addTeam">+ Add team</button>
        <button type="button" class="primary" :disabled="!teamsDirty" @click="saveTeams">Save teams</button>
      </div>
    </section>

    <section class="card">
      <h2>Criteria <span class="muted">({{ contest.criteria.length }})</span></h2>
      <p v-if="editable && contest.structureLocked" class="muted">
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

    <section class="card">
      <h2>Jury <span class="muted">({{ contest.jurors.length }})</span></h2>
      <p v-if="!contest.jurors.length" class="muted">
        No jury members yet.
        <template v-if="contest.isOpen">Use “Add juror (scan)” to scan the code shown on a juror’s device.</template>
      </p>
      <ul class="jurors">
        <li v-for="j in contest.jurors" :key="j.id" :class="{ editable }">
          <template v-if="editable">
            <input v-model="jurorNames[j.id]" maxlength="100" :aria-label="`Name of ${j.name}`" />
            <button type="button" :disabled="jurorNames[j.id] === j.name" @click="renameJuror(j.id)">Rename</button>
            <button type="button" class="danger" @click="removeJuror(j.id, j.name)">Remove</button>
          </template>
          <span v-else>{{ j.name }}</span>
          <span class="muted small joined">joined {{ fmtDate(j.createdAt) }}</span>
        </li>
      </ul>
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
.now {
  margin-top: 0.75rem;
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
.joined {
  white-space: nowrap;
}
/* Narrow screens: name input on its own line, buttons and "joined" below. */
.jurors li.editable input {
  flex: 1 1 100%;
}
/* Wide screens: name input, Rename, Remove and "joined" in one row, aligned across jurors. */
@media (min-width: 40rem) {
  .jurors li.editable {
    display: grid;
    grid-template-columns: minmax(0, 22rem) auto auto 1fr;
  }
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
  .criterion {
    grid-template-columns: 1fr;
  }
}
</style>
