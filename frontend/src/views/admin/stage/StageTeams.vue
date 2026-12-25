<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { api, errorMessage } from '../../../api'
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
const error = ref('')

const editable = computed(() => {
  const s = stage.value
  return !!s && s.status === 'open' && s.position > 1 && !s.structureLocked
})
const selection = ref<number[]>(stage.value?.teams.map((t) => t.id) ?? [])
const saving = ref(false)
watch(stage, (s) => {
  if (!saving.value && s) selection.value = s.teams.map((t) => t.id)
})

/** Saves each change right away and reloads, so ranking and counts follow immediately. */
async function save() {
  if (!selection.value.length) return
  saving.value = true
  error.value = ''
  try {
    await api.put(`${base.value}/teams`, { teamIds: selection.value })
  } catch (e) {
    error.value = errorMessage(e)
  }
  try {
    // The list follows the server, also after an error.
    await load()
  } catch {
    /* a failed refresh: the poll timer shows it on its next run */
  } finally {
    saving.value = false
    selection.value = stage.value?.teams.map((t) => t.id) ?? []
  }
}
</script>

<template>
  <section v-if="stage && editable" class="card">
    <h2><EntityIcon kind="team" /> Teams dieser Phase</h2>
    <p class="muted">
      Die Regel hat diese Teams aus der vorherigen Phase ausgewählt. Bis {{ activity }} wird, kannst du ein Team
      hinzufügen (z. B. eine Wildcard) oder entfernen (z. B. weil es zurückgezogen hat).
    </p>
    <ul class="team-picks">
      <li v-for="t in stage.previousTeams" :key="t.id">
        <label>
          <input
            v-model="selection"
            type="checkbox"
            :value="t.id"
            :disabled="saving || (selection.length === 1 && selection[0] === t.id)"
            @change="save"
          />
          <NameTag kind="team" :name="t.title" />
          <span v-if="t.subtitle" class="muted small">{{ t.subtitle }}</span>
        </label>
      </li>
    </ul>
    <SectionMessages :error="error" notice="" />
    <p class="muted small">Änderungen werden sofort gespeichert. Eine Phase behält mindestens ein Team.</p>
  </section>
</template>

<style scoped>
.team-picks {
  list-style: none;
  padding: 0;
  margin: 0 0 0.75rem;
  display: grid;
  gap: 0.35rem;
}
.team-picks label {
  display: flex;
  align-items: baseline;
  gap: 0.5rem;
}
</style>
