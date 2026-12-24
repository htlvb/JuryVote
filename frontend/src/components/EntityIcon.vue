<script setup lang="ts">
/** Marks what a name is: a pitch team (two people) or a jury member (gavel). Decorative; the text says the rest. */
defineProps<{ kind: 'team' | 'juror' }>()
</script>

<template>
  <svg
    class="entity-icon"
    viewBox="0 0 24 24"
    fill="none"
    stroke="currentColor"
    stroke-width="2"
    stroke-linecap="round"
    stroke-linejoin="round"
    aria-hidden="true"
  >
    <template v-if="kind === 'team'">
      <circle cx="9" cy="7.5" r="3.5" />
      <path d="M2.5 20.5c0-3.8 2.9-6.5 6.5-6.5s6.5 2.7 6.5 6.5" />
      <circle cx="16.5" cy="8.5" r="2.75" />
      <path d="M17.5 14.2c2.6.4 4 2.7 4 5.8" />
    </template>
    <template v-else>
      <g transform="rotate(-45 12 12)">
        <rect x="7" y="2.5" width="10" height="5.5" rx="1.2" />
        <path d="M12 8v11" />
      </g>
      <path d="M12.5 21.5h9" />
    </template>
  </svg>
</template>

<style scoped>
.entity-icon {
  flex: none;
  width: 1.05em;
  height: 1.05em;
  vertical-align: -0.15em;
}
</style>
