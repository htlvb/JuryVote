<script setup lang="ts">
import { ref } from 'vue'
import { api, errorMessage } from '../../../api'
import NameTag from '../../../components/NameTag.vue'
import { useStage } from './context'
import SectionMessages from './SectionMessages.vue'

/** Marks the team that is pitching now. Clicking the marked team again clears the mark. */
defineProps<{
  /** What the mark does on the participants' devices. */
  hint: string
}>()

const { stage, results, base, load, isCurrent } = useStage()
// Outcome inside this card, not below the page header.
const error = ref('')

async function setCurrentTeam(teamId: number) {
  const r = results.value
  if (!r) return
  const previous = r.stage.currentTeamId
  const next = previous === teamId ? null : teamId
  r.stage.currentTeamId = next
  error.value = ''
  try {
    await api.put(`${base.value}/current-team`, { teamId: next })
    await load()
  } catch (e) {
    r.stage.currentTeamId = previous
    error.value = errorMessage(e)
  }
}
</script>

<template>
  <section v-if="stage && isCurrent && stage.teams.length" class="card">
    <h2>Pitcht gerade</h2>
    <div class="pitching" role="group" aria-label="Pitcht gerade">
      <button
        v-for="t in stage.teams"
        :key="t.id"
        type="button"
        class="pitch"
        :class="{ live: t.id === stage.currentTeamId }"
        :aria-pressed="t.id === stage.currentTeamId"
        :title="t.id === stage.currentTeamId ? 'Nochmal klicken, um die Markierung aufzuheben' : 'Als „pitcht gerade“ markieren'"
        @click="setCurrentTeam(t.id)"
      >
        <NameTag kind="team" :name="t.title" />
      </button>
    </div>
    <SectionMessages :error="error" notice="" />
    <p class="muted small">{{ hint }} Ein weiterer Klick hebt die Markierung auf.</p>
  </section>
</template>

<style scoped>
.pitching {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
}
.pitch {
  max-width: 100%;
  overflow-wrap: anywhere;
  text-align: left;
}
.pitch.live,
.pitch.live:hover:not(:disabled) {
  background: var(--live);
  border-color: var(--live);
  color: var(--live-text);
  font-weight: 600;
}
</style>
