<script setup lang="ts">
import { computed, inject, onMounted, ref, type Ref } from 'vue'
import { useRouter } from 'vue-router'
import { api, errorMessage } from '../../api'
import { fmtDate } from '../../format'
import type { ContestSummary } from '../../types'
import EntityIcon from '../../components/EntityIcon.vue'

const router = useRouter()
const isIssuer = inject<Ref<boolean>>('isIssuer', ref(false))
const contests = ref<ContestSummary[]>([])
const newName = ref('')
const error = ref('')
const busy = ref(false)

const open = computed(() => contests.value.filter((c) => c.isOpen))
const ended = computed(() => contests.value.filter((c) => !c.isOpen))

async function load() {
  try {
    contests.value = await api.get<ContestSummary[]>('/api/admin/contests')
  } catch (e) {
    error.value = errorMessage(e)
  }
}

async function create() {
  busy.value = true
  error.value = ''
  try {
    const { id } = await api.post<{ id: number }>('/api/admin/contests', { name: newName.value, teams: [] })
    await router.push(`/admin/contests/${id}`)
  } catch (e) {
    error.value = errorMessage(e)
  } finally {
    busy.value = false
  }
}

async function duplicate(c: ContestSummary) {
  error.value = ''
  try {
    const { id } = await api.post<{ id: number }>(`/api/admin/contests/${c.id}/duplicate`)
    await router.push(`/admin/contests/${id}`)
  } catch (e) {
    error.value = errorMessage(e)
  }
}

async function remove(c: ContestSummary) {
  const what = c.stageCount > 1 ? `${c.teamCount} teams, ${c.stageCount} stages` : `${c.teamCount} teams, ${c.jurorCount} jury members`
  if (!confirm(`Delete “${c.name}” with ${what} and all votes? This can’t be undone.`)) return
  error.value = ''
  try {
    await api.del(`/api/admin/contests/${c.id}`)
    await load()
  } catch (e) {
    error.value = errorMessage(e)
  }
}

onMounted(load)
</script>

<template>
  <h1>Contests</h1>

  <form class="card row" @submit.prevent="create">
    <input v-model="newName" placeholder="Name of the new contest" maxlength="200" required />
    <button class="primary" :disabled="busy || !newName.trim()">Create contest</button>
  </form>
  <p v-if="error" class="error">{{ error }}</p>

  <h2>Open</h2>
  <p v-if="!open.length" class="muted">No open contests.</p>
  <div class="list">
    <div v-for="c in open" :key="c.id" class="card item">
      <RouterLink :to="`/admin/contests/${c.id}`" class="title">{{ c.name }}</RouterLink>
      <span class="muted">
        <EntityIcon kind="team" /> {{ c.teamCount }} teams ·
        <template v-if="c.currentStageKind === 'public'">{{ c.jurorCount }} voters</template>
        <template v-else><EntityIcon kind="juror" /> {{ c.jurorCount }} jurors</template> · created
        {{ fmtDate(c.createdAt) }}
      </span>
      <span class="actions">
        <RouterLink v-if="c.currentStageId" :to="`/admin/stages/${c.currentStageId}`">
          {{ c.stageCount > 1 ? `Stage: ${c.currentStageName}` : 'Results' }}
        </RouterLink>
        <RouterLink v-if="isIssuer && c.currentStageKind === 'public' && c.currentStageId" :to="`/issue/${c.currentStageId}`">
          Issue codes
        </RouterLink>
        <button type="button" class="link" @click="duplicate(c)">Duplicate</button>
        <button type="button" class="link danger" @click="remove(c)">Delete</button>
      </span>
    </div>
  </div>

  <h2>Archived</h2>
  <p v-if="!ended.length" class="muted">No ended contests.</p>
  <div class="list">
    <div v-for="c in ended" :key="c.id" class="card item">
      <RouterLink :to="`/admin/contests/${c.id}`" class="title">{{ c.name }}</RouterLink>
      <span class="muted">
        <EntityIcon kind="team" /> {{ c.teamCount }} teams · <EntityIcon kind="juror" /> {{ c.jurorCount }} jurors · ended
        {{ fmtDate(c.endedAt) }}
      </span>
      <span class="actions">
        <RouterLink v-if="c.currentStageId" :to="`/admin/stages/${c.currentStageId}`">Results</RouterLink>
        <RouterLink v-if="c.currentStageId" :to="`/admin/stages/${c.currentStageId}/presentation`">Presentation</RouterLink>
        <button type="button" class="link" @click="duplicate(c)">Duplicate</button>
        <button type="button" class="link danger" @click="remove(c)">Delete</button>
      </span>
    </div>
  </div>
</template>

<style scoped>
.row {
  display: flex;
  gap: 0.5rem;
}
.row input {
  flex: 1;
}
.list {
  display: grid;
  gap: 0.5rem;
}
.item {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  gap: 0.25rem 1rem;
}
.title {
  font-weight: 600;
  font-size: 1.05rem;
}
.link.danger {
  color: var(--danger);
  text-decoration-color: color-mix(in srgb, currentColor 45%, transparent);
}
.actions {
  margin-left: auto;
  display: flex;
  gap: 1rem;
}
</style>
