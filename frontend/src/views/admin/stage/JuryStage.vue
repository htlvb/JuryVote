<script setup lang="ts">
import { fmt } from '../../../format'
import { csvNumber, useStage } from './context'
import StageHeader from './StageHeader.vue'
import StageSettings from './StageSettings.vue'
import PitchingCard from './PitchingCard.vue'
import StatCard from './StatCard.vue'
import RankingTable from './RankingTable.vue'
import JuryMatrix from './JuryMatrix.vue'
import JuryDetails from './JuryDetails.vue'
import JurorsCard from './JurorsCard.vue'
import StageTeams from './StageTeams.vue'
import CriteriaEditor from './CriteriaEditor.vue'

/** A jury stage: jury members score each team on weighted criteria. */
const { results, stage, scoring, downloadCsv } = useStage()

const score = (jurorId: number, teamId: number, criterionId: number) =>
  results.value?.votes.find((v) => v.jurorId === jurorId && v.teamId === teamId && v.criterionId === criterionId)?.score
const cell = (jurorId: number, teamId: number) => results.value?.cells.find((c) => c.jurorId === jurorId && c.teamId === teamId)

function exportCsv() {
  const r = results.value
  if (!r) return
  const s = r.stage
  downloadCsv([
    ['Rang', 'Team', 'Untertitel', 'Punkte', 'Prozent', ...s.criteria.map((x) => `Ø ${x.name} (×${csvNumber(x.weight, 2)})`)],
    ...r.ranking.map((t) => [
      t.rank,
      t.title,
      t.subtitle,
      csvNumber(t.total, 3),
      csvNumber(t.percent, 1),
      ...s.criteria.map((x) => csvNumber(t.criteria.find((a) => a.criterionId === x.id)?.average, 3)),
    ]),
    [],
    ['Jurymitglied', 'Team', ...s.criteria.map((x) => x.name), 'Gewichtete Summe'],
    ...s.jurors.flatMap((j) =>
      s.teams.map((t) => [
        j.name,
        t.title,
        ...s.criteria.map((x) => score(j.id, t.id, x.id) ?? ''),
        csvNumber(cell(j.id, t.id)?.weightedSum, 3),
      ]),
    ),
  ])
}
</script>

<template>
  <template v-if="results && stage">
    <StageHeader
      planned-note="Diese Phase beginnt, wenn die vorherige abgeschlossen ist. Ihre Teams sind die, die weiterkommen; die Kriterien können schon vorbereitet werden."
      @export="exportCsv"
    />
    <!-- First decision on an opened later stage: which teams compete (only until someone has bewertet). -->
    <StageTeams activity="bewertet" />
    <StageSettings activity="bewertet" />
    <!-- Until a juror has joined (planned, open) there is nothing to pitch to, score or rank. -->
    <template v-if="scoring">
      <PitchingCard hint="Die Geräte der Jury springen zum markierten Team." />

      <div class="stats">
        <StatCard icon="juror" label="Jurymitglieder" :value="stage.jurors.length" />
        <StatCard icon="team" label="Teams" :value="stage.teams.length" />
        <StatCard label="Fehlende Bewertungen" :value="results.missingVotes" :warn="results.missingVotes > 0" />
        <StatCard label="Max. Punkte" :value="fmt(results.maxTotal)" />
      </div>

      <RankingTable>
        <template #columns>
          <th v-for="c in stage.criteria" :key="c.id" class="num" :title="c.name">
            {{ c.name }} <span class="muted">×{{ fmt(c.weight) }}</span>
          </th>
          <th class="num">Jury vollständig</th>
        </template>
        <template #cells="{ row }">
          <td v-for="a in row.criteria" :key="a.criterionId" class="num">{{ fmt(a.average) }}</td>
          <td class="num" :class="{ missing: row.jurorsComplete < stage.jurors.length }">
            {{ row.jurorsComplete }} / {{ stage.jurors.length }}
          </td>
        </template>
        <template #explanation>
          Punkte = Σ Gewichtung × durchschnittliche Bewertung pro Kriterium (Durchschnitt über die Jurymitglieder, die es
          bewertet haben).
        </template>
      </RankingTable>

      <JuryMatrix />
      <JuryDetails />
    </template>
    <!-- Criteria first: jurors can only join once teams and criteria exist. -->
    <CriteriaEditor />
    <JurorsCard />
  </template>
</template>
