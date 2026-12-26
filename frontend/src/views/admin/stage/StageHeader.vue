<script setup lang="ts">
import { computed } from 'vue'
import { fmtDate } from '../../../format'
import ErrorBar from '../../../components/ErrorBar.vue'
import PollTimer from '../../../components/PollTimer.vue'
import { useStage } from './context'

/** Breadcrumb, title with previous/next stage, status, the actions every kind has, and the page's messages. */
defineProps<{
  /** Shown while the stage is planned: what can be prepared already. */
  plannedNote: string
}>()
defineEmits<{ export: [] }>()

const { stage, error, retry, notice, isCurrent, load, closeStage } = useStage()

const statusLabel = computed(
  () => ({ planned: 'Geplant', open: 'Offen', running: 'Läuft', closed: 'Abgeschlossen' })[stage.value?.status ?? 'open'],
)
</script>

<template>
  <template v-if="stage">
    <p class="muted crumbs">
      <RouterLink :to="`/admin/contests/${stage.contestId}`">{{ stage.contestName }}</RouterLink>
      /
    </p>
    <!-- The poll indicator always sits at the right of the title line; the buttons go between title and indicator if
         they fit, otherwise on the next line. -->
    <div class="head" :class="{ 'has-poll': isCurrent }">
      <div class="title-block">
        <div class="title-row">
          <h1><template v-if="stage.stageCount > 1">Phase {{ stage.position }}: </template>{{ stage.name }}</h1>
          <nav v-if="stage.stageCount > 1" class="stage-nav" aria-label="Phasen">
            <RouterLink
              v-if="stage.previousStage"
              class="button"
              :to="`/admin/stages/${stage.previousStage.id}`"
              :title="`Phase ${stage.previousStage.position}: ${stage.previousStage.name}`"
              aria-label="Vorherige Phase"
              >‹</RouterLink
            >
            <span v-else class="button disabled" aria-hidden="true">‹</span>
            <RouterLink
              v-if="stage.nextStage"
              class="button"
              :to="`/admin/stages/${stage.nextStage.id}`"
              :title="`Phase ${stage.nextStage.position}: ${stage.nextStage.name}`"
              aria-label="Nächste Phase"
              >›</RouterLink
            >
            <span v-else class="button disabled" aria-hidden="true">›</span>
          </nav>
        </div>
        <p class="muted status">
          <span class="badge" :class="stage.status">{{ statusLabel }}</span>
          {{ stage.kind === 'public' ? 'Publikumsvoting' : 'Jurybewertung' }}
          <template v-if="stage.openedAt"> · begonnen am {{ fmtDate(stage.openedAt) }}</template>
          <template v-if="stage.closedAt"> · abgeschlossen am {{ fmtDate(stage.closedAt) }}</template>
          <template v-else-if="stage.closesAt"> · endet {{ fmtDate(stage.closesAt) }}</template>
        </p>
      </div>
      <div class="actions">
        <slot name="actions" />
        <button type="button" @click="$emit('export')">CSV exportieren</button>
        <RouterLink v-if="stage.status === 'closed'" class="button primary" :to="`/admin/stages/${stage.id}/presentation`">
          Präsentation
        </RouterLink>
        <button v-if="isCurrent" type="button" class="danger" @click="closeStage">
          {{ stage.isLast ? 'Phase abschließen & Wettbewerb beenden' : 'Phase abschließen' }}
        </button>
      </div>
      <div v-if="isCurrent" class="poll">
        <PollTimer :interval-ms="5000" :action="load" />
      </div>
    </div>
    <ErrorBar v-if="error" :message="error" :retry="retry" />
    <p v-else-if="notice" class="notice">{{ notice }}</p>
    <p v-if="stage.status === 'planned'" class="muted">{{ plannedNote }}</p>
  </template>
</template>

<style scoped>
.crumbs {
  margin: 0;
}
.head {
  /* Height of the title line: the buttons and the poll indicator are centred on it. */
  --row: 2.75rem;
  position: relative;
  display: flex;
  flex-wrap: wrap;
  align-items: flex-start;
  justify-content: space-between;
  gap: 0.75rem 1rem;
  margin-bottom: 1rem;
}
/* Room for the poll indicator on the right, on every line. */
.head.has-poll {
  padding-right: 5.25rem;
}
.title-block {
  flex: 1 1 auto;
}
.title-row {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  flex-wrap: wrap;
  min-height: var(--row);
}
.title-row h1 {
  margin: 0;
}
.stage-nav {
  display: inline-flex;
  gap: 0.25rem;
}
.stage-nav .button {
  padding: 0.1rem 0.6rem;
  font-size: 1.1rem;
  line-height: 1.4;
}
.stage-nav .disabled {
  opacity: 0.4;
  pointer-events: none;
}
.actions {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  align-items: center;
  min-height: var(--row);
}
.poll {
  position: absolute;
  top: 0;
  right: 0;
  height: var(--row);
  display: flex;
  align-items: center;
}
/* Fills the title block without widening it: only the title decides whether the buttons fit beside it. */
.status {
  width: 0;
  min-width: 100%;
  margin: 0.25rem 0 0;
}
</style>
