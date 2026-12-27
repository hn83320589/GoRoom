<script setup lang="ts">
import { computed, ref, useId } from 'vue'
import { columnLabel, pointLabel, shiftPoint, starPoints } from '../lib/board'
import { colorName } from '../lib/format'
import type { Color, Stone } from '../lib/types'

const props = defineProps<{
  size: number
  cells: Stone[]
  lastPoint?: number | null
  /** 尚未送出的預覽棋子。 */
  preview?: number | null
  previewColor?: Color
  deadStones?: number[]
  /** 每點一個字元：X 黑、O 白、. 不計。 */
  ownership?: string | null
  /** 可以點選交叉點。 */
  interactive?: boolean
  /** 滑鼠移過時是否顯示半透明棋子。 */
  ghost?: boolean
}>()

const emit = defineEmits<{ pick: [point: number] }>()

const id = useId()
const hovered = ref<number | null>(null)
const cursor = ref<number | null>(null)

// 每格為 1 單位。左側與上側要放座標，留白較多。
const LABEL_MARGIN = 1.25
const EDGE_MARGIN = 0.7
const extent = computed(() => props.size - 1 + LABEL_MARGIN + EDGE_MARGIN)
const lines = computed(() => Array.from({ length: props.size }, (_, i) => i))
const stars = computed(() => starPoints(props.size))
const dead = computed(() => new Set(props.deadStones ?? []))

const stones = computed(() =>
  props.cells.flatMap((color, point) => (color === 'empty' ? [] : [{ point, color, dead: dead.value.has(point) }])),
)
const territory = computed(() =>
  [...(props.ownership ?? '')].flatMap((owner, point) => {
    if (owner === '.' || (props.cells[point] !== 'empty' && !dead.value.has(point))) return []
    return [{ point, color: owner === 'X' ? 'black' : 'white' }]
  }),
)

const xOf = (point: number) => point % props.size
const yOf = (point: number) => Math.floor(point / props.size)

function describe(point: number): string {
  const stone = props.cells[point]
  const content = !stone || stone === 'empty' ? '空' : `${colorName[stone]}子`
  return `${pointLabel(point, props.size)} ${content}`
}

function onKey(event: KeyboardEvent): void {
  const moves: Record<string, [number, number]> = {
    ArrowLeft: [-1, 0],
    ArrowRight: [1, 0],
    ArrowUp: [0, -1],
    ArrowDown: [0, 1],
  }
  const move = moves[event.key]
  if (move) {
    const center = Math.floor(props.cells.length / 2)
    cursor.value = cursor.value === null ? center : shiftPoint(cursor.value, props.size, ...move)
  } else if ((event.key === 'Enter' || event.key === ' ') && cursor.value !== null) {
    emit('pick', cursor.value)
  } else {
    return
  }
  event.preventDefault()
}

function pick(point: number): void {
  if (!props.interactive) return
  cursor.value = null
  emit('pick', point)
}
</script>

