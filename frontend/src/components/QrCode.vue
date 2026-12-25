<script setup lang="ts">
import { ref, watch } from 'vue'
import QRCode from 'qrcode'
import { useWakeLock } from '../wakeLock'

/**
 * A QR code (SVG, dark on white) that fills its container's width. While any QR code is shown, the screen stays on.
 * (Web pages can't raise the screen brightness; the white background is as bright as a page gets.)
 */
const props = withDefaults(
  defineProps<{
    value: string
    /** Quiet zone in modules; 0 when the surroundings are white anyway. */
    margin?: number
  }>(),
  { margin: 1 },
)

const svg = ref('')
let latest = 0

// Keeps the previous code until the new one is drawn, so a changing code doesn't flicker.
watch(
  () => [props.value, props.margin] as const,
  async ([value, margin]) => {
    const run = ++latest
    const next = await QRCode.toString(value, { type: 'svg', margin, errorCorrectionLevel: 'M' })
    if (run === latest) svg.value = next
  },
  { immediate: true },
)

useWakeLock()
</script>

<template>
  <!-- eslint-disable-next-line vue/no-v-html -- SVG generated locally -->
  <div class="qr-code" v-html="svg" />
</template>

<style scoped>
.qr-code {
  background: #fff;
}
.qr-code :deep(svg) {
  display: block;
  width: 100%;
  height: auto;
}
</style>
