<script setup lang="ts">
import { ref } from 'vue'
import { api, ApiError } from '../lib/api'
import { describeResult, describeRules, formatDate } from '../lib/format'
import type { GameSummary } from '../lib/types'

const PAGE_SIZE = 20

const games = ref<GameSummary[]>([])
const total = ref<number | null>(null)
const error = ref('')
const loading = ref(false)

async function loadMore(): Promise<void> {
  loading.value = true
  error.value = ''
  try {
    const page = await api.games(games.value.length, PAGE_SIZE)
    games.value.push(...page.items)
    total.value = page.total
  } catch (failure) {
    error.value = failure instanceof ApiError ? failure.message : '讀取棋譜失敗'
  } finally {
    loading.value = false
  }
}

void loadMore()
</script>

<template>
  <div class="page">
    <h1>棋譜</h1>
    <p v-if="total === 0" class="soft">還沒有下完的對局。下完一盤後，棋譜會自動出現在這裡。</p>
    <ul>
      <li v-for="game in games" :key="game.info.id">
        <RouterLink :to="{ name: 'replay', params: { id: game.info.id } }">
          <span class="players">
            <span class="stone black" aria-label="黑"></span>{{ game.info.black.name }}
            <span class="stone white" aria-label="白"></span>{{ game.info.white.name }}
          </span>
          <strong>{{ describeResult(game.result) }}</strong>
          <span class="soft">{{ describeRules(game.info) }}，共 {{ game.moveCount }} 手</span>
          <span class="soft date">{{ formatDate(game.endedAt) }}</span>
        </RouterLink>
      </li>
    </ul>
    <p v-if="error" class="error" role="alert">{{ error }}</p>
    <button v-if="error || (total !== null && games.length < total)" type="button" class="button" :disabled="loading" @click="loadMore">
      {{ error ? '再試一次' : '載入更多' }}
    </button>
  </div>
</template>

<style scoped>
.page {
  display: grid;
  gap: 1rem;
}

li a {
  display: grid;
  grid-template-columns: 1fr auto;
  gap: 0.1rem 1rem;
  padding: 0.8rem 0;
  border-bottom: 1px solid var(--slate-deep);
  color: inherit;
  text-decoration: none;
}

li a:hover .players {
  text-decoration: underline;
}

.players {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.35rem;
  font-size: 1.15rem;
  font-weight: 600;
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

strong,
.date {
  text-align: right;
}
</style>
