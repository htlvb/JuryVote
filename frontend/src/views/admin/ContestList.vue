<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { api, errorMessage } from '../../api'
import { fmtDate } from '../../format'
import type { ContestSummary } from '../../types'
import EntityIcon from '../../components/EntityIcon.vue'

const router = useRouter()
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
    // Without stages: they are added on the contest page, where each gets its kind.
    const { id } = await api.post<{ id: number }>('/api/admin/contests', { name: newName.value, teams: [], stages: [] })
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
  const what = c.stageCount > 1 ? `${c.teamCount} Teams, ${c.stageCount} Phasen` : `${c.teamCount} Teams, ${c.jurorCount} Jurymitgliedern`
  if (!confirm(`„${c.name}“ mit ${what} und allen Stimmen löschen? Das lässt sich nicht rückgängig machen.`)) return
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
  <h1>Wettbewerbe</h1>

  <form class="card row" @submit.prevent="create">
    <input v-model="newName" placeholder="Name des neuen Wettbewerbs" maxlength="200" required />
    <button class="primary" :disabled="busy || !newName.trim()">Wettbewerb anlegen</button>
  </form>
  <p v-if="error" class="error">{{ error }}</p>

  <h2>Offen</h2>
  <p v-if="!open.length" class="muted">Keine offenen Wettbewerbe.</p>
  <div class="list">
    <div v-for="c in open" :key="c.id" class="card item">
      <RouterLink :to="`/admin/contests/${c.id}`" class="title">{{ c.name }}</RouterLink>
      <span class="muted">
        <EntityIcon kind="team" /> {{ c.teamCount }} Teams ·
        <template v-if="!c.stageCount">noch keine Phase</template>
        <template v-else-if="c.currentStageKind === 'public'">{{ c.jurorCount }} Abstimmende</template>
        <template v-else><EntityIcon kind="juror" /> {{ c.jurorCount }} Jurymitglieder</template> · erstellt am
        {{ fmtDate(c.createdAt) }}
      </span>
      <span class="actions">
        <RouterLink v-if="c.currentStageId" :to="`/admin/stages/${c.currentStageId}`">
          {{ c.stageCount > 1 ? `Phase: ${c.currentStageName}` : 'Ergebnisse' }}
        </RouterLink>
        <RouterLink v-if="c.currentStageKind === 'public' && c.currentStageId" :to="`/issue/${c.currentStageId}`">
          Codes ausgeben
        </RouterLink>
        <button type="button" class="link" @click="duplicate(c)">Duplizieren</button>
        <button type="button" class="link danger" @click="remove(c)">Löschen</button>
      </span>
    </div>
  </div>

  <h2>Archiviert</h2>
  <p v-if="!ended.length" class="muted">Keine beendeten Wettbewerbe.</p>
  <div class="list">
    <div v-for="c in ended" :key="c.id" class="card item">
      <RouterLink :to="`/admin/contests/${c.id}`" class="title">{{ c.name }}</RouterLink>
      <span class="muted">
        <EntityIcon kind="team" /> {{ c.teamCount }} Teams · <EntityIcon kind="juror" /> {{ c.jurorCount }} Jurymitglieder · beendet am
        {{ fmtDate(c.endedAt) }}
      </span>
      <span class="actions">
        <RouterLink v-if="c.currentStageId" :to="`/admin/stages/${c.currentStageId}`">Ergebnisse</RouterLink>
        <RouterLink v-if="c.currentStageId" :to="`/admin/stages/${c.currentStageId}/presentation`">Präsentation</RouterLink>
        <button type="button" class="link" @click="duplicate(c)">Duplizieren</button>
        <button type="button" class="link danger" @click="remove(c)">Löschen</button>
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
