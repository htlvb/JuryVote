<script setup lang="ts">
import { ref, watch } from 'vue'
import { api } from '../../../api'
import { fmtDate } from '../../../format'
import EntityIcon from '../../../components/EntityIcon.vue'
import NameTag from '../../../components/NameTag.vue'
import JoinLinkPanel from '../../../components/JoinLinkPanel.vue'
import { useSectionMessages, useStage } from './context'
import SectionMessages from './SectionMessages.vue'

/**
 * The jury: jury members join by scanning a one-time QR code shown here, get a default name ("Jurymitglied 1") and
 * can be renamed and removed. Names are only shown here, not on their devices.
 */
const { stage, base, load, isCurrent } = useStage()
const { run, error, retry, notice, busy } = useSectionMessages()
const connecting = ref(false)
watch(isCurrent, (current) => {
  if (!current) connecting.value = false
})

// Name inputs: polling keeps what the admin is typing.
const names = ref<Record<number, string>>({})
watch(
  stage,
  (s) => {
    const next: Record<number, string> = {}
    for (const j of s?.jurors ?? []) next[j.id] = names.value[j.id] ?? j.name
    names.value = next
  },
  { immediate: true },
)

async function rename(jurorId: number) {
  if (busy.value) return
  await run(() => api.put(`${base.value}/jurors/${jurorId}/name`, { name: names.value[jurorId] }), 'Jurymitglied umbenannt.', () => {
    const j = stage.value?.jurors.find((x) => x.id === jurorId)
    if (j) names.value[jurorId] = j.name
  })
}

function remove(jurorId: number, jurorName: string) {
  if (!confirm(`${jurorName} entfernen? Die Bewertungen werden gelöscht und das Gerät wird gesperrt.`)) return
  void run(() => api.del(`${base.value}/jurors/${jurorId}`), 'Jurymitglied entfernt.')
}
</script>

<template>
  <section v-if="stage" class="card">
    <h2>
      <EntityIcon kind="juror" /> Jury
      <span class="muted">({{ stage.jurors.length }})</span>
    </h2>
    <p v-if="stage.status === 'planned'" class="muted">
      Jurymitglieder verbinden sich, sobald diese Phase beginnt: Dann zeigt „Jurymitglied verbinden“ hier einen QR-Code
      zum Scannen.
    </p>
    <p v-else-if="!stage.jurors.length && !connecting" class="muted">
      Noch keine Jurymitglieder.
      <template v-if="isCurrent">
        „Jurymitglied verbinden“ zeigt einen QR-Code, den ein Jurymitglied mit dem Handy scannt.
      </template>
    </p>
    <ul class="jurors">
      <li v-for="j in stage.jurors" :key="j.id" :class="{ editable: isCurrent }">
        <template v-if="isCurrent">
          <span class="name-input">
            <EntityIcon kind="juror" />
            <input v-model="names[j.id]" maxlength="100" :aria-label="`Name von ${j.name}`" />
          </span>
          <button type="button" :disabled="names[j.id] === j.name || busy" @click="rename(j.id)">Umbenennen</button>
          <button type="button" class="danger" :disabled="busy" @click="remove(j.id, j.name)">Entfernen</button>
        </template>
        <NameTag v-else kind="juror" :name="j.name" />
        <span class="muted small joined">beigetreten am {{ fmtDate(j.createdAt) }}</span>
      </li>
    </ul>
    <SectionMessages :error="error" :retry="retry" :notice="notice" />
    <!-- New jurors are appended to the list, so the QR code opens right below it. -->
    <!-- v-if: the link exists only while shown; hiding the QR code invalidates it. -->
    <div v-if="connecting && isCurrent" class="join-panel">
      <p class="muted small">Den QR-Code mit dem Gerät des Jurymitglieds scannen.</p>
      <JoinLinkPanel
        :stage-id="stage.id"
        joined-notice="Jurymitglied verbunden. Der neue QR-Code verbindet das nächste."
        @joined="load().catch(() => {})"
      />
    </div>
    <button v-if="isCurrent" type="button" class="add-juror" :class="{ primary: !connecting }" @click="connecting = !connecting">
      {{ connecting ? 'QR-Code ausblenden' : '+ Jurymitglied verbinden' }}
    </button>
  </section>
</template>

<style scoped>
.jurors {
  list-style: none;
  padding: 0;
  margin: 0;
  display: grid;
  gap: 0.4rem;
}
.jurors li {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.5rem;
}
.add-juror {
  margin-top: 0.75rem;
}
.join-panel {
  padding: 0.75rem;
  margin-top: 0.75rem;
  border: 1px solid var(--border);
  border-radius: var(--radius);
}
.join-panel > p {
  margin: 0 0 0.75rem;
}
.joined {
  white-space: nowrap;
}
/* Narrow screens: name input on its own line, buttons and "joined" below. */
.jurors li.editable .name-input {
  flex: 1 1 100%;
  display: flex;
  align-items: center;
  gap: 0.4rem;
  min-width: 0;
}
/* Wide screens: name input, Rename, Remove and "joined" in one row, aligned across jurors. */
@media (min-width: 40rem) {
  .jurors li.editable {
    display: grid;
    grid-template-columns: minmax(0, 22rem) auto auto 1fr;
  }
}
</style>
