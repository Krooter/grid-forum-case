<script setup lang="ts">
// Sign in (spec/06 §2). A blocked account is told so (§5).
import { reactive, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import type { ApiResult } from '../api'
import ErrorText from '../components/ErrorText.vue'
import { api, session } from '../forum'

const route = useRoute()
const router = useRouter()
const form = reactive({ username: '', password: '' })
const sending = ref(false)
const result = ref<ApiResult>()

async function submit() {
  sending.value = true
  result.value = await session.signIn(api, form.username.trim(), form.password)
  sending.value = false
  if (result.value.ok) await router.push(typeof route.query.next === 'string' ? route.query.next : '/')
}
</script>

<template>
  <h1>Sign in</h1>
  <form class="panel form narrow" @submit.prevent="submit">
    <label>Username <input v-model="form.username" autocomplete="username" required /></label>
    <label>Password <input v-model="form.password" type="password" autocomplete="current-password" required /></label>
    <div class="row">
      <button class="primary" type="submit" :disabled="sending">Sign in</button>
      <span class="muted">No account? <RouterLink :to="{ name: 'register' }">Register</RouterLink></span>
    </div>
    <ErrorText :result="result" />
  </form>
</template>
