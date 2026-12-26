<script setup lang="ts">
import { onBeforeUnmount, ref } from 'vue'
import { api, ApiError, errorMessage } from '../api'
import type { JoinLink } from '../types'
import PollTimer from './PollTimer.vue'
import QrCode from './QrCode.vue'

/**
 * The QR code on a stage page: a one-time link that makes the device scanning it join the stage (on a public stage it
 * issues access codes for a day, on a jury stage it becomes a juror). Polls every 2 s; once a device has used the
 * link, the next poll brings a new one. Hiding the panel invalidates the unused link.
 */
const props = defineProps<{
  stageId: number
  /** Shown when a device has used the link. */
  joinedNotice: string
  /** Shows how many devices joined in the last 24 hours (the cookies of issuing devices last that long). */
  showCount?: boolean
}>()
const emit = defineEmits<{ joined: [] }>()

const link = ref<JoinLink | null>(null)
/** A failed refresh: the QR code fades out, it may be outdated (the next poll retries). */
const failed = ref('')
/** The stage takes no devices (closed, or a jury stage without teams or criteria) or is gone: no link, a message. */
const error = ref('')
const notice = ref('')
const stopped = ref(false)
const url = (token: string) => `${location.origin}/i/${token}`
// Another device can't reach "localhost": the admin page must be opened via its network address.
const hostname = location.hostname
const onLocalhost = ['localhost', '127.0.0.1', '[::1]'].includes(hostname)

async function poll() {
  if (stopped.value) return
  try {
    const next = await api.put<JoinLink>(`/api/admin/stages/${props.stageId}/join-link`, {})
    if (link.value && next.devices > link.value.devices) {
      notice.value = props.joinedNotice
      emit('joined')
    }
    link.value = next
    failed.value = ''
  } catch (e) {
    // The stage has closed or a jury stage lacks teams or criteria (409), or it is gone (404): no link for now.
    if (e instanceof ApiError && (e.status === 404 || e.status === 409)) {
      error.value = errorMessage(e)
      stopped.value = true
      link.value = null
    } else failed.value = errorMessage(e)
  }
}

onBeforeUnmount(() => {
  api.del(`/api/admin/stages/${props.stageId}/join-link`).catch(() => {})
})
</script>

<template>
  <div class="join-link">
    <p v-if="error" class="error">{{ error }}</p>
    <template v-else>
      <!-- Keeps the screen on while shown. Until the first link arrives, an empty square keeps its place. -->
      <QrCode v-if="link" class="qr" :class="{ failed }" :value="url(link.token)" :title="failed || undefined" />
      <div v-else class="qr placeholder" :class="{ failed }" :title="failed || undefined" />
      <!-- Its line is always there (invisible until a device joins), so nothing moves when it appears. -->
      <p class="notice" :class="{ hidden: !notice }" :aria-hidden="!notice">{{ notice || joinedNotice }}</p>
      <p v-if="showCount" class="muted small">
        In den letzten 24 Stunden verbunden: {{ link?.devices ?? 0 }} {{ link?.devices === 1 ? 'Gerät' : 'Geräte' }}
      </p>
      <p v-if="onLocalhost" class="warning small">
        Diese Seite läuft auf „{{ hostname }}“: Andere Geräte erreichen diese Adresse nicht. Die Verwaltung
        bitte über die Netzwerkadresse dieses Computers öffnen.
      </p>
    </template>
    <PollTimer v-if="!stopped" :interval-ms="2000" :action="poll" immediate />
  </div>
</template>

<style scoped>
.join-link {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 0.5rem;
  text-align: center;
}
.join-link p {
  margin: 0;
}
.qr {
  width: min(100%, 260px);
  transition: opacity 0.5s ease;
}
/* The refresh failed, the code may be outdated: faded until the next refresh works. Opacity takes no space. */
.qr.failed {
  opacity: 0.12;
}
.placeholder {
  aspect-ratio: 1;
  background: var(--border);
  opacity: 0.4;
}
.placeholder.failed {
  opacity: 0.12;
}
@media (prefers-reduced-motion: reduce) {
  .qr {
    transition: none;
  }
}
.notice.hidden {
  visibility: hidden;
}
.warning {
  color: var(--warn);
}
</style>
