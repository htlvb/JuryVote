<script setup lang="ts">
import { computed, ref } from 'vue'

/**
 * A failed request: the message and, if `retry` is given, a button that runs it again. While the retry runs (or while
 * `busy`), the button is disabled and says so; the bar stays until the caller removes it.
 */
const props = withDefaults(
  defineProps<{ message: string; retry?: (() => unknown) | null; busy?: boolean; retryLabel?: string }>(),
  { retry: null, busy: false, retryLabel: 'Erneut versuchen' },
)

const running = ref(false)
const isBusy = computed(() => props.busy || running.value)

async function onRetry() {
  if (!props.retry || isBusy.value) return
  running.value = true
  try {
    await props.retry()
  } catch {
    /* the caller shows the new failure */
  } finally {
    running.value = false
  }
}
</script>

<template>
  <div class="error-bar" role="alert">
    <span class="message">{{ message }}</span>
    <button v-if="retry" type="button" :disabled="isBusy" @click="onRetry">{{ isBusy ? 'Einen Moment …' : retryLabel }}</button>
  </div>
</template>

<style scoped>
.error-bar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.5rem 1rem;
  margin: 0.75rem 0 1rem;
  padding: 0.6rem 0.6rem 0.6rem 0.9rem;
  border: 1px solid color-mix(in srgb, var(--danger) 35%, transparent);
  border-radius: var(--radius);
  background: var(--danger-bg);
  color: var(--danger);
}
.message {
  flex: 1 1 16rem;
  font-weight: 500;
}
button {
  flex: none;
}
</style>
