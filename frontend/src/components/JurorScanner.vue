<script setup lang="ts">
import { nextTick, onMounted, ref } from 'vue'
import { api, ApiError, errorMessage } from '../api'
import { fmtCode } from '../format'
import EntityIcon from './EntityIcon.vue'
import QrCamera from './QrCamera.vue'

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

const camera = ref<InstanceType<typeof QrCamera>>()
const code = ref('')
const manualCode = ref('')
const name = ref('')
const step = ref<'scan' | 'form' | 'done'>('scan')
const error = ref('')
const success = ref('')
const busy = ref(false)

/** The QR code holds a URL like https://host/admin/pair?code=ABCD2345; a bare code works too. */
function extractCode(text: string) {
  try {
    return new URL(text).searchParams.get('code') ?? text
  } catch {
    return text
  }
}
const normalize = (text: string) => text.toUpperCase().replace(/[\s-]/g, '')

const startScan = () => camera.value?.start()
const stopScan = () => camera.value?.stop()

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
      e instanceof ApiError && e.status === 404 ? `Der Code ${fmtCode(candidate)} ist unbekannt oder wurde bereits verwendet.` : errorMessage(e)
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
    success.value = `${name.value.trim()} kann jetzt bewerten.`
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
</script>

<template>
  <div class="scanner">
    <p v-if="error" class="error">{{ error }}</p>

    <div v-show="step === 'scan'">
      <p class="muted">Scanne den QR-Code auf dem Gerät des Jurymitglieds.</p>
      <QrCamera
        ref="camera"
        :autostart="false"
        hint="Gib stattdessen den Code ein."
        @scan="(text) => useCode(extractCode(text))"
      />
      <form class="row" @submit.prevent="useCode(manualCode)">
        <input
          v-model="manualCode"
          placeholder="oder Code eingeben, z. B. ABCD-2345"
          autocomplete="off"
          autocapitalize="characters"
          aria-label="Code"
        />
        <button :disabled="!manualCode.trim() || busy">Weiter</button>
      </form>
    </div>

    <form v-if="step === 'form'" class="form" @submit.prevent="redeem">
      <p>
        Code <strong class="code">{{ fmtCode(code) }}</strong>
      </p>
      <label>
        <span><EntityIcon kind="juror" /> Name des Jurymitglieds</span>
        <input id="juror-name" v-model="name" maxlength="100" required autocomplete="off" />
      </label>
      <div class="row">
        <button type="button" @click="next">Abbrechen</button>
        <button class="primary" :disabled="busy || !name.trim()">Gerät freischalten</button>
      </div>
    </form>

    <div v-if="step === 'done'">
      <p class="notice">{{ success }}</p>
      <div class="row">
        <button class="primary" type="button" @click="next">Nächstes Jurymitglied scannen</button>
        <slot name="done-actions" />
      </div>
    </div>
  </div>
</template>

<style scoped>
.scanner {
  max-width: 32rem;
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
