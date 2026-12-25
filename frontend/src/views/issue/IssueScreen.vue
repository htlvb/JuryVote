<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { api, ApiError, errorMessage } from '../../api'
import type { IssueScreen, IssueStage } from '../../types'
import PollTimer from '../../components/PollTimer.vue'
import QrCode from '../../components/QrCode.vue'

/**
 * Fills the screen with 1, 2 or 4 QR codes. Each tile is a slot with its own single-use code; when a visitor
 * redeems it, only that tile changes. Polls every 2 s (no indicator: below 5 s).
 */
const props = defineProps<{ id: string }>()

const LAYOUTS = [1, 2, 4] as const
type Layout = (typeof LAYOUTS)[number]

const stage = ref<IssueStage | null>(null)
const screen = ref<IssueScreen | null>(null)
const error = ref('')
const closed = ref(false)
const viewport = ref({ w: window.innerWidth, h: window.innerHeight })

const layoutKey = 'juryvote.issueLayout'
const isLayout = (n: number): n is Layout => (LAYOUTS as readonly number[]).includes(n)
// ?tiles=4 presets the layout (e.g. a bookmark per device); otherwise the last one used on this device.
const fromUrl = Number(new URLSearchParams(location.search).get('tiles'))
const stored = Number(localStorage.getItem(layoutKey))
const layout = ref<Layout>(isLayout(fromUrl) ? fromUrl : isLayout(stored) ? stored : 1)

/** One random id per browser tab and stage: a reload keeps the tiles' codes, another tab gets its own. */
function screenId() {
  const key = `juryvote.issueScreen.${props.id}`
  let id = sessionStorage.getItem(key)
  if (!id) {
    const bytes = crypto.getRandomValues(new Uint8Array(12))
    id = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('')
    sessionStorage.setItem(key, id)
  }
  return id
}

/** Columns × rows for the layout, oriented like the screen. */
const grid = computed(() => {
  const landscape = viewport.value.w >= viewport.value.h
  const [a, b] = ({ 1: [1, 1], 2: [2, 1], 4: [2, 2] } as const)[layout.value]
  return landscape ? { cols: a, rows: b } : { cols: b, rows: a }
})

/**
 * Code size: 60 % of the tile's shorter side, so neighbouring codes are at least ~2/3 of a code's width apart and a
 * phone camera only picks up the intended one.
 */
const codeSize = computed(() => {
  const toolbar = 56
  const w = viewport.value.w / grid.value.cols
  const h = (viewport.value.h - toolbar) / grid.value.rows
  return Math.floor(Math.min(w, h) * 0.6)
})

const voteUrl = (code: string) => `${location.origin}/v/${code}`

async function poll() {
  if (closed.value) return
  try {
    const result = await api.put<IssueScreen>(`/api/issue/stages/${props.id}/screens/${screenId()}`, {
      slots: layout.value,
    })
    screen.value = result
    error.value = ''
  } catch (e) {
    if (e instanceof ApiError && e.status === 409) {
      closed.value = true
      error.value = e.message
    } else {
      // Keep showing the last codes; a lost poll is retried in 2 s.
      error.value = errorMessage(e)
    }
  }
}

function setLayout(n: Layout) {
  layout.value = n
  localStorage.setItem(layoutKey, String(n))
}
watch(layout, () => void poll())

function toggleFullscreen() {
  if (document.fullscreenElement) void document.exitFullscreen()
  else void document.documentElement.requestFullscreen?.()
}

function onResize() {
  viewport.value = { w: window.innerWidth, h: window.innerHeight }
}

onMounted(async () => {
  window.addEventListener('resize', onResize)
  try {
    stage.value = await api.get<IssueStage>(`/api/issue/stages/${props.id}`)
  } catch (e) {
    error.value = errorMessage(e)
  }
})
onBeforeUnmount(() => {
  window.removeEventListener('resize', onResize)
})
</script>

<template>
  <div class="issue">
    <header class="toolbar">
      <RouterLink to="/issue" class="exit">‹ Zurück</RouterLink>
      <span class="title">
        <template v-if="stage">{{ stage.contestName }} · {{ stage.stageName }}</template>
      </span>
      <span v-if="screen" class="count">{{ screen.issued }} {{ screen.issued === 1 ? 'Code' : 'Codes' }} ausgegeben</span>
      <span class="layouts" role="group" aria-label="Codes am Bildschirm">
        <button
          v-for="n in LAYOUTS"
          :key="n"
          type="button"
          :class="{ active: layout === n }"
          :aria-pressed="layout === n"
          @click="setLayout(n)"
        >
          {{ n }}
        </button>
      </span>
      <button type="button" @click="toggleFullscreen">Vollbild</button>
      <PollTimer v-if="!closed" :interval-ms="2000" :action="poll" immediate />
    </header>

    <p v-if="error" class="message" :class="{ error: !closed }">{{ error }}</p>

    <main
      v-if="screen && !closed"
      class="tiles"
      :style="{ gridTemplateColumns: `repeat(${grid.cols}, 1fr)`, gridTemplateRows: `repeat(${grid.rows}, 1fr)` }"
    >
      <div v-for="s in screen.slots" :key="s.slot" class="tile">
        <!-- The QR codes keep the screen on while shown. -->
        <QrCode :value="voteUrl(s.code)" :margin="0" :style="{ width: `${codeSize}px` }" />
      </div>
    </main>
  </div>
</template>

<style scoped>
/* Always light: QR codes need dark modules on a light background. */
.issue {
  position: fixed;
  inset: 0;
  display: flex;
  flex-direction: column;
  background: #fff;
  color: #121e30;
}
.toolbar {
  height: 56px;
  flex: none;
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0 1rem;
  background: #183f7c;
  color: #fff;
  overflow-x: auto;
}
.toolbar a {
  color: inherit;
}
.toolbar button {
  padding: 0.25rem 0.7rem;
  background: transparent;
  color: #fff;
  border-color: rgba(255, 255, 255, 0.6);
}
.toolbar button:hover:not(:disabled) {
  background: rgba(255, 255, 255, 0.15);
}
.title {
  flex: 1;
  font-weight: 600;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.count {
  white-space: nowrap;
  opacity: 0.85;
}
.layouts {
  display: inline-flex;
  gap: 0.25rem;
}
.layouts button.active,
.layouts button.active:hover {
  background: #fff;
  color: #183f7c;
  font-weight: 700;
}
.message {
  margin: 1rem;
  text-align: center;
  font-size: 1.2rem;
}
.tiles {
  flex: 1;
  display: grid;
  min-height: 0;
}
.tile {
  display: flex;
  align-items: center;
  justify-content: center;
  min-height: 0;
}
</style>
