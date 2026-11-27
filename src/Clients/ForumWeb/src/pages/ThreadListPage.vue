<script setup lang="ts">
// The thread list (spec/06 §3): GET /posts, latest activity first.
import { onMounted, ref } from 'vue'
import type { ApiResult } from '../api'
import ErrorText from '../components/ErrorText.vue'
import { api, session, when } from '../forum'
import type { Post } from '../types'

const threads = ref<Post[]>()
const failed = ref<ApiResult>()

onMounted(async () => {
  const result = await api<Post[]>('GET', '/posts')
  if (result.ok) threads.value = result.body
  else failed.value = result
})
</script>

<template>
  <div class="row heading">
    <h1>Threads</h1>
    <RouterLink v-if="session.state.account" :to="{ name: 'new-thread' }" class="button primary">New thread</RouterLink>
  </div>
  <ErrorText :result="failed" />
  <p v-if="threads && !threads.length" class="muted">No threads yet. Start the first one.</p>
  <table v-if="threads?.length" class="threads panel">
    <thead>
      <tr><th>Thread</th><th class="num">Replies</th><th>Last activity</th></tr>
    </thead>
    <tbody>
      <tr v-for="thread in threads" :key="thread.id">
        <td>
          <RouterLink :to="{ name: 'thread', params: { id: thread.id } }" class="title">{{ thread.title }}</RouterLink>
          <div class="muted small">by {{ thread.authorName }}, {{ when(thread.createdAt) }}</div>
        </td>
        <td class="num">{{ thread.replyCount }}</td>
        <td class="muted small">{{ when(thread.lastActivityAt) }}</td>
      </tr>
    </tbody>
  </table>
</template>

<style scoped>
.heading { justify-content: space-between; }
.threads { width: 100%; border-collapse: collapse; padding: 0; overflow: hidden; }
th { text-align: left; font-size: 0.8rem; text-transform: uppercase; letter-spacing: 0.04em; color: var(--muted); padding: 0.6rem 0.9rem; border-bottom: 1px solid var(--line); }
td { padding: 0.7rem 0.9rem; border-bottom: 1px solid var(--line); vertical-align: top; }
tr:last-child td { border-bottom: none; }
.num { text-align: center; width: 6rem; }
.title { font-weight: 600; }
@media (max-width: 560px) { th:nth-child(3), td:nth-child(3) { display: none; } }
</style>
