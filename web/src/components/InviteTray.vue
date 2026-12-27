<script setup lang="ts">
import { computed } from 'vue'
import { session } from '../composables/session'
import { useNow } from '../composables/useNow'
import { colorName, describeTime } from '../lib/format'
import type { InviteOptions } from '../lib/types'

const { state } = session
const now = useNow(Date.now, 500)

const incoming = computed(() => state.invites.filter((invite) => invite.to.id === state.me?.id))
const outgoing = computed(() => state.invites.filter((invite) => invite.from.id === state.me?.id))

function secondsLeft(expiresAt: number): number {
  return Math.min(60, Math.max(0, Math.ceil((expiresAt - now.value) / 1000)))
}

/** 從受邀者的角度說明顏色。 */
function describeColor({ color, handicap }: InviteOptions): string {
  if (color === 'random') return '猜先'
  const mine = color === 'black' ? 'white' : 'black'
  return handicap > 0 ? `讓 ${handicap} 子，你執${colorName[mine]}` : `你執${colorName[mine]}`
}
</script>

<template>
  <aside v-if="incoming.length || outgoing.length" class="tray" aria-label="約局" aria-live="polite">
    <section v-for="invite in incoming" :key="invite.id">
      <p>
        <strong>{{ invite.from.name }}約你下 {{ invite.options.boardSize }} 路</strong><br />
        {{ describeColor(invite.options) }}，{{ describeTime(invite.options.time) }}
      </p>
      <div class="actions">
        <button type="button" class="button" @click="session.respondInvite(invite.id, false)">婉拒</button>
        <button type="button" class="button primary" @click="session.respondInvite(invite.id, true)">
          接受（{{ secondsLeft(invite.expiresAt) }} 秒）
        </button>
      </div>
    </section>
    <section v-for="invite in outgoing" :key="invite.id" class="waiting">
      <p>等待{{ invite.to.name }}回應，{{ secondsLeft(invite.expiresAt) }} 秒</p>
      <button type="button" class="button" @click="session.cancelInvite(invite.id)">撤回</button>
    </section>
  </aside>
</template>

<style scoped>
.tray {
  position: fixed;
  z-index: 10;
  right: 0;
  bottom: 0;
  left: 0;
  display: grid;
  width: min(100%, 32rem);
  margin: 0 auto;
  border-top: 6px solid var(--green);
  background: var(--paper);
  padding-bottom: env(safe-area-inset-bottom);
}

section {
  display: grid;
  gap: 0.75rem;
  padding: 1rem;
}

section + section {
  border-top: 2px solid var(--slate-deep);
}

.actions {
  display: grid;
  grid-template-columns: 1fr 2fr;
  gap: 0.75rem;
}

.waiting {
  grid-template-columns: 1fr auto;
  align-items: center;
}
</style>
