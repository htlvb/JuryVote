<script setup lang="ts">
/** The outcome of a section's last action, shown inside the section. */
defineProps<{ error: string; notice: string }>()
</script>

<template>
  <p v-if="error" class="error section-message" role="alert">{{ error }}</p>
  <p v-else-if="notice" class="notice section-message" role="status">{{ notice }}</p>
</template>

<style scoped>
.section-message {
  margin: 0.75rem 0 0;
}
</style>
