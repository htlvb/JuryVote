<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api, ApiError } from '../../api'
import { signOut } from '../../keycloak'
import logo from '../../assets/logo.svg'
import ErrorBar from '../../components/ErrorBar.vue'
import LoadingBar from '../../components/LoadingBar.vue'
import { useFailure } from '../../failure'

const name = ref<string | null>(null)
const forbidden = ref(false)
const { message: error, attempt } = useFailure()

/** Who is signed in. Signed out, the request goes to the sign-in page; without the admin role it shows "Kein Zugriff". */
const loadMe = () =>
  attempt(async () => {
    try {
      name.value = (await api.get<{ name: string }>('/api/admin/me')).name
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) forbidden.value = true
      else throw e
    }
  }, 'load')

onMounted(loadMe)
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
        <a href="#" @click.prevent="signOut">Abmelden</a>
      </span>
    </header>

    <main class="content">
      <div v-if="forbidden" class="card">
        <h1>Kein Zugriff</h1>
        <p>Diesem Konto fehlt die Rolle <code>contest-organizer</code>.</p>
        <a href="#" @click.prevent="signOut">Abmelden</a>
      </div>
      <ErrorBar v-else-if="error" :message="`Die Anmeldung konnte nicht geprüft werden: ${error}`" :retry="loadMe" />
      <RouterView v-else-if="name" />
      <LoadingBar v-else />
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
