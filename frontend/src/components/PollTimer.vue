<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'

/**
 * Runs `action` every `intervalMs` and shows the countdown.
 * Clicking it runs the action immediately and restarts the countdown.
 * Rule: intervals below 5 seconds poll in the background without an indicator.
 */
const props = withDefaults(
  defineProps<{
    intervalMs: number
    action: () => Promise<unknown>
    immediate?: boolean
  }>(),
  { immediate: false },
)

const MIN_VISIBLE_INTERVAL_MS = 5000
const visible = props.intervalMs >= MIN_VISIBLE_INTERVAL_MS

const remaining = ref(props.intervalMs)
const running = ref(false)
let timer: ReturnType<typeof setInterval> | undefined
let last = Date.now()

async function trigger() {
  if (running.value) return
  running.value = true
  try {
    await props.action()
  } catch {
    /* the action reports its own errors */
  } finally {
    running.value = false
    remaining.value = props.intervalMs
    last = Date.now()
  }
}

function tick() {
  if (running.value) return
  const now = Date.now()
  remaining.value -= now - last
  last = now
  if (remaining.value <= 0) void trigger()
}

onMounted(() => {
  last = Date.now()
  timer = setInterval(tick, 200)
  if (props.immediate) void trigger()
})
onBeforeUnmount(() => clearInterval(timer))

defineExpose({ trigger })

const seconds = computed(() => Math.max(0, Math.ceil(remaining.value / 1000)))
const progress = computed(() => Math.min(1, Math.max(0, remaining.value / props.intervalMs)))
const circumference = 2 * Math.PI * 8
</script>

<template>
  <button v-if="visible" type="button" class="poll-timer" :class="{ running }" title="Refresh now" @click="trigger">
    <svg viewBox="0 0 20 20" width="18" height="18" aria-hidden="true">
      <circle cx="10" cy="10" r="8" class="track" />
      <circle
        cx="10"
        cy="10"
        r="8"
        class="bar"
        :stroke-dasharray="circumference"
        :stroke-dashoffset="circumference * (1 - progress)"
      />
    </svg>
    <span>{{ running ? '…' : `${seconds}s` }}</span>
  </button>
</template>

<style scoped>
.poll-timer {
  display: inline-flex;
  align-items: center;
  gap: 0.3rem;
  padding: 0.2rem 0.55rem 0.2rem 0.35rem;
  border: 1px solid var(--border);
  border-radius: 999px;
  background: var(--surface);
  color: var(--muted);
  font-size: 0.8rem;
  font-variant-numeric: tabular-nums;
  cursor: pointer;
  min-width: 4rem;
}
.poll-timer:hover {
  color: var(--text);
  border-color: var(--accent);
}
svg {
  transform: rotate(-90deg);
}
.track {
  fill: none;
  stroke: var(--border);
  stroke-width: 2.5;
}
.bar {
  fill: none;
  stroke: var(--accent);
  stroke-width: 2.5;
  stroke-linecap: round;
  transition: stroke-dashoffset 0.2s linear;
}
.running svg {
  animation: spin 0.8s linear infinite;
}
@keyframes spin {
  to {
    transform: rotate(270deg);
  }
}
</style>
