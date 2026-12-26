<script setup lang="ts">
import { api } from '../../../api'
import type { CriterionInput } from '../../../types'
import { move, useEditorCopy, useSectionMessages, useStage } from './context'
import SectionMessages from './SectionMessages.vue'

/** The criteria of a jury stage: names, descriptions and weights until closing; the set and ranges until scored. */
const ctx = useStage()
const { stage, base, editable, structureEditable } = ctx
const { run, error, retry, notice, busy } = useSectionMessages()
const { copy: criteria, dirty, sync } = useEditorCopy(ctx, (s): CriterionInput[] => s.criteria.map((x) => ({ ...x })))

const add = () => criteria.value.push({ id: null, name: '', description: '', weight: 1, minScore: 0, maxScore: 5 })

async function save() {
  if (busy.value) return
  await run(() => api.put(`${base.value}/criteria`, { criteria: criteria.value }), 'Kriterien gespeichert.', () => sync(true))
}
</script>

<template>
  <section v-if="stage" class="card">
    <h2>
      Kriterien <span class="muted">({{ stage.criteria.length }})</span>
    </h2>
    <p v-if="editable && stage.structureLocked" class="muted">
      Es wird schon bewertet: Namen, Beschreibungen und Gewichtungen können sich noch ändern, Kriterien und
      Punktebereiche nicht mehr.
    </p>
    <div class="criteria">
      <div v-for="(c, i) in criteria" :key="c.id ?? `new-${i}`" class="criterion">
        <div v-if="editable" class="criterion-main">
          <input v-model="c.name" placeholder="Name (z. B. Innovation & Kreativität)" maxlength="200" />
          <textarea v-model="c.description" placeholder="Beschreibung (optional, für die Jury sichtbar)" maxlength="1000" rows="2" />
        </div>
        <div v-else class="criterion-main">
          <strong class="text">{{ c.name }}</strong>
          <span v-if="c.description" class="text muted">{{ c.description }}</span>
        </div>
        <div class="numbers">
          <label>
            Gewichtung
            <input v-if="editable" v-model.number="c.weight" type="number" min="0.1" max="100" step="0.1" />
            <span v-else class="value">{{ c.weight }}</span>
          </label>
          <label>
            Min
            <input v-if="structureEditable" v-model.number="c.minScore" type="number" min="0" step="1" />
            <span v-else class="value">{{ c.minScore }}</span>
          </label>
          <label>
            Max
            <input v-if="structureEditable" v-model.number="c.maxScore" type="number" min="1" step="1" />
            <span v-else class="value">{{ c.maxScore }}</span>
          </label>
        </div>
        <span v-if="structureEditable" class="row-actions">
          <button type="button" title="Nach oben" :disabled="i === 0" @click="move(criteria, i, -1)">↑</button>
          <button type="button" title="Nach unten" :disabled="i === criteria.length - 1" @click="move(criteria, i, 1)">↓</button>
          <button type="button" title="Entfernen" @click="criteria.splice(i, 1)">✕</button>
        </span>
      </div>
    </div>
    <div v-if="editable" class="row">
      <button v-if="structureEditable" type="button" @click="add">+ Kriterium hinzufügen</button>
      <button type="button" class="primary" :disabled="!dirty || busy" @click="save">Kriterien speichern</button>
    </div>
    <SectionMessages :error="error" :retry="retry" :notice="notice" />
  </section>
</template>

<style scoped>
.criteria {
  display: grid;
  gap: 0.6rem;
  margin-bottom: 0.75rem;
}
.criterion {
  display: grid;
  grid-template-columns: 1fr auto auto;
  gap: 0.6rem;
  align-items: start;
  padding: 0.6rem;
  border: 1px solid var(--border);
  border-radius: var(--radius);
}
.criterion-main {
  display: grid;
  gap: 0.4rem;
}
.numbers {
  display: grid;
  grid-template-columns: repeat(3, 5.5rem);
  gap: 0.4rem;
}
.numbers label {
  display: grid;
  font-size: 0.8rem;
  color: var(--muted);
}
@media (max-width: 40rem) {
  .criterion {
    grid-template-columns: 1fr;
  }
}
</style>
