<script setup lang="ts">
import { onMounted, toRef, watch } from 'vue'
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
const { results, stage, error, notice } = ctx

onMounted(() => ctx.load().catch(() => {}))
// The view is reused when navigating from one stage to another (prev/next, after closing): start over.
watch(
  () => props.id,
  () => {
    results.value = null
    notice.value = ''
    error.value = ''
    ctx.load().catch(() => {})
  },
)
</script>

<template>
  <div class="stage-page">
    <p v-if="error && !results" class="error">{{ error }}</p>
    <!-- Keyed by stage: editors start over on another stage. -->
    <template v-if="stage">
      <PublicStage v-if="stage.kind === 'public'" :key="`public-${stage.id}`" />
      <JuryStage v-else :key="`jury-${stage.id}`" />
    </template>
  </div>
</template>
