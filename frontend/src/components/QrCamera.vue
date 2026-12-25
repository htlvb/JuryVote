<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue'
import QrScanner from 'qr-scanner'
import { errorMessage } from '../api'

/**
 * The camera view that reads QR codes, shared by the juror scanner (admin) and the voter screen. It reports one
 * result per start and then stops, so the same code isn't reported over and over: call start() to scan again.
 */
const props = withDefaults(
  defineProps<{
    /** Start the camera when mounted. */
    autostart?: boolean
    lang?: 'en' | 'de'
    /** Appended to "camera not available", e.g. what to do instead. */
    hint?: string
  }>(),
  { autostart: true, lang: 'en', hint: '' },
)
const emit = defineEmits<{ scan: [text: string] }>()

const texts = {
  en: {
    starting: 'Starting camera…',
    unavailable: (reason: string) => `Camera not available (${reason}).`,
    needsHttps: 'The camera needs HTTPS.',
    retry: 'Try camera again',
  },
  de: {
    starting: 'Kamera wird gestartet …',
    unavailable: (reason: string) => `Die Kamera ist nicht verfügbar (${reason}).`,
    needsHttps: 'Die Kamera ist hier nicht verfügbar.',
    retry: 'Kamera erneut versuchen',
  },
}
const t = texts[props.lang]

const video = ref<HTMLVideoElement>()
/** off: not scanning · failed: starting the camera didn't work */
const camera = ref<'off' | 'starting' | 'on' | 'failed'>('off')
const cameraError = ref('')
const isSecureContext = window.isSecureContext
let scanner: QrScanner | null = null

async function start() {
  if (!video.value) return
  camera.value = 'starting'
  cameraError.value = ''
  scanner ??= new QrScanner(
    video.value,
    (result) => {
      if (camera.value !== 'on') return
      stop()
      emit('scan', result.data)
    },
    { returnDetailedScanResult: true, highlightScanRegion: true, preferredCamera: 'environment' },
  )
  try {
    await scanner.start()
    camera.value = 'on'
  } catch (e) {
    camera.value = 'failed'
    const reason = isSecureContext ? t.unavailable(errorMessage(e)) : t.needsHttps
    cameraError.value = props.hint ? `${reason} ${props.hint}` : reason
  }
}

function stop() {
  scanner?.stop()
  camera.value = 'off'
}

defineExpose({ start, stop })

onMounted(() => {
  if (props.autostart) void start()
})
onBeforeUnmount(() => scanner?.destroy())
</script>

<template>
  <div class="qr-camera">
    <div v-show="camera === 'on'" class="video-wrap">
      <video ref="video" muted playsinline />
    </div>
    <p v-if="camera === 'starting'" class="muted">{{ t.starting }}</p>
    <template v-if="camera === 'failed'">
      <p class="error">{{ cameraError }}</p>
      <!-- Without HTTPS a retry can't succeed. -->
      <button v-if="isSecureContext" type="button" @click="start">{{ t.retry }}</button>
    </template>
  </div>
</template>

<style scoped>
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
</style>
