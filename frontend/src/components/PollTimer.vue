<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref } from 'vue'
import { errorMessage } from '../api'

/**
 * Runs `action` every `intervalMs` and shows the countdown.
 * Clicking it runs the action immediately and restarts the countdown.
 * If the action fails, its error is shown right next to the countdown (so the page doesn't shift) until it succeeds.
 * Rule: intervals below 5 seconds poll in the background without an indicator (the action shows its own errors).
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
/** The last run's error; cleared when a run succeeds. */
const error = ref('')

// The ring is animated by one CSS transition per countdown (full → empty over the whole interval), with
// the duration set on the element, so the browser animates it smoothly; JS only updates the seconds.
const circumference = 2 * Math.PI * 8
const bar = ref<SVGCircleElement | null>(null)
const draining = ref(false)

async function restartRing() {
  draining.value = false
  await nextTick()
  bar.value?.getBoundingClientRect() // flush the "full" state so the transition starts from there
  draining.value = true
}

const barStyle = computed(() =>
  draining.value && !running.value
    ? { strokeDashoffset: circumference, transition: `stroke-dashoffset ${props.intervalMs}ms linear` }
    : { strokeDashoffset: running.value ? circumference : 0, transition: 'none' },
)
let timer: ReturnType<typeof setInterval> | undefined
let last = Date.now()

async function trigger() {
  if (running.value) return
  running.value = true
  try {
    await props.action()
    error.value = ''
  } catch (e) {
    error.value = errorMessage(e)
  } finally {
    running.value = false
    remaining.value = props.intervalMs
    last = Date.now()
    if (visible) void restartRing()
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
  if (visible) void restartRing()
  if (props.immediate) void trigger()
})
onBeforeUnmount(() => clearInterval(timer))

defineExpose({ trigger })

const seconds = computed(() => Math.max(0, Math.ceil(remaining.value / 1000)))
</script>

<template>
  <span v-if="visible" class="poll">
    <button type="button" class="poll-timer" :class="{ running, failed: !!error }" title="Jetzt aktualisieren" @click="trigger">
      <svg viewBox="0 0 20 20" width="18" height="18" aria-hidden="true">
        <circle cx="10" cy="10" r="8" class="track" />
        <circle ref="bar" cx="10" cy="10" r="8" class="bar" :stroke-dasharray="circumference" :style="barStyle" />
      </svg>
      <span>{{ running ? '…' : `${seconds}s` }}</span>
    </button>
    <span v-if="error" class="poll-error" role="status" :title="error">{{ error }}</span>
  </span>
</template>

<style scoped>
.poll {
  position: relative;
  display: inline-flex;
}
/*
 * Left of the countdown, over whatever is there, so nothing moves or wraps: one line, cut off if long (the full text
 * is in the tooltip), an opaque chip that reads on dark headers too.
 */
.poll-error {
  position: absolute;
  right: calc(100% + 0.4rem);
  top: 50%;
  transform: translateY(-50%);
  z-index: 3;
  padding: 0.15rem 0.55rem;
  border-radius: 999px;
  background: var(--danger-bg);
  color: var(--danger);
  font-size: 0.8rem;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
  max-width: min(24rem, 55vw);
}
.poll-timer.failed,
.poll-timer.failed:hover {
  border-color: var(--danger);
}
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
