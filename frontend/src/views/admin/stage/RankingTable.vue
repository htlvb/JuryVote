<script setup lang="ts">
import { fmt, fmtPercent } from '../../../format'
import type { Results } from '../../../types'
import EntityIcon from '../../../components/EntityIcon.vue'
import NameTag from '../../../components/NameTag.vue'
import { useStage } from './context'

/**
 * The ranking: rank, team, overall (if earlier stages count), points, %, the kind's own columns (slots "columns"
 * and "cells") and whether the team advances. Slot "explanation": how the kind's points come about.
 */
defineSlots<{
  columns(): unknown
  cells(props: { row: Results['ranking'][number] }): unknown
  explanation(): unknown
}>()

const { results, stage, isCombined, stageName, ruleText } = useStage()
</script>

<template>
  <section v-if="results && stage" class="card">
    <h2>Rangliste</h2>
    <div class="scroll">
      <table class="ranking">
        <thead>
          <tr>
            <th class="num">#</th>
            <th><EntityIcon kind="team" /> Team</th>
            <th v-if="isCombined" class="num" title="Wert für die Rangliste: gewichtete Ergebnisse der gezählten Phasen">
              Gesamt
            </th>
            <th class="num">Punkte</th>
            <th class="num">%</th>
            <slot name="columns" />
            <th v-if="!stage.isLast" class="next">
              {{ stage.status === 'closed' ? 'Weitergekommen' : 'Kommt weiter' }}
            </th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="t in results.ranking" :key="t.teamId" :class="{ out: t.advances === false }">
            <td class="num rank">{{ t.rank }}</td>
            <td>
              <div class="team-cell">
                <NameTag kind="team" :name="t.title" />
                <div v-if="t.subtitle" class="muted small subtitle">{{ t.subtitle }}</div>
              </div>
            </td>
            <td
              v-if="isCombined"
              class="num"
              :title="t.parts.map((p) => `${stageName(p.stageId)}: ${fmtPercent(p.percent)}`).join(' · ')"
            >
              <strong>{{ fmtPercent(t.rankingPercent) }}</strong>
            </td>
            <td class="num">
              <strong v-if="!isCombined">{{ fmt(t.total) }}</strong><template v-else>{{ fmt(t.total) }}</template>
            </td>
            <td class="num">{{ fmtPercent(t.percent) }}</td>
            <slot name="cells" :row="t" />
            <td v-if="!stage.isLast" class="next">
              <span v-if="t.advances" class="badge open">✓ <template v-if="t.tied">gleichauf</template></span>
              <span v-else class="muted">–</span>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
    <p class="muted small">
      <slot name="explanation" />
      <template v-if="isCombined">
        Gesamt =
        {{
          stage.weights
            .filter((w) => w.weight > 0)
            .map((w) => `${fmt(w.weight)} % ${stageName(w.stageId, true)}`)
            .join(' + ')
        }}
        (Jury-Phasen in % ihres Maximums, Publikumsphasen in % ihres besten Teams); die Rangliste folgt „Gesamt“.
      </template>
      <template v-if="!stage.isLast && stage.status !== 'closed'">
        „Kommt weiter“ zeigt die Regel ({{ ruleText }}), als würde die Phase jetzt abgeschlossen; gleichauf an der Grenze
        kommen alle weiter.
      </template>
    </p>
  </section>
</template>

<style scoped>
/* Rather scroll horizontally than wrap team names over several lines. */
.team-cell {
  /* natural width up to 36rem: names only wrap beyond that, the table scrolls instead */
  width: max-content;
  min-width: 12rem;
  max-width: 36rem;
}
/* Slot content (the kind's columns) is styled here too: scoped styles apply to slotted cells via :slotted. */
.ranking td.num,
.ranking th.num,
.ranking :slotted(td.num),
.ranking :slotted(th.num) {
  white-space: nowrap;
}
.subtitle {
  padding-left: 1.4em; /* aligned with the team name, after the icon */
}
.rank {
  font-weight: 700;
  font-size: 1.1rem;
}
tr.out td,
tr.out :slotted(td) {
  color: var(--muted);
}
th.next,
td.next {
  text-align: center;
  white-space: nowrap;
}
</style>
