<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, errorMessage } from '../../api'
import type { PairingTarget } from '../../types'
import JurorScanner from '../../components/JurorScanner.vue'

/**
 * Landing page for codes opened with the phone's camera app (/admin/pair?code=…): the code's device isn't tied
 * to a stage yet, so the admin picks one. Scanning from a stage page happens inline in its jury list.
 */
const route = useRoute()
const router = useRouter()
const LAST_STAGE = 'juryvote.lastStage'

const targets = ref<PairingTarget[]>([])
const stageId = ref<number | null>(null)
const error = ref('')
const loaded = ref(false)
const initialCode = typeof route.query.code === 'string' ? route.query.code : undefined

const targetLabel = (t: PairingTarget) => `${t.contestName} · ${t.stageName}`
const selected = computed(() => targets.value.find((t) => t.stageId === stageId.value))

function remember() {
  if (stageId.value) localStorage.setItem(LAST_STAGE, String(stageId.value))
}

async function clearCode() {
  if (route.query.code) await router.replace({ query: { ...route.query, code: undefined } })
}

onMounted(async () => {
  try {
    targets.value = await api.get<PairingTarget[]>('/api/admin/stages/pairing-targets')
  } catch (e) {
    error.value = errorMessage(e)
  }
  loaded.value = true
  const preferred = Number(route.query.stage ?? localStorage.getItem(LAST_STAGE))
  stageId.value = targets.value.find((t) => t.stageId === preferred)?.stageId ?? targets.value[0]?.stageId ?? null
})
</script>

<template>
  <h1>Jurymitglied hinzufügen</h1>

  <p v-if="error" class="error">{{ error }}</p>
  <!-- Without an open jury stage there is nothing to add a juror to: show the hint only, no camera. -->
  <p v-if="loaded && !targets.length" class="muted">
    Kein Wettbewerb hat eine offene Jury-Phase. <RouterLink to="/admin">Lege zuerst einen Wettbewerb an.</RouterLink>
  </p>

  <section v-if="stageId" class="card">
    <label class="stage">
      Phase
      <select v-model="stageId" required @change="remember">
        <option v-for="t in targets" :key="t.stageId" :value="t.stageId">{{ targetLabel(t) }}</option>
      </select>
    </label>
    <JurorScanner :stage-id="stageId" :initial-code="initialCode" @paired="remember" @code-handled="clearCode">
      <template #done-actions>
        <RouterLink v-if="selected" :to="`/admin/stages/${selected.stageId}`">Zurück zur Phase</RouterLink>
      </template>
    </JurorScanner>
  </section>
</template>

<style scoped>
.stage {
  display: grid;
  gap: 0.25rem;
  max-width: 32rem;
  margin-bottom: 0.75rem;
}
</style>
