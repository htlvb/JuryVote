<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { api } from '../../api'
import ErrorBar from '../../components/ErrorBar.vue'
import LoadingBar from '../../components/LoadingBar.vue'
import { useFailure } from '../../failure'
import { fmt, fmtPercent, fmtPoints, pointsWord } from '../../format'
import type { Presentation } from '../../types'
import logo from '../../assets/logo.svg'

const props = defineProps<{ id: string }>()

const presentation = ref<Presentation | null>(null)
const { message: error, attempt } = useFailure()
const load = () => attempt(async () => (presentation.value = await api.get<Presentation>(`/api/admin/stages/${props.id}/presentation`)), 'load')
/** -1 = title slide, then one slide per team from last rank to first. */
const index = ref(-1)
const showScore = ref(false)

/** single: one team per slide, from last to first · all: every team on one slide. */
const mode = ref<'single' | 'all'>('single')
/** Last stage: every team (final ranking). Earlier stages: the teams that advance. Last rank first. */
const shown = computed(() => {
  const p = presentation.value
  if (!p) return []
  return p.isLast ? p.slides : p.slides.filter((s) => s.advances)
})
/** "All" slide: final ranking best first; advancing teams alphabetically, so their order reveals nothing. */
const all = computed(() =>
  presentation.value?.isLast
    ? [...shown.value].reverse()
    : [...shown.value].sort((a, b) => a.title.localeCompare(b.title)),
)
const slide = computed(() => (mode.value === 'single' && index.value >= 0 ? shown.value[index.value] : undefined))
const onContent = computed(() => index.value >= 0)
const lastIndex = computed(() => (mode.value === 'all' ? 0 : shown.value.length - 1))

function setMode(m: 'single' | 'all') {
  mode.value = m
  index.value = Math.min(index.value, lastIndex.value)
}
const caption = computed(() => {
  const p = presentation.value
  if (!p) return ''
  return p.stageCount > 1 ? `${p.contestName} · ${p.stageName}` : p.contestName
})

function scoreText(t: { total: number; percent: number }) {
  const p = presentation.value
  if (!p) return ''
  return p.isCombined ? `${fmtPercent(t.percent)} gesamt` : fmtPoints(t.total)
}

/** "1. Platz" */
const place = (n: number) => `${n}. Platz`

const next = () => (index.value = Math.min(index.value + 1, lastIndex.value))
const previous = () => (index.value = Math.max(index.value - 1, -1))

function toggleFullscreen() {
  if (document.fullscreenElement) void document.exitFullscreen()
  else void document.documentElement.requestFullscreen()
}

function onKey(e: KeyboardEvent) {
  if (e.target instanceof HTMLInputElement) return
  if (['ArrowRight', 'ArrowDown', 'PageDown', ' ', 'Enter'].includes(e.key)) next()
  else if (['ArrowLeft', 'ArrowUp', 'PageUp', 'Backspace'].includes(e.key)) previous()
  else if (e.key === 'Home') index.value = -1
  // P = Punkte, V = Vollbild (S and F still work, from the English labels).
  else if ('pPsS'.includes(e.key) && e.key.length === 1) showScore.value = !showScore.value
  else if ('vVfF'.includes(e.key) && e.key.length === 1) toggleFullscreen()
  else if (e.key === 'a' || e.key === 'A') setMode(mode.value === 'all' ? 'single' : 'all')
  else return
  e.preventDefault()
}

onMounted(async () => {
  window.addEventListener('keydown', onKey)
  await load()
})
onBeforeUnmount(() => window.removeEventListener('keydown', onKey))
</script>

