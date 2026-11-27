<script setup lang="ts">
// A thread (spec/06 §3): the post and its replies, oldest first, and a reply form.
import { onMounted, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import type { ApiResult } from '../api'
import ErrorText from '../components/ErrorText.vue'
import MessageBox from '../components/MessageBox.vue'
import { api, session } from '../forum'
import type { Post, Reply } from '../types'

const props = defineProps<{ id: string }>()
const router = useRouter()

const post = ref<Post>()
const replies = ref<Reply[]>([])
const missing = ref(false)
const failed = ref<ApiResult>()

const answer = ref('')
const sending = ref(false)
const replied = ref<ApiResult>()

async function load() {
  const [postResult, repliesResult] = await Promise.all([
    api<Post>('GET', `/posts/${props.id}`),
    api<Reply[]>('GET', `/posts/${props.id}/replies`),
  ])
  missing.value = postResult.status === 404
  if (postResult.ok) post.value = postResult.body
  else if (!missing.value) failed.value = postResult
  if (repliesResult.ok && repliesResult.body) replies.value = repliesResult.body
}

onMounted(load)
watch(() => props.id, load)

async function sendReply() {
  sending.value = true
  replied.value = await api<Reply>('POST', `/posts/${props.id}/replies`, { content: answer.value })
  sending.value = false
  if (replied.value.ok) {
    answer.value = ''
    await load()
  }
}

async function savePost(text: { title?: string; content: string }, done: (result: ApiResult) => void) {
  const result = await api<Post>('PUT', `/posts/${props.id}`, text)
  if (result.ok) post.value = result.body
  done(result)
}

async function removePost(done: (result: ApiResult) => void) {
  const result = await api('DELETE', `/posts/${props.id}`)
  if (result.ok) await router.push({ name: 'threads' })
  else done(result)
}

async function saveReply(reply: Reply, text: { content: string }, done: (result: ApiResult) => void) {
  const result = await api<Reply>('PUT', `/replies/${reply.id}`, text)
  if (result.ok && result.body) replies.value = replies.value.map((r) => (r.id === reply.id ? result.body! : r))
  done(result)
}

async function removeReply(reply: Reply, done: (result: ApiResult) => void) {
  const result = await api('DELETE', `/replies/${reply.id}`)
  if (result.ok) replies.value = replies.value.filter((r) => r.id !== reply.id)
  else done(result)
}
</script>

<template>
  <p class="crumbs small"><RouterLink to="/">Threads</RouterLink> ›</p>
  <p v-if="missing" class="panel">This thread no longer exists.</p>
  <ErrorText :result="failed" />
  <template v-if="post">
    <h1>{{ post.title }}</h1>
    <MessageBox
      v-bind="post"
      @save="(text, done) => savePost(text, done)"
      @remove="removePost"
    />
    <h2 class="muted small replies-heading">{{ replies.length }} {{ replies.length === 1 ? 'reply' : 'replies' }}</h2>
    <MessageBox
      v-for="reply in replies"
      :key="reply.id"
      v-bind="reply"
      @save="(text, done) => saveReply(reply, { content: text.content }, done)"
      @remove="(done) => removeReply(reply, done)"
    />
    <form v-if="session.state.account" class="panel form" @submit.prevent="sendReply">
      <label>Your reply <textarea v-model="answer" rows="4" maxlength="5000" required /></label>
      <div class="row"><button class="primary" type="submit" :disabled="sending">Reply</button></div>
      <ErrorText :result="replied" />
    </form>
    <p v-else class="panel muted">
      <RouterLink :to="{ name: 'login', query: { next: `/threads/${post.id}` } }">Sign in</RouterLink> to reply.
    </p>
  </template>
</template>

<style scoped>
.crumbs { margin: 0 0 0.25rem; }
.replies-heading { margin: 1.25rem 0 0.5rem; text-transform: uppercase; letter-spacing: 0.04em; }
</style>
