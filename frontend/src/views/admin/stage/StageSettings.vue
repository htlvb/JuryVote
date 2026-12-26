<script setup lang="ts">
import { computed } from 'vue'
import { api } from '../../../api'
import { fmt, fmtDate } from '../../../format'
import type { Advancement, Stage } from '../../../types'
import { useEditorCopy, useSectionMessages, useStage } from './context'
import SectionMessages from './SectionMessages.vue'

/** Name, result visibility (public stages), who advances, closing time and ranking weights. The kind is fixed. */
const props = defineProps<{
  /** What participants do, for "fixed once someone has …": "abgestimmt" or "bewertet". */
  activity: string
  /** Public stages: whether voters see the result after closing. */
  showPublicResults?: boolean
}>()

const ctx = useStage()
const { stage, base, stageName } = ctx
const { run, error, retry, notice, busy } = useSectionMessages()

interface SettingsForm {
  name: string
  publicResults: boolean
  rule: Advancement['rule']
  value: number | null
  closing: 'manual' | 'time'
  closesAt: string // datetime-local
  weights: Record<number, number>
}

/** ISO → value of an <input type="datetime-local"> in the browser's time zone. */
function toLocalInput(iso: string | null) {
  if (!iso) return ''
  const d = new Date(iso)
  return new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 16)
}

function formOf(s: Stage): SettingsForm {
  const weights: Record<number, number> = {}
  for (const e of s.earlierStages) weights[e.id] = 0
  weights[s.id] = 0
  for (const w of s.weights) weights[w.stageId] = w.weight
  return {
    name: s.name,
    publicResults: s.publicResults,
    rule: s.advancement.rule,
    value: s.advancement.value,
    closing: s.closesAt ? 'time' : 'manual',
    closesAt: toLocalInput(s.closesAt),
    weights,
  }
}
const { copy: form, dirty, sync } = useEditorCopy(ctx, formOf)

/** The closing mode can change until someone scores or votes. */
const closingEditable = computed(() => stage.value?.status === 'planned' || stage.value?.status === 'open')
const closed = computed(() => stage.value?.status === 'closed')
const weightSum = computed(() => Object.values(form.value.weights).reduce((a, b) => a + (Number(b) || 0), 0))

/** Choosing "Zu einer festen Zeit" without a time yet suggests the next full hour (07:31:42 → 08:00). */
function onClosingChange() {
  const f = form.value
  if (f.closing !== 'time' || f.closesAt) return
  const next = new Date()
  next.setHours(next.getHours() + 1, 0, 0, 0)
  f.closesAt = toLocalInput(next.toISOString())
}

async function save() {
  const s = stage.value
  const f = form.value
  if (!s || busy.value || closed.value) return
  await run(
    () =>
      api.put(`${base.value}/settings`, {
        name: f.name,
        publicResults: f.publicResults,
        // Fixed once the stage is running: send it back unchanged (the input only has minute precision).
        closesAt: !closingEditable.value
          ? s.closesAt
          : f.closing === 'time' && f.closesAt
            ? new Date(f.closesAt).toISOString()
            : null,
        advancement: { rule: f.rule, value: f.rule === 'all' ? null : f.value },
        weights: Object.entries(f.weights).map(([stageId, weight]) => ({ stageId: Number(stageId), weight: Number(weight) || 0 })),
      }),
    'Einstellungen gespeichert.',
    () => sync(true),
  )
}
</script>

<template>
  <section v-if="stage" class="card">
    <h2>Einstellungen</h2>
    <form class="settings" @submit.prevent="save">
      <!-- A closed stage shows its settings read-only: the server no longer accepts changes. -->
      <fieldset class="fields" :disabled="closed">
        <label>
          Name
          <input v-model="form.name" maxlength="100" required />
        </label>
        <label v-if="props.showPublicResults" class="check">
          <input v-model="form.publicResults" type="checkbox" />
          Den Abstimmenden nach dem Ende das Ergebnis zeigen
        </label>
        <label v-if="!stage.isLast">
          Wer kommt weiter
          <span class="inline">
            <select v-model="form.rule">
              <option value="all">Alle Teams</option>
              <option value="top">Die besten N</option>
              <option value="minPoints">Mindestens N Punkte</option>
              <option value="minPercent">Mindestens N % (gesamt)</option>
            </select>
            <input
              v-if="form.rule !== 'all'"
              v-model.number="form.value"
              type="number"
              :min="form.rule === 'top' ? 1 : 0"
              :step="form.rule === 'top' ? 1 : 0.1"
              required
              aria-label="N"
            />
          </span>
        </label>
        <label>
          Ende
          <span v-if="closingEditable" class="inline">
            <select v-model="form.closing" @change="onClosingChange">
              <option value="manual">Manuell</option>
              <option value="time">Zu einer festen Zeit</option>
            </select>
            <input v-if="form.closing === 'time'" v-model="form.closesAt" type="datetime-local" required />
          </span>
          <span v-else class="value">
            {{ stage.closesAt ? fmtDate(stage.closesAt) : 'Manuell' }}
            <span v-if="!closed" class="muted small">(fest, weil schon {{ activity }} wird)</span>
          </span>
        </label>
        <fieldset v-if="stage.earlierStages.length" class="weights">
          <legend>Die Rangliste zählt</legend>
          <label v-for="id in [...stage.earlierStages.map((e) => e.id), stage.id]" :key="id" class="weight">
            <span>{{ stageName(id) }}</span>
            <span class="inline"><input v-model.number="form.weights[id]" type="number" min="0" max="100" step="1" /> %</span>
          </label>
          <p class="small" :class="Math.abs(weightSum - 100) > 0.01 ? 'error' : 'muted'">
            Summe {{ fmt(weightSum) }} % (muss 100 % sein). Jede Phase zählt mit ihrem Ergebnis in % ihres Maximums.
          </p>
        </fieldset>
      </fieldset>
      <p v-if="closed" class="muted small">Die Phase ist abgeschlossen; ihre Einstellungen lassen sich nicht mehr ändern.</p>
      <div v-else>
        <button class="primary" :disabled="!dirty || busy">Einstellungen speichern</button>
      </div>
    </form>
    <SectionMessages :error="error" :retry="retry" :notice="notice" />
  </section>
</template>

<style scoped>
.settings {
  display: grid;
  gap: 0.75rem;
  max-width: 36rem;
}
/* Only groups the fields, so a closed stage can disable them all. */
.fields {
  display: grid;
  gap: 0.75rem;
  border: 0;
  padding: 0;
  margin: 0;
  min-width: 0;
}
.fields > label {
  display: grid;
  gap: 0.25rem;
}
/* As wide as checkbox and text: a click elsewhere in the row doesn't toggle it. */
.fields > label.check {
  display: inline-flex;
  justify-self: start;
  align-items: center;
  gap: 0.5rem;
  cursor: pointer;
}
.inline {
  display: flex;
  gap: 0.5rem;
  align-items: center;
}
.inline input[type='number'] {
  width: 6rem;
}
.weights {
  border: 1px solid var(--border);
  border-radius: var(--radius);
  padding: 0.5rem 0.75rem;
  display: grid;
  gap: 0.4rem;
}
.weight {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 1rem;
}
</style>
