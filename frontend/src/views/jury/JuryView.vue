<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api, ApiError, errorMessage, isSessionError } from '../../api'
import type { Ballot } from '../../types'
import logo from '../../assets/logo.svg'
import BallotPanel from './BallotPanel.vue'

/**
 * The jury device. It becomes a juror by scanning the QR code on the stage page (/i/<token>, which returns here);
 * until then, and after the stage has closed or the juror was removed, it asks for that.
 */
type Mode = 'loading' | 'join' | 'ballot' | 'error'

const mode = ref<Mode>('loading')
const ballot = ref<Ballot | null>(null)
const error = ref('')
/** The device was a juror until just now (stage closed, contest ended or removed). */
const ended = ref(false)

/** Shows the ballot if the device has a valid juror session, otherwise asks to scan the QR code. */
async function load() {
  mode.value = 'loading'
  try {
    ballot.value = await api.get<Ballot>('/api/jury/ballot')
    mode.value = 'ballot'
  } catch (e) {
    if (isSessionError(e)) mode.value = 'join'
    else fail(e)
  }
}

function onEnded() {
  ballot.value = null
  ended.value = true
  mode.value = 'join'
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

    <template v-else-if="mode === 'join'">
      <header class="bar">
        <img :src="logo" alt="" class="logo" />
        <h1>JuryVote</h1>
      </header>
      <div class="center stack join">
        <p v-if="ended" class="notice">Die Bewertung ist für dieses Gerät beendet. Danke!</p>
        <h2>Jury</h2>
        <p>Scanne mit der Kamera dieses Geräts den QR-Code, den dir die Veranstalter zeigen. Danach kannst du sofort bewerten.</p>
        <button type="button" @click="load">Erneut prüfen</button>
      </div>
    </template>

    <BallotPanel v-else-if="mode === 'ballot' && ballot" :initial="ballot" @ended="onEnded" />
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
.join {
  max-width: 28rem;
}
.join h2 {
  margin: 0;
}
.join p {
  margin: 0;
}
.bar {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.75rem 1rem;
  padding-top: calc(0.75rem + env(safe-area-inset-top));
  background: var(--header);
  color: var(--header-text);
}
.bar h1 {
  margin: 0;
  font-size: 1.2rem;
}
.logo {
  height: 28px;
}
</style>
