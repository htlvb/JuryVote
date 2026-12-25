<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { fmt } from '../../../format'
import EntityIcon from '../../../components/EntityIcon.vue'
import NameTag from '../../../components/NameTag.vue'
import { useStage } from './context'

/** One team's scores per jury member and criterion, with the averages. */
const { results, stage } = useStage()

const teamId = ref<number | null>(null)
watch(
  stage,
  (s) => {
    if (s && (teamId.value == null || !s.teams.some((t) => t.id === teamId.value))) teamId.value = s.teams[0]?.id ?? null
  },
  { immediate: true },
)

const score = (jurorId: number, criterionId: number) =>
  results.value?.votes.find((v) => v.jurorId === jurorId && v.teamId === teamId.value && v.criterionId === criterionId)?.score
const teamScore = computed(() => results.value?.ranking.find((r) => r.teamId === teamId.value))
const average = (criterionId: number) => teamScore.value?.criteria.find((c) => c.criterionId === criterionId)?.average
</script>

<template>
  <section v-if="stage && stage.teams.length && stage.jurors.length" class="card">
    <div class="row">
      <h2>Details</h2>
      <EntityIcon kind="team" class="select-icon" />
      <select v-model="teamId" aria-label="Team">
        <option v-for="t in stage.teams" :key="t.id" :value="t.id">{{ t.title }}</option>
      </select>
    </div>
    <div class="scroll">
      <table>
        <thead>
          <tr>
            <th aria-label="Jury"></th>
            <th v-for="c in stage.criteria" :key="c.id" class="num">
              {{ c.name }}
              <span class="muted">({{ c.minScore }}–{{ c.maxScore }})</span>
            </th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="j in stage.jurors" :key="j.id">
            <td><NameTag kind="juror" :name="j.name" /></td>
            <td v-for="c in stage.criteria" :key="c.id" class="num" :class="{ missing: score(j.id, c.id) === undefined }">
              {{ score(j.id, c.id) ?? '–' }}
            </td>
          </tr>
        </tbody>
        <tfoot>
          <tr>
            <th>Durchschnitt</th>
            <th v-for="c in stage.criteria" :key="c.id" class="num">{{ fmt(average(c.id)) }}</th>
          </tr>
        </tfoot>
      </table>
    </div>
  </section>
</template>

<style scoped>
.row .select-icon {
  margin-right: -0.5rem;
}
.row select {
  width: auto;
}
</style>
