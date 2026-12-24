<script setup lang="ts">
import EntityIcon from './EntityIcon.vue'

/** A team name (icon + bold) or a jury member name (icon + regular weight), the same everywhere. */
defineProps<{ kind: 'team' | 'juror'; name: string }>()
</script>

<template>
  <span class="name-tag" :class="kind">
    <EntityIcon :kind="kind" />
    <span class="name">{{ name }}</span>
  </span>
</template>

<style scoped>
.name-tag {
  display: inline-flex;
  align-items: baseline;
  gap: 0.35em;
  min-width: 0;
}
.name-tag :deep(.entity-icon) {
  align-self: center;
}
.name {
  overflow-wrap: anywhere;
}
.team .name {
  font-weight: 600;
}
.juror .name {
  font-weight: 400;
}
</style>
