<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api, ApiError, errorMessage } from '../../api'
import logo from '../../assets/logo.svg'

const name = ref<string | null>(null)
const error = ref('')
const forbidden = ref(false)

onMounted(async () => {
  try {
    const me = await api.get<{ name: string }>('/api/admin/me')
    name.value = me.name
  } catch (e) {
    if (e instanceof ApiError && e.status === 403) forbidden.value = true
    else error.value = errorMessage(e)
  }
})
</script>

<template>
  <div class="admin">
    <header class="topbar">
      <RouterLink to="/admin" class="brand">
        <img :src="logo" alt="" class="logo" />
        <span>JuryVote <span class="muted">Verwaltung</span></span>
      </RouterLink>
      <nav>
        <RouterLink to="/admin">Wettbewerbe</RouterLink>
      </nav>
      <span v-if="name" class="user">
        <span class="muted">{{ name }}</span>
        <a href="/auth/logout">Abmelden</a>
      </span>
    </header>

    <main class="content">
      <div v-if="forbidden" class="card">
        <h1>Kein Zugriff</h1>
        <p>Deinem Konto fehlt die Rolle <code>juryvote-admin</code>.</p>
        <a href="/auth/logout">Abmelden</a>
      </div>
      <p v-else-if="error" class="error">{{ error }}</p>
      <RouterView v-else-if="name" />
      <p v-else class="muted">Wird geladen …</p>
    </main>
  </div>
</template>

<style scoped>
.topbar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.5rem 1.25rem;
  padding: 0.7rem 1.25rem;
  background: var(--header);
  color: var(--header-text);
}
.topbar a {
  color: inherit;
  text-decoration: none;
}
/* Same small caps as the headings */
.brand,
nav a {
  font-variant-caps: small-caps;
  letter-spacing: 0.02em;
}
.brand {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  font-weight: 700;
  font-size: 1.1rem;
}
.brand .muted {
  color: inherit;
  opacity: 0.65;
  font-weight: 400;
}
nav {
  display: flex;
  gap: 1rem;
}
nav a {
  opacity: 0.8;
}
nav a.router-link-exact-active {
  opacity: 1;
  text-decoration: underline;
  text-decoration-color: currentColor;
  text-underline-offset: 4px;
}
.user {
  margin-left: auto;
  display: flex;
  gap: 0.75rem;
  font-size: 0.9rem;
}
.user .muted {
  color: inherit;
  opacity: 0.7;
}
.content {
  max-width: 72rem;
  margin: 0 auto;
  padding: 1.25rem;
}
</style>
