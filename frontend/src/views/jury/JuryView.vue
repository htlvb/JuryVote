<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { api, ApiError, errorMessage, isSessionError } from '../../api'
import type { Ballot } from '../../types'
import logo from '../../assets/logo.svg'
import BallotPanel from './BallotPanel.vue'
import ErrorBar from '../../components/ErrorBar.vue'
import LoadingBar from '../../components/LoadingBar.vue'
import QrCamera from '../../components/QrCamera.vue'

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
const router = useRouter()
/** The camera is open to scan the join QR code on the stage page. */
const scanning = ref(false)
/** The scanned QR code is no join link. */
const notOurQr = ref(false)

/** The stage page's QR code holds <origin>/i/<token>; the origin may differ (network address), the token counts. */
function tokenFromQr(text: string) {
  let path = text.trim()
  try {
    path = new URL(path).pathname
  } catch {
    // not a URL
  }
  return /^\/i\/([A-Za-z0-9_-]{16,64})$/.exec(path)?.[1] ?? null
}

/** Joins like opening the link with the camera app: /i/<token> joins and comes back here. */
function onScan(text: string) {
  scanning.value = false
  const token = tokenFromQr(text)
  notOurQr.value = !token
  if (token) void router.replace(`/i/${token}`)
}

/** Shows the ballot if the device has a valid juror session, otherwise asks to scan the QR code. */
async function load() {
  // A retry keeps the error shown (its button says it's busy) instead of flashing the loading screen.
  if (mode.value !== 'error') mode.value = 'loading'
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
    <div v-if="mode === 'loading'" class="center wide"><LoadingBar /></div>

    <div v-else-if="mode === 'error'" class="center wide">
      <ErrorBar :message="error" :retry="load" />
    </div>

    <template v-else-if="mode === 'join'">
      <header class="bar">
        <img :src="logo" alt="" class="logo" />
        <h1>JuryVote</h1>
      </header>
      <div class="center stack join">
        <p v-if="ended" class="notice">Die Bewertung ist für dieses Gerät beendet. Danke!</p>
        <h2>Jury</h2>
        <p>
          Den QR-Code, den die Veranstalter zeigen, scannen: hier mit „QR-Code scannen“ oder mit der Kamera-App dieses
          Geräts. Danach kann sofort bewertet werden.
        </p>
        <div v-if="scanning" class="scan">
          <QrCamera hint="Den QR-Code stattdessen mit der Kamera-App scannen." @scan="onScan" />
          <button type="button" @click="scanning = false">Abbrechen</button>
        </div>
        <template v-else>
          <p v-if="notOurQr" class="error">Das ist kein QR-Code zum Verbinden der Jury.</p>
          <button type="button" class="primary" @click="(notOurQr = false), (scanning = true)">
            {{ notOurQr ? 'Erneut scannen' : 'QR-Code scannen' }}
          </button>
        </template>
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
.scan {
  width: min(100%, 26rem);
  display: grid;
  gap: 0.5rem;
  justify-items: center;
}
.scan .qr-camera {
  width: 100%;
}
/* Loading and error bars: as wide as the join text, left-aligned. */
.wide {
  width: min(28rem, 100%);
  text-align: start;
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
