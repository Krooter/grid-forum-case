<script setup lang="ts">
// Register, then sign in (spec/06 §2): POST /users, POST /auth/login.
import { reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import type { ApiResult } from '../api'
import ErrorText from '../components/ErrorText.vue'
import { api, session } from '../forum'

const router = useRouter()
const form = reactive({ username: '', displayName: '', password: '' })
const sending = ref(false)
const result = ref<ApiResult>()

async function submit() {
  sending.value = true
  const username = form.username.trim()
  result.value = await api('POST', '/users', { username, displayName: form.displayName, password: form.password })
  if (result.value.ok) result.value = await session.signIn(api, username, form.password)
  sending.value = false
  if (result.value.ok) await router.push('/')
}
</script>

<template>
  <h1>Register</h1>
  <form class="panel form narrow" @submit.prevent="submit">
    <label>Username <input v-model="form.username" autocomplete="username" required />
      <span class="muted small">3 to 32 characters: a-z, 0-9, _ and -</span>
    </label>
    <label>Display name <input v-model="form.displayName" placeholder="Optional: your posts show your username" /></label>
    <label>Password <input v-model="form.password" type="password" autocomplete="new-password" minlength="8" required />
      <span class="muted small">At least 8 characters</span>
    </label>
    <div class="row">
      <button class="primary" type="submit" :disabled="sending">Register</button>
      <span class="muted">Have an account? <RouterLink :to="{ name: 'login' }">Sign in</RouterLink></span>
    </div>
    <ErrorText :result="result" />
  </form>
</template>
