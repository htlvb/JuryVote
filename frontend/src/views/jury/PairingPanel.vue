<script setup lang="ts">
import { ref, watchEffect } from 'vue'
import QRCode from 'qrcode'
import { api } from '../../api'
import logo from '../../assets/logo.svg'
import { fmtCode } from '../../format'
import type { PairingStatus } from '../../types'
import PollTimer from '../../components/PollTimer.vue'

const props = defineProps<{ code: string }>()
const emit = defineEmits<{
  paired: []
  /** The device has no pairing any more (e.g. cookie lost or code expired): request a new code. */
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
    <header class="bar">
      <img :src="logo" alt="" class="logo" />
      <h1>JuryVote</h1>
    </header>

    <div class="content">
      <p class="muted">Show this code to the organizer to join the jury.</p>
      <div class="qr" v-html="qrSvg" />
      <p class="code">{{ fmtCode(code) }}</p>
    </div>
    <!-- 2 s interval: polls without an indicator (see PollTimer) -->
    <PollTimer :interval-ms="2000" :action="poll" />
  </section>
</template>

<style scoped>
.pairing {
  flex: 1;
  display: flex;
  flex-direction: column;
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
.bar .logo {
  height: 2rem;
}
h1 {
  margin: 0;
  font-size: 1.4rem;
}
.content {
  margin: auto;
  padding: 1.5rem;
  width: 100%;
  max-width: 26rem;
  text-align: center;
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
