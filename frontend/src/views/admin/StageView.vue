<script setup lang="ts">
import { onMounted, ref, toRef, watch } from 'vue'
import ErrorBar from '../../components/ErrorBar.vue'
import LoadingBar from '../../components/LoadingBar.vue'
import { createStageContext, provideStage } from './stage/context'
import JuryStage from './stage/JuryStage.vue'
import PublicStage from './stage/PublicStage.vue'
import './stage/stage.css'

/**
 * The stage page. Loads the stage and shows the component for its kind (fixed when the stage was created); both are
 * built from the shared sections in ./stage.
 */
const props = defineProps<{ id: string }>()

const ctx = createStageContext(toRef(props, 'id'))
provideStage(ctx)
const { results, stage, error, retry, notice } = ctx
const loading = ref(false)

/** The first load: until it succeeds, its failure is the page's error, with a retry. */
async function firstLoad() {
  loading.value = true
  try {
    await ctx.load()
  } catch {
    /* shown as the page's error */
  } finally {
    loading.value = false
  }
}

onMounted(firstLoad)
// The view is reused when navigating from one stage to another (prev/next, after closing): start over.
watch(
  () => props.id,
  () => {
    results.value = null
    notice.value = ''
    error.value = ''
    retry.value = null
    void firstLoad()
  },
)
</script>

<template>
  <div class="stage-page">
    <template v-if="!results">
      <ErrorBar v-if="error" :message="`Die Phase konnte nicht geladen werden: ${error}`" :retry="firstLoad" :busy="loading" />
      <LoadingBar v-else label="Phase wird geladen …" show-label />
    </template>
    <!-- Keyed by stage: editors start over on another stage. -->
    <template v-if="stage">
      <PublicStage v-if="stage.kind === 'public'" :key="`public-${stage.id}`" />
      <JuryStage v-else :key="`jury-${stage.id}`" />
    </template>
  </div>
</template>
