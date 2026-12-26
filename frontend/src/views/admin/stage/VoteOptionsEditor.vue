<script setup lang="ts">
import { api } from '../../../api'
import type { VoteOptionInput } from '../../../types'
import { move, useEditorCopy, useSectionMessages, useStage } from './context'
import SectionMessages from './SectionMessages.vue'

/** The vote options of a public stage: names until closing; points, counts and the set until someone votes. */
const ctx = useStage()
const { stage, base, editable, structureEditable } = ctx
const { run, error, retry, notice, busy } = useSectionMessages()
const { copy: options, dirty, sync } = useEditorCopy(ctx, (s): VoteOptionInput[] => s.options.map((x) => ({ ...x })))

const add = () => options.value.push({ id: null, name: '', points: 1, count: 1 })

async function save() {
  if (busy.value) return
  await run(() => api.put(`${base.value}/options`, { options: options.value }), 'Stimmoptionen gespeichert.', () => sync(true))
}
</script>

<template>
  <section v-if="stage" class="card">
    <h2>
      Stimmoptionen <span class="muted">({{ stage.options.length }})</span>
    </h2>
    <p class="muted">
      Jede abstimmende Person kann jede Stimmoption an bis zu „Teams“ Teams vergeben; ein Team bekommt von jeder Person
      höchstens eine Stimmoption.
      <template v-if="editable && stage.structureLocked">
        Es wird schon abgestimmt: Namen können sich noch ändern, Punkte, Anzahlen und die Stimmoptionen selbst nicht mehr.
      </template>
    </p>
    <div class="vote-options">
      <div class="vote-option head" aria-hidden="true">
        <span>Name</span><span>Punkte</span><span>Teams</span><span></span>
      </div>
      <div v-for="(o, i) in options" :key="o.id ?? `new-${i}`" class="vote-option">
        <input v-if="editable" v-model="o.name" placeholder="Name (z. B. Favorit)" maxlength="50" aria-label="Name" />
        <strong v-else>{{ o.name }}</strong>
        <input v-if="structureEditable" v-model.number="o.points" type="number" min="1" max="100" step="1" aria-label="Punkte" />
        <span v-else class="value">{{ o.points }}</span>
        <input
          v-if="structureEditable"
          v-model.number="o.count"
          type="number"
          min="1"
          max="100"
          step="1"
          aria-label="Teams pro abstimmender Person"
        />
        <span v-else class="value">{{ o.count }}</span>
        <span v-if="structureEditable" class="row-actions">
          <button type="button" title="Nach oben" :disabled="i === 0" @click="move(options, i, -1)">↑</button>
          <button type="button" title="Nach unten" :disabled="i === options.length - 1" @click="move(options, i, 1)">↓</button>
          <button type="button" title="Entfernen" :disabled="options.length < 2" @click="options.splice(i, 1)">✕</button>
        </span>
        <span v-else></span>
      </div>
    </div>
    <div v-if="editable" class="row">
      <button v-if="structureEditable && options.length < 10" type="button" @click="add">+ Stimmoption hinzufügen</button>
      <button type="button" class="primary" :disabled="!dirty || busy" @click="save">Stimmoptionen speichern</button>
    </div>
    <SectionMessages :error="error" :retry="retry" :notice="notice" />
  </section>
</template>

<style scoped>
/* One set of columns for the header and all rows (subgrid), so the labels stay above their inputs whatever the
   last column (the row buttons, empty in the header) needs. */
.vote-options {
  display: grid;
  grid-template-columns: minmax(8rem, 1fr) 6rem 6rem auto;
  gap: 0.4rem 0.5rem;
  margin-bottom: 0.75rem;
}
.vote-option {
  grid-column: 1 / -1;
  display: grid;
  grid-template-columns: subgrid;
  align-items: center;
}
.vote-option.head {
  font-size: 0.85rem;
  color: var(--muted);
}
</style>
