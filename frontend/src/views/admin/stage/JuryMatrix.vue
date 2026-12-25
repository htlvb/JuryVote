<script setup lang="ts">
import { fmt } from '../../../format'
import EntityIcon from '../../../components/EntityIcon.vue'
import NameTag from '../../../components/NameTag.vue'
import { useStage } from './context'

/** Weighted sum per jury member and team, with missing scores. */
const { results, stage } = useStage()

const cell = (jurorId: number, teamId: number) => results.value?.cells.find((c) => c.jurorId === jurorId && c.teamId === teamId)
/** "1 fehlt", "2 fehlen" */
const missingText = (n: number) => `${n} ${n === 1 ? 'fehlt' : 'fehlen'}`
</script>

<template>
  <section v-if="stage" class="card">
    <h2>Bewertungen pro Jurymitglied</h2>
    <p v-if="!stage.jurors.length" class="muted">Noch keine Jurymitglieder.</p>
    <div v-else class="scroll">
      <table>
        <thead>
          <tr>
            <th class="corner">
              <div class="axes">
                <span><EntityIcon kind="juror" /> Jury ↓</span>
                <span><EntityIcon kind="team" /> Team →</span>
              </div>
            </th>
            <th v-for="t in stage.teams" :key="t.id" class="num team-col">
              <NameTag kind="team" :name="t.title" />
            </th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="j in stage.jurors" :key="j.id">
            <td><NameTag kind="juror" :name="j.name" /></td>
            <td
              v-for="t in stage.teams"
              :key="t.id"
              class="num"
              :class="{ missing: (cell(j.id, t.id)?.missing ?? 0) > 0 }"
              :title="missingText(cell(j.id, t.id)?.missing ?? 0)"
            >
              {{ cell(j.id, t.id)?.scored ? fmt(cell(j.id, t.id)?.weightedSum) : '–' }}
              <span v-if="(cell(j.id, t.id)?.missing ?? 0) > 0" class="small">({{ missingText(cell(j.id, t.id)?.missing ?? 0) }})</span>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  </section>
</template>

<style scoped>
/* Which axis is which */
.corner {
  vertical-align: bottom;
}
.corner .axes {
  display: flex;
  justify-content: space-between;
  gap: 1.5rem;
  font-weight: 400;
  color: var(--muted);
  white-space: nowrap;
}
.team-col {
  background: var(--accent-soft);
  vertical-align: bottom;
}
</style>
