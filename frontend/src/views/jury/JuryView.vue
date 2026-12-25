<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api, ApiError, errorMessage, isSessionError } from '../../api'
import type { Ballot } from '../../types'
import PairingPanel from './PairingPanel.vue'
import BallotPanel from './BallotPanel.vue'

type Mode = 'loading' | 'pairing' | 'ballot' | 'error'

const mode = ref<Mode>('loading')
const ballot = ref<Ballot | null>(null)
const code = ref('')
const error = ref('')

/** Shows the ballot if the device has a valid juror session, otherwise a new pairing code. */
async function load() {
  mode.value = 'loading'
  try {
    ballot.value = await api.get<Ballot>('/api/jury/ballot')
    mode.value = 'ballot'
  } catch (e) {
    if (isSessionError(e)) await startPairing()
    else fail(e)
  }
}

async function startPairing() {
  try {
    const result = await api.post<{ code: string }>('/api/jury/pairing')
    code.value = result.code
    ballot.value = null
    mode.value = 'pairing'
  } catch (e) {
    fail(e)
  }
}

function fail(e: unknown) {
  error.value = e instanceof ApiError ? e.message : `Der Server ist nicht erreichbar (${errorMessage(e)}).`
  mode.value = 'error'
}

onMounted(load)
</script>

<template>
  <main class="jury">
    <div v-if="mode === 'loading'" class="center muted">Wird geladen …</div>

    <div v-else-if="mode === 'error'" class="center stack">
      <p class="error">{{ error }}</p>
      <button class="primary" @click="load">Erneut versuchen</button>
    </div>

    <PairingPanel
      v-else-if="mode === 'pairing'"
      :code="code"
      @paired="load"
      @restart="startPairing"
      @code="code = $event"
    />

    <BallotPanel v-else-if="mode === 'ballot' && ballot" :initial="ballot" @ended="startPairing" />
  </main>
</template>

<style scoped>
.jury {
  min-height: 100dvh;
  display: flex;
  flex-direction: column;
}
.center {
  margin: auto;
  padding: 2rem;
  text-align: center;
}
</style>
