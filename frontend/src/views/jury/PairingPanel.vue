<script setup lang="ts">
import { ref, watchEffect } from 'vue'
import QRCode from 'qrcode'
import { api } from '../../api'
import { fmtCode } from '../../format'
import type { PairingStatus } from '../../types'
import PollTimer from '../../components/PollTimer.vue'

const props = defineProps<{ code: string }>()
const emit = defineEmits<{
  paired: []
  /** The device has no pairing any more (e.g. cookie lost): request a new code. */
  restart: []
  /** Another tab of this device requested a newer code. */
  code: [code: string]
}>()

const qrSvg = ref('')
const pairUrl = (code: string) => `${location.origin}/admin/pair?code=${encodeURIComponent(code)}`

watchEffect(async () => {
  qrSvg.value = await QRCode.toString(pairUrl(props.code), { type: 'svg', margin: 1, errorCorrectionLevel: 'M' })
})

async function poll() {
  const result = await api.get<PairingStatus>('/api/jury/pairing')
  if (result.status === 'paired') emit('paired')
  else if (result.status === 'none') emit('restart')
  else if (result.code !== props.code) emit('code', result.code)
}
</script>

<template>
  <section class="pairing">
    <header>
      <h1>JuryVote</h1>
      <PollTimer :interval-ms="2000" :action="poll" />
    </header>
    <p class="muted">Show this code to the organizer to join the jury.</p>
    <div class="qr" v-html="qrSvg" />
    <p class="code">{{ fmtCode(code) }}</p>
  </section>
</template>

<style scoped>
.pairing {
  margin: auto;
  padding: 1.5rem;
  width: 100%;
  max-width: 26rem;
  text-align: center;
}
header {
  display: flex;
  justify-content: space-between;
  align-items: center;
}
h1 {
  margin: 0;
  font-size: 1.4rem;
}
.qr {
  background: #fff;
  border-radius: 12px;
  padding: 0.75rem;
  margin: 1rem auto;
  max-width: 20rem;
  box-shadow: var(--shadow);
}
.qr :deep(svg) {
  display: block;
  width: 100%;
  height: auto;
}
.code {
  font-family: ui-monospace, SFMono-Regular, Menlo, monospace;
  font-size: 2rem;
  letter-spacing: 0.15em;
  font-weight: 700;
  margin: 0.5rem 0;
}
</style>
