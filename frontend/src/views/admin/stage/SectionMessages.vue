<script setup lang="ts">
import ErrorBar from '../../../components/ErrorBar.vue'

/** The outcome of a section's last action, shown inside the section: a failure with its retry, or a notice. */
defineProps<{ error: string; notice: string; retry?: (() => unknown) | null }>()
</script>

<template>
  <ErrorBar v-if="error" class="section-message" :message="error" :retry="retry" />
  <p v-else-if="notice" class="notice section-message" role="status">{{ notice }}</p>
</template>

<style scoped>
.section-message,
.error-bar.section-message {
  margin: 0.75rem 0 0;
}
</style>
