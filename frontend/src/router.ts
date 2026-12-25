import { createRouter, createWebHistory } from 'vue-router'
import JuryView from './views/jury/JuryView.vue'

export const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/', component: JuryView },
    {
      path: '/admin',
      component: () => import('./views/admin/AdminLayout.vue'),
      children: [
        { path: '', component: () => import('./views/admin/ContestList.vue') },
        { path: 'contests/:id', component: () => import('./views/admin/ContestEdit.vue'), props: true },
        { path: 'stages/:id', component: () => import('./views/admin/StageView.vue'), props: true },
        { path: 'pair', component: () => import('./views/admin/PairView.vue') },
      ],
    },
    // Full screen, without the admin layout.
    {
      path: '/admin/stages/:id/presentation',
      component: () => import('./views/admin/PresentationView.vue'),
      props: true,
    },
    // Issuing public voting codes (role juryvote-publicvotingaccesscodeissuer), English.
    { path: '/issue', component: () => import('./views/issue/IssueList.vue') },
    { path: '/issue/:id', component: () => import('./views/issue/IssueScreen.vue'), props: true },
    // Public voting for visitors, German. /v/<code> redeems a scanned code, then shows /v.
    { path: '/v/:code', component: () => import('./views/public/VoterView.vue'), props: true },
    { path: '/v', component: () => import('./views/public/VoterView.vue') },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
})
