<script setup lang="ts">
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import InviteTray from './components/InviteTray.vue'
import { hub } from './composables/hub'
import { session } from './composables/session'

const route = useRoute()
const router = useRouter()
const { state } = session

const awayFromGame = computed(
  () => state.activeGameId !== null && !(route.name === 'game' && route.params.id === state.activeGameId),
)
const disconnected = computed(() => state.me !== null && hub.status.value !== 'connected')

async function logout(): Promise<void> {
  await session.logout()
  await router.push({ name: 'login' })
}
</script>

<template>
  <header v-if="state.me" class="bar" :class="{ compact: route.name === 'game' }">
    <nav aria-label="主選單">
      <RouterLink :to="{ name: 'lobby' }">大廳</RouterLink>
      <RouterLink :to="{ name: 'records' }">棋譜</RouterLink>
    </nav>
    <span class="me">{{ state.me.name }}</span>
    <button v-if="route.name !== 'game'" type="button" class="logout" @click="logout">登出</button>
  </header>

  <p v-if="disconnected" class="strip offline" role="status">連線中斷，正在重新連線</p>
  <RouterLink v-if="awayFromGame" class="strip resume" :to="{ name: 'game', params: { id: state.activeGameId } }">
    你有一盤進行中的對局，回到棋盤
  </RouterLink>

  <main>
    <RouterView :key="route.path" />
  </main>

  <InviteTray v-if="state.me" />
  <p v-if="state.notice" class="notice" role="status">{{ state.notice }}</p>
</template>

<style scoped>
.bar {
  display: flex;
  align-items: center;
  gap: 1rem;
  width: min(100%, 60rem);
  margin: 0 auto;
  padding: 0.35rem 1rem;
}

.bar.compact {
  width: 100%;
  padding-block: 0;
}

nav {
  display: flex;
  gap: 0.25rem;
  margin-left: -0.75rem;
}

nav a,
.logout {
  display: inline-flex;
  align-items: center;
  min-height: 44px;
  padding: 0 0.75rem;
  color: var(--ink);
  text-decoration: none;
  font-weight: 600;
}

nav a.router-link-active {
  box-shadow: inset 0 -3px var(--green);
}

.me {
  margin-left: auto;
}

.logout {
  border: 0;
  background: none;
  color: var(--ink-soft);
  cursor: pointer;
}

.strip {
  display: block;
  padding: 0.5rem 1rem;
  text-align: center;
  font-weight: 600;
  text-decoration: none;
  color: var(--paper);
}

.offline {
  background: var(--vermilion);
}

.resume {
  background: var(--green);
}

.notice {
  position: fixed;
  z-index: 20;
  inset: auto 1rem calc(1rem + env(safe-area-inset-bottom));
  width: fit-content;
  max-width: calc(100% - 2rem);
  margin: 0 auto;
  padding: 0.7rem 1.2rem;
  border-radius: 6px;
  background: var(--ink);
  color: var(--paper);
  font-weight: 600;
}

/* 桌機的棋盤在左側，通知靠右才不會蓋住棋子。 */
@media (min-width: 900px) {
  .notice {
    margin-right: 0;
  }
}
</style>
