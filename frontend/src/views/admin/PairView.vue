<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import QrScanner from 'qr-scanner'
import { api, ApiError, errorMessage } from '../../api'
import { fmtCode } from '../../format'
import type { ContestSummary } from '../../types'
import EntityIcon from '../../components/EntityIcon.vue'

const route = useRoute()
const router = useRouter()
const LAST_CONTEST = 'juryvote.lastContest'

const video = ref<HTMLVideoElement>()
const contests = ref<ContestSummary[]>([])
const contestId = ref<number | null>(null)
const code = ref('')
const manualCode = ref('')
const name = ref('')
/** off: not scanning (e.g. a code is being checked) · failed: starting the camera didn't work */
const camera = ref<'off' | 'starting' | 'on' | 'failed'>('off')
const cameraError = ref('')
const step = ref<'scan' | 'form' | 'done'>('scan')
const error = ref('')
const success = ref('')
const busy = ref(false)
const loaded = ref(false)
let scanner: QrScanner | null = null

const isSecureContext = window.isSecureContext
const openContests = computed(() => contests.value.filter((c) => c.isOpen))
const selectedContest = computed(() => openContests.value.find((c) => c.id === contestId.value))

/** The QR code holds a URL like https://host/admin/pair?code=ABCD2345; a bare code works too. */
function extractCode(text: string) {
  try {
    return new URL(text).searchParams.get('code') ?? text
  } catch {
    return text
  }
}
const normalize = (text: string) => text.toUpperCase().replace(/[\s-]/g, '')

async function startScan() {
  if (!video.value) return
  camera.value = 'starting'
  cameraError.value = ''
  scanner ??= new QrScanner(video.value, (result) => void useCode(extractCode(result.data)), {
    returnDetailedScanResult: true,
    highlightScanRegion: true,
    preferredCamera: 'environment',
  })
  try {
    await scanner.start()
    camera.value = 'on'
  } catch (e) {
    camera.value = 'failed'
    cameraError.value = window.isSecureContext
      ? `Camera not available (${errorMessage(e)}). Type the code instead.`
      : 'The camera needs HTTPS. Type the code instead.'
  }
}

function stopScan() {
  scanner?.stop()
  camera.value = 'off'
}

async function useCode(raw: string) {
  const candidate = normalize(raw)
  if (!candidate || busy.value) return
  stopScan()
  busy.value = true
  error.value = ''
  try {
    await api.get(`/api/admin/pairings/${encodeURIComponent(candidate)}`)
    code.value = candidate
    step.value = 'form'
    await nextTick()
    document.getElementById('juror-name')?.focus()
  } catch (e) {
    error.value = e instanceof ApiError && e.status === 404 ? `Code ${fmtCode(candidate)} is unknown or already used.` : errorMessage(e)
    await startScan()
  } finally {
    busy.value = false
  }
}

async function redeem() {
  if (!contestId.value) return
  busy.value = true
  error.value = ''
  try {
    await api.post(`/api/admin/pairings/${encodeURIComponent(code.value)}`, { contestId: contestId.value, name: name.value })
    localStorage.setItem(LAST_CONTEST, String(contestId.value))
    success.value = `${name.value.trim()} can now vote in “${selectedContest.value?.name}”.`
    step.value = 'done'
  } catch (e) {
    error.value = errorMessage(e)
  } finally {
    busy.value = false
  }
}

async function next() {
  error.value = ''
  code.value = ''
  manualCode.value = ''
  name.value = ''
  success.value = ''
  step.value = 'scan'
  if (route.query.code) await router.replace({ query: { ...route.query, code: undefined } })
  await nextTick()
  await startScan()
}

onMounted(async () => {
  try {
    contests.value = await api.get<ContestSummary[]>('/api/admin/contests')
    loaded.value = true
  } catch (e) {
    error.value = errorMessage(e)
  }
  // Without an open contest there is nothing to add a juror to: show the hint only, no camera.
  if (!openContests.value.length) return

  const preferred = Number(route.query.contest ?? localStorage.getItem(LAST_CONTEST))
  contestId.value = openContests.value.find((c) => c.id === preferred)?.id ?? openContests.value[0].id

  await nextTick() // the scanner's <video> is rendered once open contests are known
  if (typeof route.query.code === 'string') await useCode(route.query.code)
  else await startScan()
})

onBeforeUnmount(() => scanner?.destroy())
</script>

<template>
  <h1>Add jury member</h1>

  <p v-if="loaded && !openContests.length" class="muted">
    There is no open contest. <RouterLink to="/admin">Create one first.</RouterLink>
  </p>

  <p v-if="error" class="error">{{ error }}</p>

  <template v-if="openContests.length">
    <section v-show="step === 'scan'" class="card scan">
      <p class="muted">Scan the QR code shown on the juror’s device.</p>
      <div class="video-wrap" v-show="camera === 'on'">
        <video ref="video" muted playsinline />
      </div>
      <p v-if="camera === 'starting'" class="muted">Starting camera…</p>
      <template v-if="camera === 'failed'">
        <p class="error">{{ cameraError }}</p>
        <!-- Without HTTPS a retry can't succeed. -->
        <button v-if="isSecureContext" type="button" @click="startScan">Try camera again</button>
      </template>
      <form class="row" @submit.prevent="useCode(manualCode)">
        <input v-model="manualCode" placeholder="or type the code, e.g. ABCD-2345" autocomplete="off" autocapitalize="characters" />
        <button :disabled="!manualCode.trim() || busy">Continue</button>
      </form>
    </section>

    <form v-if="step === 'form'" class="card form" @submit.prevent="redeem">
      <p>
        Code <strong class="code">{{ fmtCode(code) }}</strong>
      </p>
      <label>
        Contest
        <select v-model="contestId" required>
          <option v-for="c in openContests" :key="c.id" :value="c.id">{{ c.name }}</option>
        </select>
      </label>
      <label>
        <span><EntityIcon kind="juror" /> Name of the jury member</span>
        <input id="juror-name" v-model="name" maxlength="100" required autocomplete="off" />
      </label>
      <div class="row">
        <button type="button" @click="next">Cancel</button>
        <button class="primary" :disabled="busy || !name.trim() || !contestId">Unlock device</button>
      </div>
    </form>

    <section v-if="step === 'done'" class="card">
      <p class="notice">{{ success }}</p>
      <div class="row">
        <button class="primary" type="button" @click="next">Scan next juror</button>
        <RouterLink v-if="contestId" :to="`/admin/contests/${contestId}`">Back to contest</RouterLink>
      </div>
    </section>
  </template>
</template>

<style scoped>
.scan,
.form {
  max-width: 32rem;
}
.video-wrap {
  border-radius: var(--radius);
  overflow: hidden;
  background: #000;
  margin-bottom: 0.75rem;
}
video {
  display: block;
  width: 100%;
  max-height: 60vh;
  object-fit: cover;
}
.row {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  align-items: center;
  margin-top: 0.75rem;
}
.row input {
  flex: 1;
  min-width: 10rem;
}
.form label {
  display: grid;
  gap: 0.25rem;
  margin-bottom: 0.75rem;
}
.code {
  font-family: ui-monospace, SFMono-Regular, Menlo, monospace;
  letter-spacing: 0.1em;
}
</style>
