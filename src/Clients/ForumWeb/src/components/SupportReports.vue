<script setup lang="ts">
// Every report, for support (spec/06 §6): who, what was reported, the status and the verdict.
import { onMounted, ref, watch } from 'vue'
import type { ApiResult } from '../api'
import { api, when } from '../forum'
import { statusText } from '../reportText'
import type { Account, Assessment, Post, Reply, Report, ReportStatus } from '../types'
import { loadAccounts, nameOf } from '../users'
import ErrorText from './ErrorText.vue'

interface Row {
  report: Report
  /** The reported text: a post's title and content, or a reply's content; null when it is gone. */
  content: { title?: string; text: string; threadId: string } | null
  assessment?: Assessment | 'none'
}

const statuses: (ReportStatus | '')[] = ['', 'Pending', 'Accepted', 'Rejected', 'Withdrawn', 'Resolved']
const status = ref<ReportStatus | ''>('')
const rows = ref<Row[]>()
const accounts = ref(new Map<string, Account>())
const failed = ref<ApiResult>()

/** The post with that id, or else the reply (D-24: a report's postId names either). */
async function contentOf(id: string): Promise<Row['content']> {
  const post = await api<Post>('GET', `/posts/${id}`)
  if (post.ok && post.body) return { title: post.body.title, text: post.body.content, threadId: post.body.id }
  const reply = await api<Reply>('GET', `/replies/${id}`)
  return reply.ok && reply.body ? { text: reply.body.content, threadId: reply.body.postId } : null
}

async function assessmentOf(report: Report): Promise<Row['assessment']> {
  if (report.status === 'Pending') return undefined
  const result = await api<Assessment>('GET', `/assessments/${report.id}`)
  return result.ok ? result.body : result.status === 404 ? 'none' : undefined
}

async function load() {
  const result = await api<Report[]>('GET', status.value ? `/reports?status=${status.value}` : '/reports')
  if (!result.ok || !result.body) {
    failed.value = result
    return
  }
  failed.value = undefined
  rows.value = await Promise.all(
    result.body.map(async (report) => ({ report, content: await contentOf(report.postId), assessment: await assessmentOf(report) })),
  )
}

onMounted(async () => {
  accounts.value = await loadAccounts(api)
  await load()
})
watch(status, load)
</script>

<template>
  <div class="row filter">
    <label>Status
      <select v-model="status">
        <option v-for="s in statuses" :key="s" :value="s">{{ s || 'all' }}</option>
      </select>
    </label>
    <button @click="load">Refresh</button>
  </div>
  <ErrorText :result="failed" />
  <p v-if="rows && !rows.length" class="muted">No reports.</p>
  <div v-for="row in rows" :key="row.report.id" class="panel item">
    <div class="row">
      <span><strong>{{ nameOf(accounts, row.report.reporterId) }}</strong> reported <strong>{{ nameOf(accounts, row.report.reportedUserId) }}</strong></span>
      <span class="muted small">{{ when(row.report.createdAt) }}</span>
      <span class="status">{{ statusText(row.report) }}</span>
    </div>
    <p class="reason">Reason: “{{ row.report.reason }}”</p>
    <blockquote v-if="row.content">
      <RouterLink :to="{ name: 'thread', params: { id: row.content.threadId } }">{{ row.content.title ?? 'A reply' }}</RouterLink>
      <div class="quoted">{{ row.content.text }}</div>
    </blockquote>
    <p v-else class="muted small">The reported post or reply has been deleted.</p>
    <p v-if="row.assessment === 'none'" class="muted small">Not assessed.</p>
    <p v-else-if="row.assessment" class="small">
      <strong :class="row.assessment.isViolation ? 'bad' : 'ok'">
        {{ row.assessment.isViolation ? `Breaks rule ${row.assessment.ruleCode}` : 'Breaks no rule' }}
      </strong>
      <span class="muted"> · assessed by {{ row.assessment.assessor }}: {{ row.assessment.rationale }}</span>
    </p>
  </div>
</template>

<style scoped>
.filter { margin-bottom: 0.75rem; }
.filter label { display: flex; gap: 0.4rem; align-items: center; }
.item { margin-bottom: 0.75rem; }
.status { margin-left: auto; font-weight: 600; }
.reason { margin: 0.4rem 0; }
blockquote { margin: 0.4rem 0; padding: 0.5rem 0.75rem; border-left: 3px solid var(--line); background: var(--bg); border-radius: 4px; }
.quoted { white-space: pre-wrap; overflow-wrap: anywhere; margin-top: 0.25rem; }
</style>
