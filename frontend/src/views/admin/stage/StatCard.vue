<script setup lang="ts">
import EntityIcon from '../../../components/EntityIcon.vue'

/** One figure in the row of statistics at the top of the stage page. */
defineProps<{
  label: string
  value: string | number
  icon?: 'team' | 'juror'
  /** Highlights the value (e.g. missing votes). */
  warn?: boolean
}>()
</script>

<template>
  <div class="card stat" :class="{ warn }">
    <span class="muted"><EntityIcon v-if="icon" :kind="icon" /> {{ label }}</span>
    <strong>{{ value }}</strong>
  </div>
</template>

<style scoped>
.stat {
  display: flex;
  flex-direction: column;
  margin: 0;
}
.stat strong {
  font-size: 1.6rem;
}
.stat.warn strong {
  color: var(--warn);
}
</style>
