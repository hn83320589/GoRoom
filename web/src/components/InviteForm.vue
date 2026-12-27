<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { colorChoiceName } from '../lib/format'
import type { ColorChoice, InviteOptions } from '../lib/types'
import AppDialog from './AppDialog.vue'

defineProps<{ opponentName: string }>()
const emit = defineEmits<{ submit: [options: InviteOptions]; close: [] }>()

const presets = [
  { label: '快棋：5 分鐘，3 次 20 秒', minutes: 5, periods: 3, periodSeconds: 20 },
  { label: '一般：10 分鐘，3 次 30 秒', minutes: 10, periods: 3, periodSeconds: 30 },
  { label: '慢棋：30 分鐘，5 次 30 秒', minutes: 30, periods: 5, periodSeconds: 30 },
]

const form = reactive({ boardSize: 9, handicap: 0, color: 'random' as ColorChoice, minutes: 10, periods: 3, periodSeconds: 30 })
const preset = ref<number | 'custom'>(1)

const handicapAllowed = computed(() => form.boardSize === 19)
const colors = computed<ColorChoice[]>(() => (form.handicap > 0 ? ['black', 'white'] : ['random', 'black', 'white']))

function setBoard(size: number): void {
  form.boardSize = size
  if (size !== 19) form.handicap = 0
}

function setHandicap(count: number): void {
  form.handicap = count
  // 讓子局必須指定由誰執黑；預設由發出約局的人受讓。
  if (count > 0 && form.color === 'random') form.color = 'black'
}

function setPreset(index: number | 'custom'): void {
  preset.value = index
  if (index !== 'custom') {
    const { minutes, periods, periodSeconds } = presets[index]!
    Object.assign(form, { minutes, periods, periodSeconds })
  }
}

function submit(): void {
  emit('submit', {
    boardSize: form.boardSize,
    handicap: form.handicap,
    color: form.color,
    time: { mainSeconds: Math.round(form.minutes * 60), periods: form.periods, periodSeconds: form.periodSeconds },
  })
}
</script>

<template>
  <AppDialog :title="`約${opponentName}下棋`" @close="emit('close')">
    <form @submit.prevent="submit">
      <fieldset>
        <legend>棋盤</legend>
        <label v-for="size in [9, 13, 19]" :key="size" class="choice">
          <input type="radio" name="board" :value="size" :checked="form.boardSize === size" @change="setBoard(size)" />
          <span>{{ size }} 路</span>
        </label>
      </fieldset>

      <fieldset class="stacked">
        <legend>時限</legend>
        <label v-for="(option, index) in presets" :key="index" class="choice">
          <input type="radio" name="time" :checked="preset === index" @change="setPreset(index)" />
          <span>{{ option.label }}</span>
        </label>
        <label class="choice">
          <input type="radio" name="time" :checked="preset === 'custom'" @change="setPreset('custom')" />
          <span>自訂</span>
        </label>
        <div v-if="preset === 'custom'" class="custom">
          <label class="field">基本分鐘<input v-model.number="form.minutes" type="number" min="0" max="180" required /></label>
          <label class="field">讀秒次數<input v-model.number="form.periods" type="number" min="1" max="10" required /></label>
          <label class="field">每次秒數<input v-model.number="form.periodSeconds" type="number" min="10" max="120" required /></label>
        </div>
      </fieldset>

      <label v-if="handicapAllowed" class="field">
        讓子
        <select :value="form.handicap" name="handicap" @change="setHandicap(Number(($event.target as HTMLSelectElement).value))">
          <option :value="0">不讓子</option>
          <option v-for="count in 8" :key="count" :value="count + 1">讓 {{ count + 1 }} 子</option>
        </select>
      </label>

      <fieldset>
        <legend>{{ form.handicap > 0 ? '你的顏色（黑方受讓）' : '你的顏色' }}</legend>
        <label v-for="color in colors" :key="color" class="choice">
          <input v-model="form.color" type="radio" name="color" :value="color" />
          <span>{{ colorChoiceName[color] }}</span>
        </label>
      </fieldset>

      <div class="actions">
        <button type="button" class="button" @click="emit('close')">取消</button>
        <button type="submit" class="button primary">送出約局</button>
      </div>
    </form>
  </AppDialog>
</template>

<style scoped>
form {
  display: grid;
  gap: 1.1rem;
}

fieldset {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  margin: 0;
  padding: 0;
  border: 0;
}

fieldset.stacked {
  display: grid;
}

legend {
  padding: 0 0 0.35rem;
  font-weight: 600;
}

.choice {
  position: relative;
  display: flex;
  flex: 1;
}

.choice input {
  position: absolute;
  opacity: 0;
}

.choice span {
  display: grid;
  flex: 1;
  place-items: center;
  min-height: 48px;
  padding: 0 0.75rem;
  border: 2px solid var(--slate-deep);
  border-radius: 6px;
  cursor: pointer;
}

.stacked .choice span {
  place-items: center start;
}

.choice input:checked + span {
  border-color: var(--green);
  background: var(--green);
  color: var(--paper);
  font-weight: 600;
}

.choice input:focus-visible + span {
  outline: 3px solid var(--vermilion);
  outline-offset: 2px;
}

.custom {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 0.5rem;
}

.custom input {
  width: 100%;
}

.actions {
  display: grid;
  grid-template-columns: 1fr 2fr;
  gap: 0.75rem;
}
</style>
