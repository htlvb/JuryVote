<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { api, ApiError, errorMessage } from '../api'
import logo from '../assets/logo.svg'
import ErrorBar from '../components/ErrorBar.vue'

/**
 * /i/<token>: the device scanned the QR code on a stage page. Joining sets the device's cookie and goes straight to
 * its screen: the ballot for a juror, the issuing screen on a public stage. replace() keeps this page out of the
 * history, so "back" can't open it again.
 */
const props = defineProps<{ token: string }>()
const router = useRouter()
const error = ref('')
/** The link is used up, expired or the stage has closed: trying again won't help. */
const final = ref(false)

/** A retry keeps the error shown until it is answered. */
async function join() {
  try {
    const { role, stageId } = await api.post<{ role: 'juror' | 'issuer'; stageId: number }>('/api/join', {
      token: props.token,
    })
    await router.replace(role === 'juror' ? '/jury' : `/issue/${stageId}`)
  } catch (e) {
    error.value = errorMessage(e)
    final.value = e instanceof ApiError && (e.status === 400 || e.status === 404 || e.status === 409)
  }
}
onMounted(join)
</script>

<template>
  <div class="join">
    <header class="bar">
      <img :src="logo" alt="" class="logo" />
      <h1>JuryVote</h1>
    </header>
    <main class="content">
      <template v-if="error">
        <ErrorBar :message="error" :retry="final ? null : join" />
        <p class="muted">Bitte einen neuen QR-Code zeigen lassen und scannen.</p>
      </template>
      <p v-else class="muted">Gerät wird verbunden …</p>
    </main>
  </div>
</template>

<style scoped>
.join {
  min-height: 100vh;
  display: flex;
  flex-direction: column;
}
.bar {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.75rem 1rem;
  padding-top: calc(0.75rem + env(safe-area-inset-top));
  background: var(--header);
  color: var(--header-text);
}
.bar h1 {
  margin: 0;
  font-size: 1.2rem;
}
.logo {
  height: 28px;
}
.content {
  flex: 1;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 0.75rem;
  padding: 1.5rem;
  text-align: center;
}
</style>
