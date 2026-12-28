import { createRouter, createWebHistory } from 'vue-router'
import JuryView from './views/jury/JuryView.vue'
import { keycloak, keycloakReady, signIn } from './keycloak'

export const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/', redirect: '/admin' },
    // A juror's device after joining: the ballot of the current team.
    { path: '/jury', component: JuryView },
    {
      path: '/admin',
      component: () => import('./views/admin/AdminLayout.vue'),
      children: [
        { path: '', component: () => import('./views/admin/ContestList.vue') },
        { path: 'contests/:id', component: () => import('./views/admin/ContestEdit.vue'), props: true },
        { path: 'stages/:id', component: () => import('./views/admin/StageView.vue'), props: true },
      ],
    },
    // Full screen, without the admin layout.
    {
      path: '/admin/stages/:id/presentation',
      component: () => import('./views/admin/PresentationView.vue'),
      props: true,
    },
    // A device that opened /i/<token> (the QR code on a stage page) joins the stage: as a juror (then /jury), or on a
    // public stage as a device that issues codes for a day (then /issue/<stage>). Admins issue codes, too.
    { path: '/i/:token', component: () => import('./views/JoinView.vue'), props: true },
    { path: '/issue/:id', component: () => import('./views/issue/IssueScreen.vue'), props: true },
    // Public voting for visitors, German. /v/<code> redeems a scanned code, then shows /v.
    { path: '/v/:code', component: () => import('./views/public/VoterView.vue'), props: true },
    { path: '/v', component: () => import('./views/public/VoterView.vue') },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
})

// Only the admin area needs a Keycloak identity; voter, juror and issuer devices keep their app
// sessions and never see the login. The guard waits for the adapter (it processes a sign-in
// callback from the URL) and sends the browser to Keycloak when there is no session yet.
router.beforeEach(async (to) => {
  if (!to.path.startsWith('/admin')) return true
  await keycloakReady
  if (keycloak.authenticated) return true
  signIn()
  return false // the browser is on its way to Keycloak
})
