<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import GoBoard from '../components/GoBoard.vue'
import { api, ApiError } from '../lib/api'
import { pointLabel, positionAt } from '../lib/board'
import { colorName, describeResult, describeRules, describeTime, formatDate } from '../lib/format'
import type { GameRecord } from '../lib/types'

const props = defineProps<{ id: string }>()

const record = ref<GameRecord | null>(null)
const error = ref('')
const current = ref(0)

const info = computed(() => record.value?.summary.info)
const total = computed(() => record.value?.moves.length ?? 0)
const position = computed(() =>
  record.value ? positionAt(record.value.summary.info, record.value.moves, current.value) : null,
)
const atEnd = computed(() => current.value === total.value)
const description = computed(() => {
  const move = record.value?.moves[current.value - 1]
  if (!move) return '開局'
  const place = move.point === null ? '虛手' : pointLabel(move.point, info.value!.boardSize)
  const captured = move.captured.length > 0 ? `，提 ${move.captured.length} 子` : ''
  return `第 ${move.number} 手，${colorName[move.color]} ${place}${captured}`
})

function go(target: number): void {
  current.value = Math.min(total.value, Math.max(0, target))
}

function onKey(event: KeyboardEvent): void {
  // 焦點在滑桿上時，方向鍵由滑桿自己處理。
  if (event.target instanceof HTMLInputElement) return
  const targets: Record<string, number> = {
    ArrowLeft: current.value - 1,
    ArrowRight: current.value + 1,
    Home: 0,
    End: total.value,
  }
  const target = targets[event.key]
  if (target === undefined) return
  event.preventDefault()
  go(target)
}

onMounted(async () => {
  window.addEventListener('keydown', onKey)
  try {
    record.value = await api.game(props.id)
    current.value = total.value
  } catch (failure) {
    error.value =
      failure instanceof ApiError && failure.status !== 404 ? failure.message : '找不到這份棋譜，對局可能還沒結束'
  }
})
onUnmounted(() => window.removeEventListener('keydown', onKey))
</script>

<template>
  <div v-if="error" class="page">
    <h1>{{ error }}</h1>
    <p><RouterLink :to="{ name: 'records' }">回到棋譜列表</RouterLink></p>
  </div>
  <p v-else-if="!record || !info || !position" class="page soft">正在讀取棋譜</p>

  <div v-else class="replay">
    <div class="board">
      <GoBoard
        :size="info.boardSize"
        :cells="position.cells"
        :last-point="position.lastPoint"
        :dead-stones="atEnd ? record.deadStones : []"
        :ownership="atEnd ? record.score?.ownership : null"
      />
    </div>
    <section class="panel">
      <div class="controls">
        <p aria-live="polite"><strong>{{ description }}</strong></p>
        <input
          type="range"
          min="0"
          :max="total"
          :value="current"
          aria-label="手數"
          @input="go(Number(($event.target as HTMLInputElement).value))"
        />
        <div class="row">
          <button type="button" class="button" :disabled="current === 0" @click="go(0)">開局</button>
          <button type="button" class="button primary" :disabled="current === 0" @click="go(current - 1)">上一手</button>
          <button type="button" class="button primary" :disabled="atEnd" @click="go(current + 1)">下一手</button>
          <button type="button" class="button" :disabled="atEnd" @click="go(total)">終局</button>
        </div>
      </div>

      <div>
        <h1>{{ describeResult(record.summary.result) }}</h1>
        <p v-if="record.score">黑 {{ record.score.black }}，白 {{ record.score.white }} 加貼目 {{ info.komi }}</p>
      </div>
      <dl>
        <dt>黑</dt>
        <dd>{{ info.black.name }}，提 {{ position.captures.black }} 子</dd>
        <dt>白</dt>
        <dd>{{ info.white.name }}，提 {{ position.captures.white }} 子</dd>
        <dt>規則</dt>
        <dd>{{ describeRules(info) }}</dd>
        <dt>時限</dt>
        <dd>{{ describeTime(info.time) }}</dd>
        <dt>日期</dt>
        <dd>{{ formatDate(record.summary.startedAt) }}</dd>
      </dl>
      <a class="button" :href="api.sgfUrl(id)" download>下載 SGF 棋譜</a>
    </section>
  </div>
</template>

<style scoped>
.replay {
  display: grid;
}

.panel {
  display: grid;
  align-content: start;
  gap: 1.25rem;
  padding: 1rem 1rem 2rem;
}

.controls {
  display: grid;
  gap: 0.6rem;
}

input[type='range'] {
  width: 100%;
  height: 44px;
  margin: 0;
  accent-color: var(--green);
}

.row {
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  gap: 0.5rem;
}

.row .button {
  padding-inline: 0.2rem;
}

dl {
  display: grid;
  grid-template-columns: auto 1fr;
  gap: 0.25rem 1rem;
  margin: 0;
}

dt {
  color: var(--ink-soft);
}

dd {
  margin: 0;
}

@media (min-width: 600px) and (max-width: 899px) {
  .replay {
    width: min(100%, 40rem);
    margin: 0 auto;
  }
}

@media (min-width: 900px) {
  .replay {
    grid-template-columns: minmax(0, calc(100dvh - 5rem)) minmax(20rem, 26rem);
    justify-content: center;
    gap: 1.5rem;
    padding: 0.5rem 1.5rem 1.5rem;
  }

  .panel {
    align-content: center;
    padding: 0;
  }
}
</style>
