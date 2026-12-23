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
        { path: 'contests/:id/results', component: () => import('./views/admin/ContestResults.vue'), props: true },
        { path: 'pair', component: () => import('./views/admin/PairView.vue') },
      ],
    },
    // Full screen, without the admin layout.
    {
      path: '/admin/contests/:id/presentation',
      component: () => import('./views/admin/PresentationView.vue'),
      props: true,
    },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
})
