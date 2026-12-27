<script setup lang="ts">
import { reactive, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { session } from '../composables/session'
import { ApiError } from '../lib/api'

const route = useRoute()
const router = useRouter()
const form = reactive({ userName: '', password: '' })
const busy = ref(false)
const error = ref(route.query.offline ? '連不上伺服器，請確認伺服器已啟動' : '')

async function submit(): Promise<void> {
  busy.value = true
  error.value = ''
  try {
    await session.login(form.userName.trim(), form.password)
    const next = route.query.next
    // 只接受站內路徑，避免登入後被導向其他網站。
    await router.push(typeof next === 'string' && /^\/(?!\/)/.test(next) ? next : { name: 'lobby' })
  } catch (failure) {
    error.value = failure instanceof ApiError ? failure.message : '登入失敗，請再試一次'
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="login">
    <svg class="corner" viewBox="0 0 6 6" aria-hidden="true">
      <rect width="6" height="6" />
      <path d="M1 1V6M2 1V6M3 1V6M4 1V6M5 1V6M1 1H6M1 2H6M1 3H6M1 4H6M1 5H6" />
      <circle class="black" cx="4" cy="3" r="0.47" />
      <circle class="white" cx="3" cy="4" r="0.47" />
      <circle class="black" cx="4" cy="4" r="0.47" />
      <circle class="white" cx="3" cy="5" r="0.47" />
      <circle class="black" cx="4" cy="5" r="0.47" />
      <circle class="white" cx="3" cy="3" r="0.47" />
      <circle class="black" cx="3" cy="2" r="0.47" />
      <circle class="white" cx="2" cy="2" r="0.47" />
    </svg>
    <form @submit.prevent="submit">
      <h1>圍棋社對弈室</h1>
      <label class="field">帳號<input v-model="form.userName" name="username" autocomplete="username" autocapitalize="none" required /></label>
      <label class="field">密碼<input v-model="form.password" name="password" type="password" autocomplete="current-password" required /></label>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <button class="button primary" :disabled="busy">{{ busy ? '登入中' : '登入' }}</button>
    </form>
  </div>
</template>

<style scoped>
.login {
  display: grid;
  min-height: 100dvh;
}

.corner {
  width: 100%;
  height: 34dvh;
  background: var(--kaya);
}

.corner rect {
  fill: var(--kaya);
}

.corner path {
  fill: none;
  stroke: var(--kaya-line);
  stroke-width: 0.025;
}

.black {
  fill: #0c1210;
}

.white {
  fill: #ffffff;
}

form {
  display: grid;
  align-content: start;
  gap: 1rem;
  width: min(100%, 26rem);
  padding: 1.5rem 1.25rem;
  margin: 0 auto;
}

@media (min-width: 800px) {
  .login {
    grid-template-columns: 100dvh 1fr;
  }

  .corner {
    height: 100dvh;
  }

  form {
    align-content: center;
  }
}

@media (min-width: 800px) and (max-aspect-ratio: 3 / 2) {
  .login {
    grid-template-columns: 1fr 1fr;
  }
}
</style>
