<script setup lang="ts">
import { onMounted, useTemplateRef } from 'vue'

defineProps<{ title: string }>()
const emit = defineEmits<{ close: [] }>()
const dialog = useTemplateRef('dialog')

onMounted(() => dialog.value?.showModal?.())
</script>

<template>
  <dialog ref="dialog" :aria-label="title" @cancel.prevent="emit('close')" @click.self="emit('close')">
    <div class="body">
      <h2>{{ title }}</h2>
      <slot />
    </div>
  </dialog>
</template>

<style scoped>
dialog {
  width: min(32rem, calc(100vw - 1.5rem));
  max-height: calc(100dvh - 1.5rem);
  padding: 0;
  border: 0;
  border-radius: 6px;
  background: var(--paper);
  color: inherit;
}

dialog::backdrop {
  background: rgb(22 32 29 / 0.6);
}

.body {
  display: grid;
  gap: 1rem;
  padding: 1.25rem;
}
</style>