<template>
  <div class="presentation" @click.self="next">
    <div v-if="error" class="slide failed">
      <ErrorBar :message="`Die Präsentation konnte nicht geladen werden: ${error}`" :retry="load" />
      <RouterLink :to="`/admin/stages/${id}`">Zurück zur Phase</RouterLink>
    </div>
    <div v-else-if="!presentation" class="slide failed">
      <LoadingBar label="Präsentation wird geladen …" show-label />
    </div>

    <template v-else-if="presentation">
      <!-- Always rendered (only hidden on the title slide) so the slides don't jump when it appears. -->
      <header class="top" :class="{ hidden: !onContent }" :aria-hidden="!onContent">
        <img :src="logo" alt="" class="top-logo" />
        <p class="caption">{{ caption }}</p>
      </header>

      <Transition name="fade" mode="out-in">
        <div v-if="!onContent" key="title" class="slide" @click="next">
          <img :src="logo" alt="" class="title-logo" />
          <p class="eyebrow">
            <template v-if="presentation.isLast">{{ presentation.stageCount > 1 ? `Ergebnis · ${presentation.stageName}` : 'Ergebnis' }}</template>
            <template v-else>{{ presentation.stageName }} · Wer kommt weiter?</template>
          </p>
          <h1 class="contest">{{ presentation.contestName }}</h1>
          <p class="hint">Klicken oder → drücken, um zu starten</p>
        </div>

        <div v-else-if="mode === 'all'" key="all" class="slide all" @click.self="next">
          <p class="rank">{{ presentation.isLast ? 'Endergebnis' : `${all.length} Teams kommen weiter` }}</p>
          <ol class="all-list" :class="{ ranked: presentation.isLast }">
            <li v-for="t in all" :key="t.title + t.rank" :class="{ winner: presentation.isLast && t.rank === 1 }">
              <span v-if="presentation.isLast" class="all-rank">{{ t.rank }}</span>
              <span class="all-title">{{ t.title }}</span>
              <span v-if="t.subtitle" class="all-subtitle">{{ t.subtitle }}</span>
              <span v-if="showScore" class="all-score">{{ scoreText(t) }}</span>
            </li>
          </ol>
        </div>

        <div v-else-if="slide" :key="index" class="slide" :class="{ winner: presentation.isLast && slide.rank === 1 }" @click="next">
          <p class="rank">
            <template v-if="presentation.isLast">{{ place(slide.rank) }}</template>
            <template v-else>Weiter<template v-if="showScore"> · {{ place(slide.rank) }}</template></template>
          </p>
          <h1 class="title">{{ slide.title }}</h1>
          <p v-if="slide.subtitle" class="subtitle">{{ slide.subtitle }}</p>
          <p v-if="showScore" class="score">
            <!-- Each part stays on one line; only the percentage may move to the next line. -->
            <span v-if="presentation.isCombined" class="part">{{ fmtPercent(slide.percent) }} <span class="unit">gesamt</span></span>
            <span v-else-if="presentation.kind === 'public'" class="part">
              {{ fmt(slide.total) }} <span class="unit">{{ pointsWord(slide.total) }}</span>
            </span>
            <template v-else>
              <span class="part">
                {{ fmt(slide.total) }} <span class="unit">/ {{ fmt(presentation.maxTotal) }} {{ pointsWord(presentation.maxTotal) }}</span>
              </span>
              <span class="unit"> · </span><span class="part unit">{{ fmtPercent(slide.percent) }}</span>
            </template>
          </p>
        </div>
      </Transition>

      <div class="toolbar" @click.stop>
        <RouterLink :to="`/admin/stages/${id}`">Beenden</RouterLink>
        <button type="button" :disabled="index < 0" @click="previous">‹</button>
        <span class="counter">{{ index < 0 ? 'Titel' : mode === 'all' ? 'Alle' : `${index + 1} / ${shown.length}` }}</span>
        <button type="button" :disabled="index >= lastIndex" @click="next">›</button>
        <span class="modes" role="group" aria-label="Anzeige">
          <button type="button" :aria-pressed="mode === 'single'" :class="{ active: mode === 'single' }" @click="setMode('single')">
            Einzeln
          </button>
          <button type="button" :aria-pressed="mode === 'all'" :class="{ active: mode === 'all' }" @click="setMode('all')">
            Alle (A)
          </button>
        </span>
        <label><input v-model="showScore" type="checkbox" /> Punkte zeigen (P)</label>
        <button type="button" @click="toggleFullscreen">Vollbild (V)</button>
      </div>
    </template>
  </div>
</template>

<style scoped>
/* Text sizes are in rem (not vw) so browser zoom scales the slides. Content that grows beyond the
   screen scrolls instead of being cut off: the slide is centred with margin: auto, not align-items. */
