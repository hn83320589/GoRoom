<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import AppDialog from '../components/AppDialog.vue'
import ClockPanel from '../components/ClockPanel.vue'
import GoBoard from '../components/GoBoard.vue'
import { useGame } from '../composables/useGame'
import { useNow } from '../composables/useNow'
import { opponent, pointLabel, positionAt, shiftPoint } from '../lib/board'
import { colorName, describeLead, describeResult, describeRules } from '../lib/format'
import type { Color } from '../lib/types'

const props = defineProps<{ id: string }>()

const CONFIRM_KEY = 'goroom.confirmMove'
const nudges = [
  { label: '左移', symbol: '◀', dx: -1, dy: 0 },
  { label: '上移', symbol: '▲', dx: 0, dy: -1 },
  { label: '下移', symbol: '▼', dx: 0, dy: 1 },
  { label: '右移', symbol: '▶', dx: 1, dy: 0 },
]

const session = useGame(props.id)
const { game, error, sending, receivedAt, myTurn } = session
const now = useNow(() => performance.now(), 200)

const preview = ref<number | null>(null)
const asking = ref<'pass' | 'resign' | null>(null)

// 手指比交叉點大得多，觸控裝置預設先預覽再確認。
const saved = localStorage.getItem(CONFIRM_KEY)
const confirmMove = ref(saved ? saved === '1' : window.matchMedia?.('(pointer: coarse)').matches === true)
watch(confirmMove, (value) => {
  localStorage.setItem(CONFIRM_KEY, value ? '1' : '0')
  preview.value = null
})

const info = computed(() => game.value?.info)
const state = computed(() => game.value?.state)
const me = computed<Color | null>(() => (game.value && game.value.you !== 'empty' ? game.value.you : null))
const position = computed(() => (game.value ? positionAt(game.value.info, game.value.moves) : null))

// 自己固定在下方；觀戰者看到黑方在下。
const bottom = computed<Color>(() => me.value ?? 'black')
const top = computed<Color>(() => opponent(bottom.value))
const elapsed = computed(() => Math.max(0, now.value - receivedAt.value))

const askedToUndo = computed(() => me.value !== null && game.value?.pendingUndoBy === opponent(me.value))
const waitingForUndo = computed(() => me.value !== null && game.value?.pendingUndoBy === me.value)
const opponentAway = computed(
  () => me.value !== null && state.value?.phase !== 'finished' && !state.value?.[opponent(me.value)].connected,
)
const boardActive = computed(() => myTurn.value || (me.value !== null && state.value?.phase === 'scoring'))
const headline = computed(() => {
  const current = state.value
  if (!current) return ''
  if (current.result) return describeResult(current.result)
  if (current.phase === 'scoring') return '點目'
  if (me.value) return myTurn.value ? '輪到你下' : '等對手下'
  return `輪到${colorName[current.toPlay]}下`
})

// 盤面有任何變動時，先前的預覽已不適用。
watch(() => state.value?.turnId, () => (preview.value = null))

function pick(point: number): void {
  if (state.value?.phase === 'scoring') {
    if (position.value?.cells[point] !== 'empty') void session.markDead(point, !state.value.deadStones.includes(point))
    return
  }
  if (!myTurn.value) return
  if (confirmMove.value) preview.value = point
  else void session.play(point)
}

function nudge(dx: number, dy: number): void {
  if (preview.value !== null) preview.value = shiftPoint(preview.value, info.value!.boardSize, dx, dy)
}

async function placeStone(): Promise<void> {
  if (preview.value === null) return
  const point = preview.value
  await session.play(point)
}

async function answer(): Promise<void> {
  const action = asking.value
  asking.value = null
  if (action === 'pass') await session.pass()
  if (action === 'resign') await session.resign()
}
</script>

