<script setup lang="ts">
import { computed, onScopeDispose, ref } from 'vue'
import InviteForm from '../components/InviteForm.vue'
import { hub } from '../composables/hub'
import { session } from '../composables/session'
import { describeRules } from '../lib/format'
import type { InviteOptions, Lobby, LobbyMember } from '../lib/types'

const { state } = session
const lobby = ref<Lobby | null>(null)
const inviting = ref<LobbyMember | null>(null)

const others = computed(() => (lobby.value?.members ?? []).filter((member) => member.id !== state.me?.id))
const available = computed(() => others.value.filter((member) => member.online && !member.gameId))
const playing = computed(() => others.value.filter((member) => member.gameId))
const offline = computed(() => others.value.filter((member) => !member.online && !member.gameId))
const canInvite = computed(
  () => state.activeGameId === null && !state.invites.some((invite) => invite.from.id === state.me?.id),
)

const unsubscribe = [
  hub.on<Lobby>('LobbyChanged', (changed) => (lobby.value = changed)),
  hub.onConnected(async () => {
    try {
      lobby.value = await hub.invoke<Lobby>('JoinLobby')
    } catch {
      // 連線中斷；重新連上時會再執行一次。
    }
  }),
]
onScopeDispose(() => {
  for (const stop of unsubscribe) stop()
  hub.invoke('LeaveLobby').catch(() => {
    // 連線已中斷時，伺服器會自行移除訂閱。
  })
})

async function sendInvite(options: InviteOptions): Promise<void> {
  const target = inviting.value
  if (target && (await session.invite(target.id, options))) inviting.value = null
}
</script>

<template>
  <div class="page">
    <p v-if="!lobby" class="soft">正在讀取大廳</p>
    <template v-else>
      <section>
        <h1>可以約局的社員</h1>
        <p v-if="available.length === 0" class="soft">目前沒有其他人有空。有人上線時會立刻出現在這裡。</p>
        <ul>
          <li v-for="member in available" :key="member.id">
            <span class="name">{{ member.name }}</span>
            <button type="button" class="button primary" :disabled="!canInvite" @click="inviting = member">約局</button>
          </li>
        </ul>
      </section>

      <section>
        <h2>進行中的對局</h2>
        <p v-if="lobby.games.length === 0" class="soft">現在沒有人在對局。</p>
        <ul>
          <li v-for="game in lobby.games" :key="game.id">
            <span class="name pair">
              <span class="stone black" aria-label="黑"></span>{{ game.black.name }}
              <span class="stone white" aria-label="白"></span>{{ game.white.name }}
            </span>
            <span class="soft rules">{{ describeRules(game) }}</span>
            <RouterLink class="button" :to="{ name: 'game', params: { id: game.id } }">
              {{ game.id === state.activeGameId ? '回到棋盤' : '觀戰' }}
            </RouterLink>
          </li>
        </ul>
      </section>

      <section class="people">
        <div v-if="playing.length">
          <h2>對局中</h2>
          <p>{{ playing.map((member) => member.name).join('、') }}</p>
        </div>
        <div v-if="offline.length">
          <h2>不在線上</h2>
          <p class="soft">{{ offline.map((member) => member.name).join('、') }}</p>
        </div>
      </section>
    </template>

    <InviteForm v-if="inviting" :opponent-name="inviting.name" @submit="sendInvite" @close="inviting = null" />
  </div>
</template>

<style scoped>
.page {
  display: grid;
  gap: 2.25rem;
}

section {
  display: grid;
  gap: 0.6rem;
}

li {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.25rem 1rem;
  padding: 0.6rem 0;
  border-bottom: 1px solid var(--slate-deep);
}

.name {
  flex: 1;
  font-size: 1.15rem;
  font-weight: 600;
}

.pair {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 0.35rem;
  min-width: 14rem;
}

.stone {
  width: 1em;
  height: 1em;
  border: 1.5px solid var(--ink);
  border-radius: 50%;
  background: var(--paper);
}

.stone.black {
  background: var(--ink);
}

.stone.white {
  margin-left: 0.6rem;
}

@media (max-width: 599px) {
  .rules {
    order: 3;
    width: 100%;
  }
}
</style>