.presentation {
  position: fixed;
  inset: 0;
  display: flex;
  flex-direction: column;
  overflow: auto;
  background: radial-gradient(ellipse at top, #2a5aa6, #183f7c 55%, #0c2142);
  color: #f4f6fb;
  user-select: none;
  cursor: pointer;
}
.slide {
  margin: auto;
  text-align: center;
  padding: 2rem 3rem 4rem;
  max-width: 100%;
  overflow-wrap: anywhere;
  hyphens: auto;
}
/* Messages on the slide: normal text size, left-aligned. */
.slide.failed {
  width: min(40rem, 100%);
  font-size: 1rem;
  text-align: start;
  hyphens: manual;
}
.slide.failed a {
  color: inherit;
}
.eyebrow,
.rank {
  text-transform: uppercase;
  letter-spacing: 0.3em;
  font-size: 1.75rem;
  opacity: 0.75;
  margin: 0 0 1rem;
}
.contest {
  font-size: 5rem;
  margin: 0;
}
.title {
  font-size: 7rem;
  line-height: 1.05;
  margin: 0;
}
.subtitle {
  font-size: 2.25rem;
  opacity: 0.8;
  margin: 1rem 0 0;
}
.score {
  font-size: 4.5rem;
  font-weight: 700;
  margin: 2.5rem 0 0;
  font-variant-numeric: tabular-nums;
}
.score .part {
  white-space: nowrap;
}
.score .unit {
  font-size: 0.4em;
  font-weight: 400;
  opacity: 0.75;
}
.winner .rank {
  color: #ffd166;
  opacity: 1;
}
.winner .title {
  color: #ffd166;
  text-shadow: 0 0 40px rgba(255, 209, 102, 0.35);
}
/* Logo left, contest name centred: the empty third column balances the logo. */
.top {
  flex: none;
  display: grid;
  grid-template-columns: 1fr minmax(0, auto) 1fr;
  align-items: center;
  gap: 1.5rem;
  padding: 1.5rem 2rem 0;
}
.top {
  transition:
    opacity 0.3s ease,
    visibility 0.3s;
}
.top.hidden {
  opacity: 0;
  visibility: hidden;
}
.top-logo {
  height: 3rem;
  width: auto;
  justify-self: start;
}
.title-logo {
  display: block;
  height: 8rem;
  width: auto;
  margin: 0 auto 3rem;
}
.caption {
  margin: 0;
  text-align: center;
  font-size: 1.75rem;
  font-weight: 600;
  letter-spacing: 0.05em;
  opacity: 0.6;
  pointer-events: none;
}
.hint {
  margin-top: 3rem;
  opacity: 0.5;
}
.toolbar {
  position: fixed;
  bottom: 0.75rem;
  left: 50%;
  transform: translateX(-50%);
  /* left: 50% alone would leave it only half the screen; as wide as its content, up to the screen width. */
  width: max-content;
  max-width: calc(100vw - 1.5rem);
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: 0.5rem 0.75rem;
  align-items: center;
  padding: 0.4rem 0.9rem;
  border-radius: 999px;
  background: rgba(0, 0, 0, 0.35);
  font-size: 0.85rem;
  opacity: 0.35;
  transition: opacity 0.2s;
  cursor: default;
}
.toolbar:hover {
  opacity: 1;
}
.toolbar .counter {
  white-space: nowrap;
  font-variant-numeric: tabular-nums;
}
.toolbar a,
.toolbar label {
  color: inherit;
  white-space: nowrap;
}
.toolbar button {
  white-space: nowrap;
  background: transparent;
  color: inherit;
  border: 1px solid rgba(255, 255, 255, 0.3);
}
.all {
  width: min(100%, 60rem);
}
.all-list {
  list-style: none;
  padding: 0;
  margin: 1.5rem 0 0;
  display: grid;
  gap: 0.9rem;
  text-align: left;
}
.all-list li {
  display: grid;
  grid-template-columns: auto 1fr auto;
  column-gap: 1.25rem;
  align-items: baseline;
}
.all-rank {
  grid-row: span 2;
  font-size: 2rem;
  font-weight: 700;
  opacity: 0.7;
  min-width: 2.5rem;
  text-align: right;
}
.all-list:not(.ranked) li {
  grid-template-columns: 1fr auto;
}
.all-title {
  font-size: 2.2rem;
  font-weight: 700;
  line-height: 1.15;
  overflow-wrap: anywhere;
}
.all-subtitle {
  grid-column: -3 / -2;
  font-size: 1.2rem;
  opacity: 0.75;
}
.all-score {
  grid-row: 1;
  grid-column: -2;
  font-size: 1.3rem;
  opacity: 0.85;
  white-space: nowrap;
}
.all-list li.winner .all-title,
.all-list li.winner .all-rank {
  color: #ffd166;
}
.modes {
  display: inline-flex;
  gap: 0.25rem;
}
.modes button.active {
  background: rgba(255, 255, 255, 0.25);
}
.fade-enter-active,
.fade-leave-active {
  transition:
    opacity 0.45s ease,
    transform 0.45s ease;
}
.fade-enter-from {
  opacity: 0;
  transform: translateY(1rem);
}
.fade-leave-to {
  opacity: 0;
}
</style>
