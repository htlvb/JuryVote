<script setup lang="ts">
/** An indeterminate progress bar for data that is loading. The label is read out by screen readers; `showLabel`
 *  also prints it under the bar. */
withDefaults(defineProps<{ label?: string; showLabel?: boolean }>(), { label: 'Wird geladen …', showLabel: false })
</script>

<template>
  <div class="loading-bar" role="progressbar" :aria-label="label" aria-busy="true">
    <div class="track"><div class="runner"></div></div>
    <p v-if="showLabel" class="muted label">{{ label }}</p>
  </div>
</template>

<style scoped>
.loading-bar {
  margin: 0.75rem 0 1rem;
}
.track {
  position: relative;
  height: 4px;
  overflow: hidden;
  border-radius: 999px;
  background: var(--accent-soft);
}
.runner {
  position: absolute;
  inset: 0 auto 0 0;
  width: 35%;
  border-radius: inherit;
  background: var(--accent);
  animation: run 1.2s ease-in-out infinite;
}
@keyframes run {
  from {
    transform: translateX(-100%);
  }
  to {
    transform: translateX(290%);
  }
}
/* Without motion: a steady, half-filled bar that pulses gently instead of running. */
@media (prefers-reduced-motion: reduce) {
  .runner {
    width: 100%;
    animation: pulse 2s ease-in-out infinite;
  }
  @keyframes pulse {
    50% {
      opacity: 0.4;
    }
  }
}
.label {
  margin: 0.4rem 0 0;
  font-size: 0.9rem;
}
</style>
