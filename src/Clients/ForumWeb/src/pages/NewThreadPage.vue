<script setup lang="ts">
// Starting a thread (spec/06 §3): POST /posts, then the thread opens.
import { reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import type { ApiResult } from '../api'
import ErrorText from '../components/ErrorText.vue'
import { api } from '../forum'
import type { Post } from '../types'

const router = useRouter()
const form = reactive({ title: '', content: '' })
const sending = ref(false)
const result = ref<ApiResult>()

async function submit() {
  sending.value = true
  const answer = await api<Post>('POST', '/posts', form)
  sending.value = false
  if (answer.ok && answer.body) await router.push({ name: 'thread', params: { id: answer.body.id } })
  else result.value = answer
}
</script>

<template>
  <h1>New thread</h1>
  <form class="panel form" @submit.prevent="submit">
    <label>Title <input v-model="form.title" maxlength="200" required /></label>
    <label>Text <textarea v-model="form.content" rows="8" maxlength="5000" required /></label>
    <div class="row">
      <button class="primary" type="submit" :disabled="sending">Post thread</button>
      <RouterLink to="/">Cancel</RouterLink>
    </div>
    <ErrorText :result="result" />
  </form>
</template>
