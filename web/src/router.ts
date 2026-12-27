import { createRouter, createWebHistory } from 'vue-router'
import { session } from './composables/session'
import GameView from './views/GameView.vue'
import LobbyView from './views/LobbyView.vue'
import LoginView from './views/LoginView.vue'
import RecordsView from './views/RecordsView.vue'
import ReplayView from './views/ReplayView.vue'

export const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/login', name: 'login', component: LoginView },
    { path: '/', name: 'lobby', component: LobbyView },
    { path: '/game/:id', name: 'game', component: GameView, props: true },
    { path: '/records', name: 'records', component: RecordsView },
    { path: '/records/:id', name: 'replay', component: ReplayView, props: true },
    { path: '/:rest(.*)', redirect: '/' },
  ],
})

router.beforeEach(async (to) => {
  let signedIn = false
  try {
    signedIn = await session.restore()
  } catch {
    if (to.name !== 'login') return { name: 'login', query: { next: to.fullPath, offline: '1' } }
  }
  if (to.name === 'login') return signedIn ? { name: 'lobby' } : true
  return signedIn ? true : { name: 'login', query: { next: to.fullPath } }
})

session.onGameStarted((gameId) => void router.push({ name: 'game', params: { id: gameId } }))
