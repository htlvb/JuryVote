<script setup lang="ts">
import { ref, watch } from 'vue'
import JoinLinkPanel from '../../../components/JoinLinkPanel.vue'
import { useStage } from './context'

/** Connects phones or tablets that show access codes to visitors: a one-time QR code per device. */
const { stage, isCurrent } = useStage()
const connecting = ref(false)
watch(isCurrent, (current) => {
  if (!current) connecting.value = false
})
</script>

<template>
  <section v-if="stage && isCurrent" class="card">
    <h2>Geräte für die Codeausgabe</h2>
    <p class="muted">Ein Gerät, das diesen QR-Code scannt, kann Codes für Besucher ausgeben.</p>
    <!-- v-if: the link exists only while shown; hiding the QR code invalidates it. -->
    <JoinLinkPanel
      v-if="connecting"
      :stage-id="stage.id"
      joined-notice="Gerät verbunden. Der neue QR-Code verbindet das nächste."
      show-count
      class="issuer-panel"
    />
    <button type="button" :class="{ primary: !connecting }" @click="connecting = !connecting">
      {{ connecting ? 'QR-Code ausblenden' : '+ Gerät verbinden' }}
    </button>
  </section>
</template>

<style scoped>
.issuer-panel {
  margin: 0.5rem 0 1rem;
}
</style>
