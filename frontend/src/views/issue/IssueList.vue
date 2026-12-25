<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api, ApiError, errorMessage } from '../../api'
import { fmtDate } from '../../format'
import type { IssueStage } from '../../types'
import logo from '../../assets/logo.svg'

const stages = ref<IssueStage[] | null>(null)
const error = ref('')
const forbidden = ref(false)

async function load() {
  error.value = ''
  try {
    stages.value = await api.get<IssueStage[]>('/api/issue/stages')
  } catch (e) {
    if (e instanceof ApiError && e.status === 403) forbidden.value = true
    else error.value = errorMessage(e)
  }
}
onMounted(load)
</script>

<template>
  <div class="issue-list">
    <header class="topbar">
      <span class="brand"><img :src="logo" alt="" class="logo" /> JuryVote <span class="muted">Codes</span></span>
      <a href="/auth/logout">Sign out</a>
    </header>
    <main class="content">
      <div v-if="forbidden" class="card">
        <h1>No access</h1>
        <p>Your account doesn't have the <code>juryvote-publicvotingaccesscodeissuer</code> role.</p>
      </div>
      <p v-else-if="error" class="error">{{ error }}</p>
      <template v-else-if="stages">
        <div class="head">
          <h1>Issue voting codes</h1>
          <button type="button" @click="load">Refresh</button>
        </div>
        <p v-if="!stages.length" class="muted">No public voting is open right now.</p>
        <ul v-else class="stages">
          <li v-for="s in stages" :key="s.stageId" class="card">
            <div>
              <strong>{{ s.contestName }}</strong>
              <div class="muted">
                {{ s.stageName }}<template v-if="s.closesAt"> · closes {{ fmtDate(s.closesAt) }}</template>
              </div>
            </div>
            <RouterLink class="button primary" :to="`/issue/${s.stageId}`">Issue codes</RouterLink>
          </li>
        </ul>
      </template>
      <p v-else class="muted">Loading…</p>
    </main>
  </div>
</template>

<style scoped>
.topbar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 0.7rem 1.25rem;
  background: var(--header);
  color: var(--header-text);
}
.topbar a,
.topbar .muted {
  color: inherit;
}
.topbar .muted {
  opacity: 0.75;
}
.brand {
  display: flex;
  align-items: center;
  gap: 0.6rem;
  font-weight: 700;
  font-variant-caps: small-caps;
}
.content {
  max-width: 48rem;
  margin: 0 auto;
  padding: 1.25rem;
}
.head {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 1rem;
}
.stages {
  list-style: none;
  padding: 0;
  display: grid;
  gap: 0.75rem;
}
.stages li {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 1rem;
  flex-wrap: wrap;
}
</style>