<template>
  <svg
    class="board"
    :class="{ interactive }"
    :viewBox="`${-LABEL_MARGIN} ${-LABEL_MARGIN} ${extent} ${extent}`"
    :tabindex="interactive ? 0 : undefined"
    :role="interactive ? 'application' : 'img'"
    :aria-label="`${size} 路棋盤${interactive ? '，用方向鍵移動、Enter 選取' : ''}`"
    @keydown="interactive && onKey($event)"
    @blur="cursor = null"
    @pointerleave="hovered = null"
  >
    <defs>
      <radialGradient :id="`${id}-black`" cx="35%" cy="30%" r="75%">
        <stop offset="0" stop-color="#5a6662" />
        <stop offset="0.45" stop-color="#1d2724" />
        <stop offset="1" stop-color="#070b0a" />
      </radialGradient>
      <radialGradient :id="`${id}-white`" cx="35%" cy="30%" r="80%">
        <stop offset="0" stop-color="#ffffff" />
        <stop offset="0.6" stop-color="#f3f4f1" />
        <stop offset="1" stop-color="#cfd3cd" />
      </radialGradient>
    </defs>

    <rect class="wood" :x="-LABEL_MARGIN" :y="-LABEL_MARGIN" :width="extent" :height="extent" />

    <g class="grid">
      <line v-for="i in lines" :key="`h${i}`" x1="0" :x2="size - 1" :y1="i" :y2="i" />
      <line v-for="i in lines" :key="`v${i}`" y1="0" :y2="size - 1" :x1="i" :x2="i" />
    </g>
    <circle v-for="point in stars" :key="`s${point}`" class="star" :cx="xOf(point)" :cy="yOf(point)" r="0.1" />

    <g class="labels" aria-hidden="true">
      <template v-for="i in lines" :key="`l${i}`">
        <text :x="i" y="-0.85">{{ columnLabel(i) }}</text>
        <text x="-0.88" :y="i">{{ size - i }}</text>
      </template>
    </g>

    <g
      v-for="stone in stones"
      :key="`${stone.point}-${stone.color}`"
      class="stone"
      :class="[stone.color, { dead: stone.dead }]"
      :data-point="stone.point"
    >
      <circle :cx="xOf(stone.point)" :cy="yOf(stone.point)" r="0.475" :fill="`url(#${id}-${stone.color})`" />
    </g>

    <circle
      v-if="lastPoint != null && cells[lastPoint] !== 'empty'"
      class="last"
      :class="cells[lastPoint]"
      :cx="xOf(lastPoint)"
      :cy="yOf(lastPoint)"
      r="0.2"
    />

    <rect
      v-for="mark in territory"
      :key="`t${mark.point}`"
      class="territory"
      :class="mark.color"
      :x="xOf(mark.point) - 0.15"
      :y="yOf(mark.point) - 0.15"
      width="0.3"
      height="0.3"
    />

    <circle
      v-if="ghost && interactive && hovered !== null && hovered !== preview && cells[hovered] === 'empty'"
      class="ghost"
      :cx="xOf(hovered)"
      :cy="yOf(hovered)"
      r="0.475"
      :fill="`url(#${id}-${previewColor ?? 'black'})`"
    />

    <g v-if="preview != null" class="preview">
      <line x1="0" :x2="size - 1" :y1="yOf(preview)" :y2="yOf(preview)" />
      <line y1="0" :y2="size - 1" :x1="xOf(preview)" :x2="xOf(preview)" />
      <circle
        :cx="xOf(preview)"
        :cy="yOf(preview)"
        r="0.475"
        :fill="`url(#${id}-${previewColor ?? 'black'})`"
      />
    </g>

    <circle v-if="cursor !== null" class="cursor" :cx="xOf(cursor)" :cy="yOf(cursor)" r="0.5" />

    <g v-if="interactive">
      <rect
        v-for="(_, point) in cells"
        :key="`p${point}`"
        class="hit"
        :data-hit="point"
        :x="xOf(point) - 0.5"
        :y="yOf(point) - 0.5"
        width="1"
        height="1"
        @click="pick(point)"
        @pointerenter="$event.pointerType === 'mouse' && (hovered = point)"
      />
    </g>
    <text v-if="cursor !== null" class="visually-hidden" aria-live="polite">{{ describe(cursor) }}</text>
  </svg>
</template>

<style scoped>
.board {
  display: block;
  width: 100%;
  height: auto;
  aspect-ratio: 1;
  user-select: none;
  -webkit-tap-highlight-color: transparent;
}

.board:focus:not(:focus-visible) {
  outline: none;
}

.board.interactive {
  touch-action: manipulation;
}

.wood {
  fill: var(--kaya);
}

.grid line {
  stroke: var(--kaya-line);
  stroke-width: 0.035;
  stroke-linecap: square;
}

.star {
  fill: var(--kaya-line);
}

.labels text {
  fill: var(--kaya-line);
  font-size: 0.42px;
  font-weight: 600;
  text-anchor: middle;
  dominant-baseline: central;
}

.stone.white circle {
  stroke: rgb(22 32 29 / 0.45);
  stroke-width: 0.025;
}

.stone.dead {
  opacity: 0.4;
}

.last {
  fill: none;
  stroke: var(--vermilion);
  stroke-width: 0.1;
}

.last.black {
  stroke: #ff8a70;
}

.territory.black {
  fill: #0c1210;
}

.territory.white {
  fill: #ffffff;
  stroke: #0c1210;
  stroke-width: 0.03;
}

.ghost {
  opacity: 0.45;
  pointer-events: none;
}

.preview line {
  stroke: var(--vermilion);
  stroke-width: 0.07;
}

.preview circle {
  opacity: 0.8;
  stroke: var(--vermilion);
  stroke-width: 0.08;
}

.cursor {
  fill: none;
  stroke: var(--vermilion);
  stroke-width: 0.1;
}

.hit {
  fill: transparent;
  cursor: pointer;
}
</style>
