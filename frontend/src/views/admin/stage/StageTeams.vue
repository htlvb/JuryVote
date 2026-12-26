<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { api } from '../../../api'
import { useFailure } from '../../../failure'
import EntityIcon from '../../../components/EntityIcon.vue'
import NameTag from '../../../components/NameTag.vue'
import { useStage } from './context'
import SectionMessages from './SectionMessages.vue'

/** Teams of an opened later stage: until someone scores or votes, a team can be added (wildcard) or removed. */
defineProps<{
  /** What participants do, for "until someone has …": "abgestimmt" or "bewertet". */
  activity: string
}>()

const { stage, base, load } = useStage()
// Outcome inside this card, not below the page header.
const { message: error, retry, attempt } = useFailure()

const editable = computed(() => {
  const s = stage.value
  return !!s && s.status === 'open' && s.position > 1 && !s.structureLocked
})
const selection = ref<number[]>(stage.value?.teams.map((t) => t.id) ?? [])
const saving = ref(false)
watch(stage, (s) => {
  if (!saving.value && s) selection.value = s.teams.map((t) => t.id)
})

const isPicked = (teamId: number) => selection.value.includes(teamId)
/** The last team left can't be removed: a stage needs at least one. */
const isOnlyPick = (teamId: number) => selection.value.length === 1 && selection.value[0] === teamId

function toggle(teamId: number) {
  if (saving.value || isOnlyPick(teamId)) return
  selection.value = isPicked(teamId) ? selection.value.filter((id) => id !== teamId) : [...selection.value, teamId]
  void save()
}

/** Saves each change right away and reloads, so ranking and counts follow immediately. */
function save() {
  if (!selection.value.length) return
  // A retry sends this selection again (the checkboxes show the server's teams after a failure).
  const teamIds = [...selection.value]
  return attempt(async () => {
    saving.value = true
    try {
      await api.put(`${base.value}/teams`, { teamIds })
    } finally {
      // The list follows the server, also after an error; a failed refresh shows at the poll timer.
      await load().catch(() => {})
      saving.value = false
      selection.value = stage.value?.teams.map((t) => t.id) ?? []
    }
  })
}
</script>

<template>
  <section v-if="stage && editable" class="card">
    <h2><EntityIcon kind="team" /> Teams dieser Phase</h2>
    <p class="muted">
      Die Regel hat diese Teams aus der vorherigen Phase ausgewählt. Bis {{ activity }} wird, kann ein Team
      hinzugefügt (z. B. eine Wildcard) oder entfernt werden (z. B. weil es zurückgezogen hat).
    </p>
    <div class="team-picks" role="group" aria-label="Teams dieser Phase">
      <button
        v-for="t in stage.previousTeams"
        :key="t.id"
        type="button"
        class="team-pick"
        :class="{ picked: isPicked(t.id) }"
        :aria-pressed="isPicked(t.id)"
        :disabled="saving || isOnlyPick(t.id)"
        :title="isOnlyPick(t.id) ? 'Mindestens ein Team muss in der Phase bleiben' : isPicked(t.id) ? 'Aus dieser Phase entfernen' : 'Zu dieser Phase hinzufügen'"
        @click="toggle(t.id)"
      >
        <span class="mark" aria-hidden="true">{{ isPicked(t.id) ? '✓' : '+' }}</span>
        <span class="text">
          <NameTag kind="team" :name="t.title" />
          <span v-if="t.subtitle" class="subtitle">{{ t.subtitle }}</span>
        </span>
      </button>
    </div>
    <SectionMessages :error="error" :retry="retry" notice="" />
    <p class="muted small">Änderungen werden sofort gespeichert. Eine Phase behält mindestens ein Team.</p>
  </section>
</template>

<style scoped>
.team-picks {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  margin: 0 0 0.75rem;
}
.team-pick {
  display: inline-flex;
  align-items: baseline;
  gap: 0.45rem;
  max-width: 100%;
  overflow-wrap: anywhere;
  text-align: left;
  color: var(--muted);
}
.team-pick .text {
  display: grid;
}
.team-pick .subtitle {
  font-size: 0.8rem;
  color: var(--muted);
}
.team-pick .mark {
  flex: none;
  width: 1em;
  text-align: center;
  font-weight: 700;
}
/* In this stage: filled like a pressed toggle. */
.team-pick.picked,
.team-pick.picked:hover:not(:disabled) {
  background: var(--accent-soft);
  border-color: var(--accent);
  color: var(--text);
}
.team-pick.picked .mark {
  color: var(--accent);
}
</style>
