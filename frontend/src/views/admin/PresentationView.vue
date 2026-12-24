<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { api, errorMessage } from '../../api'
import { fmt, fmtPercent } from '../../format'
import type { Presentation } from '../../types'
import logo from '../../assets/logo.svg'

const props = defineProps<{ id: string }>()

const presentation = ref<Presentation | null>(null)
const error = ref('')
/** -1 = title slide, then one slide per team from last rank to first. */
const index = ref(-1)
const showScore = ref(false)

const slide = computed(() => (index.value >= 0 ? presentation.value?.slides[index.value] : undefined))
const lastIndex = computed(() => (presentation.value?.slides.length ?? 0) - 1)
const caption = computed(() => {
  const p = presentation.value
  if (!p) return ''
  return p.stageCount > 1 ? `${p.contestName} · ${p.stageName}` : p.contestName
})

function ordinal(n: number) {
  const s = ['th', 'st', 'nd', 'rd']
  const v = n % 100
  return `${n}${s[(v - 20) % 10] ?? s[v] ?? s[0]}`
}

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
  else if (e.key === 's' || e.key === 'S') showScore.value = !showScore.value
  else if (e.key === 'f' || e.key === 'F') toggleFullscreen()
  else return
  e.preventDefault()
}

onMounted(async () => {
  window.addEventListener('keydown', onKey)
  try {
    presentation.value = await api.get<Presentation>(`/api/admin/stages/${props.id}/presentation`)
  } catch (e) {
    error.value = errorMessage(e)
  }
})
onBeforeUnmount(() => window.removeEventListener('keydown', onKey))
</script>

<template>
  <div class="presentation" @click.self="next">
    <div v-if="error" class="slide">
      <p class="error">{{ error }}</p>
      <RouterLink :to="`/admin/stages/${id}`">Back to stage</RouterLink>
    </div>

    <template v-else-if="presentation">
      <!-- Always rendered (only hidden on the title slide) so the slides don't jump when it appears. -->
      <header class="top" :class="{ hidden: !slide }" :aria-hidden="!slide">
        <img :src="logo" alt="" class="top-logo" />
        <p class="caption">{{ caption }}</p>
      </header>

      <Transition name="fade" mode="out-in">
        <div v-if="!slide" key="title" class="slide" @click="next">
          <img :src="logo" alt="" class="title-logo" />
          <p class="eyebrow">{{ presentation.stageCount > 1 ? `Results · ${presentation.stageName}` : 'Results' }}</p>
          <h1 class="contest">{{ presentation.contestName }}</h1>
          <p class="hint">Click or press → to start</p>
        </div>

        <div v-else :key="index" class="slide" :class="{ winner: slide.rank === 1 }" @click="next">
          <p class="rank">{{ ordinal(slide.rank) }} place</p>
          <h1 class="title">{{ slide.title }}</h1>
          <p v-if="slide.subtitle" class="subtitle">{{ slide.subtitle }}</p>
          <p v-if="showScore" class="score">
            {{ fmt(slide.total) }} <span>/ {{ fmt(presentation.maxTotal) }} points · {{ fmtPercent(slide.percent) }}</span>
          </p>
        </div>
      </Transition>

      <div class="toolbar" @click.stop>
        <RouterLink :to="`/admin/stages/${id}`">Exit</RouterLink>
        <button type="button" :disabled="index < 0" @click="previous">‹</button>
        <span>{{ index < 0 ? 'Title' : `${index + 1} / ${presentation.slides.length}` }}</span>
        <button type="button" :disabled="index >= lastIndex" @click="next">›</button>
        <label><input v-model="showScore" type="checkbox" /> Show score (S)</label>
        <button type="button" @click="toggleFullscreen">Fullscreen (F)</button>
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
.score span {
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
  display: flex;
  gap: 0.75rem;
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
.toolbar a,
.toolbar label {
  color: inherit;
}
.toolbar button {
  background: transparent;
  color: inherit;
  border: 1px solid rgba(255, 255, 255, 0.3);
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
