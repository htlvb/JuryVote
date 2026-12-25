<script setup lang="ts">
import { fmt } from '../../../format'
import type { Results } from '../../../types'
import { csvNumber, useStage } from './context'
import StageHeader from './StageHeader.vue'
import StageSettings from './StageSettings.vue'
import PitchingCard from './PitchingCard.vue'
import StatCard from './StatCard.vue'
import RankingTable from './RankingTable.vue'
import IssuerDevicesCard from './IssuerDevicesCard.vue'
import StageTeams from './StageTeams.vue'
import VoteOptionsEditor from './VoteOptionsEditor.vue'

/** A public voting stage: visitors give vote options (worth points) to teams, with codes from issuer devices. */
const { results, stage, editable, isCurrent, downloadCsv } = useStage()

const optionCount = (t: Results['ranking'][number], optionId: number) =>
  t.options.find((o) => o.optionId === optionId)?.count ?? 0

function exportCsv() {
  const r = results.value
  if (!r) return
  const s = r.stage
  downloadCsv([
    ['Rang', 'Team', 'Untertitel', 'Punkte', 'Prozent des besten Teams', ...s.options.map((o) => `${o.name} (${o.points} P.)`), 'Abstimmende'],
    ...r.ranking.map((t) => [
      t.rank,
      t.title,
      t.subtitle,
      t.total,
      csvNumber(t.percent, 1),
      ...s.options.map((o) => optionCount(t, o.id)),
      t.jurorsVoted,
    ]),
  ])
}
</script>

<template>
  <template v-if="results && stage">
    <StageHeader
      planned-note="Diese Phase beginnt, wenn die vorherige abgeschlossen ist. Ihre Teams sind die, die weiterkommen; die Stimmoptionen kannst du schon vorbereiten."
      @export="exportCsv"
    >
      <template #actions>
        <RouterLink v-if="isCurrent" class="button" :to="`/issue/${stage.id}`">Codes ausgeben</RouterLink>
      </template>
    </StageHeader>
    <StageSettings v-if="editable" activity="abgestimmt" show-public-results />
    <PitchingCard hint="Die Handys der Abstimmenden heben das markierte Team hervor und scrollen hin." />

    <div class="stats">
      <StatCard label="Abstimmende" :value="stage.voterCount" />
      <StatCard icon="team" label="Teams" :value="stage.teams.length" />
      <StatCard label="Haben abgestimmt" :value="results.votersVoted" />
      <StatCard label="Bestes Team" :value="`${fmt(results.maxTotal)} P.`" />
    </div>

    <RankingTable>
      <template #columns>
        <th v-for="o in stage.options" :key="o.id" class="num" :title="`${o.name}: ${o.points} Punkte`">
          {{ o.name }} <span class="muted">{{ o.points }} P.</span>
        </th>
        <th class="num">Abstimmende</th>
      </template>
      <template #cells="{ row }">
        <td v-for="o in stage.options" :key="o.id" class="num">{{ optionCount(row, o.id) }}</td>
        <td class="num">{{ row.jurorsVoted }}</td>
      </template>
      <template #explanation>
        Punkte = Σ Punkte der Stimmoptionen, die das Team bekommen hat; % = Anteil an den Punkten des besten Teams.
      </template>
    </RankingTable>

    <IssuerDevicesCard />
    <StageTeams activity="abgestimmt" />
    <VoteOptionsEditor />
  </template>
</template>
