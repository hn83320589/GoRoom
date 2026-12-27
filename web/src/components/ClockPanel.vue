<script setup lang="ts">
import { computed } from 'vue'
import { countDown, formatTime } from '../lib/clock'
import { colorName } from '../lib/format'
import type { Color, Phase, Side } from '../lib/types'

const props = defineProps<{
  color: Color
  name: string
  side: Side
  phase: Phase
  /** 這一方的棋鐘正在走。 */
  running: boolean
  elapsedMs: number
  periodSeconds: number
  isMe: boolean
}>()

const LOW_MS = 10_000

const clock = computed(() =>
  countDown(props.side.clock, props.running ? props.elapsedMs : 0, props.periodSeconds * 1000),
)
const inPeriods = computed(() => clock.value.mainMs <= 0)
const shown = computed(() => (inPeriods.value ? clock.value.periodLeftMs : clock.value.mainMs))
const low = computed(() => props.running && inPeriods.value && shown.value <= LOW_MS)
const status = computed(() => {
  if (props.phase === 'finished') return ''
  if (!props.side.connected) return '斷線中'
  if (props.phase === 'scoring') return props.side.confirmed ? '已確認計分' : '尚未確認'
  return ''
})
</script>

<template>
  <section class="clock" :class="[color, { running, low, away: !side.connected && phase !== 'finished' }]">
    <div class="who">
      <strong>{{ name }}</strong>
      <span>{{ colorName[color] }}{{ isMe ? '（你）' : '' }}，提 {{ side.captures }} 子</span>
    </div>
    <div class="time">
      <span class="digits" role="timer">{{ formatTime(shown) }}</span>
      <span class="periods">{{ inPeriods ? `讀秒，剩 ${clock.periods} 次` : `之後讀秒 ${clock.periods} 次` }}</span>
    </div>
    <p v-if="status" class="status">{{ status }}</p>
  </section>
</template>

<style scoped>
/* 兩面實體對局鐘：黑方黑面白字，白方白面黑字。輪到的一方亮起，另一方退後。 */
.clock {
  --face: var(--paper);
  --mark: var(--ink);
  display: grid;
  grid-template-columns: 1fr auto;
  align-items: center;
  gap: 0 1rem;
  padding: 0.5rem 0.9rem;
  border-left: 10px solid transparent;
  background: var(--face);
  color: var(--mark);
}

.clock.black {
  --face: #0c1210;
  --mark: #ffffff;
}

.clock:not(.running) {
  background: color-mix(in srgb, var(--face) 78%, var(--slate-deep));
}

.clock.running {
  border-left-color: #35a08a;
}

.clock.low {
  border-left-color: var(--vermilion);
}

.who {
  display: grid;
  min-width: 0;
}

.who strong {
  overflow: hidden;
  font-size: 1.15rem;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.who span,
.periods {
  font-size: 0.85rem;
}

.time {
  display: grid;
  justify-items: end;
}

.digits {
  font-family: 'Avenir Next', 'Segoe UI', system-ui, sans-serif;
  font-size: 2rem;
  font-weight: 600;
  font-variant-numeric: tabular-nums;
  line-height: 1.1;
}

.low .digits {
  color: var(--vermilion);
}

.black.low .digits {
  color: #ff8a70;
}

.status {
  grid-column: 1 / -1;
  font-weight: 600;
}

.away .status {
  color: var(--vermilion);
}

.black.away .status {
  color: #ff8a70;
}

@media (min-width: 900px) {
  .clock {
    padding: 1rem 1.2rem;
  }

  .digits {
    font-size: 3.2rem;
  }
}
</style>
