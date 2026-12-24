<script setup lang="ts">
import { nextTick, onBeforeUnmount, onMounted, ref } from 'vue'
import QrScanner from 'qr-scanner'
import { api, ApiError, errorMessage } from '../api'
import { fmtCode } from '../format'
import EntityIcon from './EntityIcon.vue'

/**
 * Scans (or takes a typed) pairing code from a juror's device, asks for the juror's name and unlocks the device
 * for the given jury stage. The camera runs only while this component is shown.
 */
const props = defineProps<{
  stageId: number
  /** A code that was already scanned, e.g. from the URL the phone's camera app opened. */
  initialCode?: string
}>()
const emit = defineEmits<{
  /** A device was unlocked. */
  paired: [name: string]
  /** The initial code was used up (successfully or not). */
  codeHandled: []
}>()

const video = ref<HTMLVideoElement>()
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
let scanner: QrScanner | null = null

const isSecureContext = window.isSecureContext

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
    error.value =
      e instanceof ApiError && e.status === 404 ? `Code ${fmtCode(candidate)} is unknown or already used.` : errorMessage(e)
    await startScan()
  } finally {
    busy.value = false
  }
}

async function redeem() {
  busy.value = true
  error.value = ''
  try {
    await api.post(`/api/admin/pairings/${encodeURIComponent(code.value)}`, { stageId: props.stageId, name: name.value })
    success.value = `${name.value.trim()} can now vote.`
    step.value = 'done'
    emit('paired', name.value.trim())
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
  emit('codeHandled')
  await nextTick()
  await startScan()
}

onMounted(async () => {
  if (props.initialCode) await useCode(props.initialCode)
  else await startScan()
})

onBeforeUnmount(() => scanner?.destroy())
</script>

<template>
  <div class="scanner">
    <p v-if="error" class="error">{{ error }}</p>

    <div v-show="step === 'scan'">
      <p class="muted">Scan the QR code shown on the juror’s device.</p>
      <div v-show="camera === 'on'" class="video-wrap">
        <video ref="video" muted playsinline />
      </div>
      <p v-if="camera === 'starting'" class="muted">Starting camera…</p>
      <template v-if="camera === 'failed'">
        <p class="error">{{ cameraError }}</p>
        <!-- Without HTTPS a retry can't succeed. -->
        <button v-if="isSecureContext" type="button" @click="startScan">Try camera again</button>
      </template>
      <form class="row" @submit.prevent="useCode(manualCode)">
        <input
          v-model="manualCode"
          placeholder="or type the code, e.g. ABCD-2345"
          autocomplete="off"
          autocapitalize="characters"
          aria-label="Pairing code"
        />
        <button :disabled="!manualCode.trim() || busy">Continue</button>
      </form>
    </div>

    <form v-if="step === 'form'" class="form" @submit.prevent="redeem">
      <p>
        Code <strong class="code">{{ fmtCode(code) }}</strong>
      </p>
      <label>
        <span><EntityIcon kind="juror" /> Name of the jury member</span>
        <input id="juror-name" v-model="name" maxlength="100" required autocomplete="off" />
      </label>
      <div class="row">
        <button type="button" @click="next">Cancel</button>
        <button class="primary" :disabled="busy || !name.trim()">Unlock device</button>
      </div>
    </form>

    <div v-if="step === 'done'">
      <p class="notice">{{ success }}</p>
      <div class="row">
        <button class="primary" type="button" @click="next">Scan next juror</button>
        <slot name="done-actions" />
      </div>
    </div>
  </div>
</template>

<style scoped>
.scanner {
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