<template>
  <div v-if="error" class="page">
    <h1>{{ error }}</h1>
    <p><RouterLink :to="{ name: 'lobby' }">回到大廳</RouterLink></p>
  </div>
  <p v-else-if="!game || !info || !state || !position" class="page soft">正在讀取對局</p>

  <div v-else class="table">
    <ClockPanel
      v-for="color in [top, bottom]"
      :key="color"
      :class="color === top ? 'top' : 'bottom'"
      :color="color"
      :name="info[color].name"
      :side="state[color]"
      :phase="state.phase"
      :running="state.phase === 'playing' && state.toPlay === color"
      :elapsed-ms="elapsed"
      :period-seconds="info.time.periodSeconds"
      :is-me="color === me"
    />

    <div class="board">
      <GoBoard
        :size="info.boardSize"
        :cells="position.cells"
        :last-point="position.lastPoint"
        :preview="preview"
        :preview-color="me ?? 'black'"
        :dead-stones="state.deadStones"
        :ownership="state.score?.ownership"
        :interactive="boardActive"
        :ghost="myTurn && !confirmMove"
        @pick="pick"
      />
    </div>

    <section class="panel">
      <div class="headline" aria-live="polite">
        <h1>{{ headline }}</h1>
        <p class="soft">{{ describeRules(info) }}，第 {{ game.moves.length }} 手{{ me ? '' : '，觀戰中' }}</p>
      </div>

      <p v-if="opponentAway" class="error">對手斷線中。連續斷線滿 3 分鐘判負。</p>
      <p v-if="game.moves.at(-1)?.point === null && state.phase === 'playing'">
        {{ colorName[game.moves.at(-1)!.color] }}方剛才虛手。
      </p>

      <div v-if="askedToUndo" class="ask">
        <p><strong>對手申請悔棋</strong></p>
        <div class="row">
          <button type="button" class="button" :disabled="sending" @click="session.respondUndo(false)">不同意</button>
          <button type="button" class="button primary" :disabled="sending" @click="session.respondUndo(true)">同意悔棋</button>
        </div>
      </div>

      <template v-if="state.phase === 'playing' && me">
        <div v-if="preview !== null" class="placing">
          <div class="nudges">
            <button
              v-for="move in nudges"
              :key="move.label"
              type="button"
              class="button"
              :aria-label="move.label"
              @click="nudge(move.dx, move.dy)"
            >
              {{ move.symbol }}
            </button>
          </div>
          <button type="button" class="button primary" :disabled="sending" @click="placeStone">
            確認落子 {{ pointLabel(preview, info.boardSize) }}
          </button>
        </div>
        <div v-else class="row">
          <button type="button" class="button" :disabled="!myTurn || sending" @click="asking = 'pass'">虛手</button>
          <button
            type="button"
            class="button"
            :disabled="sending || waitingForUndo || game.moves.length === 0"
            @click="session.requestUndo()"
          >
            {{ waitingForUndo ? '等待同意' : '悔棋' }}
          </button>
          <button type="button" class="button danger" :disabled="sending" @click="asking = 'resign'">認輸</button>
        </div>
        <label class="option"><input v-model="confirmMove" type="checkbox" />落子前先確認</label>
      </template>

      <template v-if="state.phase === 'scoring'">
        <p v-if="me">點棋子可標記或取消死子。雙方都確認後計分。</p>
        <p v-if="state.score" class="score">
          黑 {{ state.score.black }}，白 {{ state.score.white }} 加貼目 {{ info.komi }}<br />
          <strong>{{ describeLead(state.score.blackLead) }}</strong>
        </p>
        <div v-if="me" class="row">
          <button type="button" class="button" :disabled="sending" @click="session.resume()">繼續對局</button>
          <button
            type="button"
            class="button primary"
            :disabled="sending || state[me].confirmed"
            @click="session.confirmScore()"
          >
            {{ state[me].confirmed ? '等對手確認' : '確認計分' }}
          </button>
          <button type="button" class="button danger" :disabled="sending" @click="asking = 'resign'">認輸</button>
        </div>
      </template>

      <template v-if="state.result">
        <p v-if="state.score" class="score">
          黑 {{ state.score.black }}，白 {{ state.score.white }} 加貼目 {{ info.komi }}
        </p>
        <div class="row">
          <RouterLink class="button" :to="{ name: 'replay', params: { id } }">重播棋譜</RouterLink>
          <RouterLink class="button primary" :to="{ name: 'lobby' }">回到大廳</RouterLink>
        </div>
      </template>
    </section>

    <AppDialog
      v-if="asking"
      :title="asking === 'pass' ? '確定要虛手嗎？' : '確定要認輸嗎？'"
      @close="asking = null"
    >
      <p>{{ asking === 'pass' ? '這一手不落子，換對手下。雙方連續虛手後開始點目。' : '認輸後對局立即結束。' }}</p>
      <div class="row">
        <button type="button" class="button" @click="asking = null">取消</button>
        <button type="button" class="button" :class="asking === 'pass' ? 'primary' : 'danger'" @click="answer">
          {{ asking === 'pass' ? '虛手' : '認輸' }}
        </button>
      </div>
    </AppDialog>
  </div>
</template>

<style scoped>
.table {
  display: grid;
  grid-template-areas: 'top' 'board' 'bottom' 'panel';
}

.top {
  grid-area: top;
}

.bottom {
  grid-area: bottom;
}

.board {
  grid-area: board;
}

.panel {
  grid-area: panel;
  display: grid;
  align-content: start;
  gap: 0.75rem;
  padding: 0.75rem 1rem calc(1.5rem + env(safe-area-inset-bottom));
}

.headline {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  justify-content: space-between;
  gap: 0 1rem;
}

.headline p {
  font-size: 0.9rem;
}

.row {
  display: grid;
  grid-auto-columns: 1fr;
  grid-auto-flow: column;
  gap: 0.6rem;
}

.row .button {
  padding-inline: 0.4rem;
}

.ask {
  display: grid;
  gap: 0.6rem;
  padding: 0.75rem;
  border: 3px solid var(--green);
  background: var(--paper);
}

.placing {
  display: grid;
  gap: 0.6rem;
}

.nudges {
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  gap: 0.6rem;
}

.option {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  min-height: 44px;
}

.option input {
  width: 1.3rem;
  height: 1.3rem;
  accent-color: var(--green);
}

/* 平板直向：棋盤縮到能與操作列同時看見。 */
@media (min-width: 600px) and (max-width: 899px) {
  .table {
    width: min(100%, 100dvh - 22rem);
    min-width: 28rem;
    margin: 0 auto;
  }
}

@media (min-width: 900px) {
  .table {
    grid-template: 'board top' auto 'board panel' 1fr 'board bottom' auto / minmax(0, calc(100dvh - 5rem)) minmax(20rem, 26rem);
    justify-content: center;
    gap: 0 1.5rem;
    padding: 0.5rem 1.5rem 1.5rem;
  }

  .panel {
    align-content: center;
    padding-inline: 0;
  }
}
</style>
