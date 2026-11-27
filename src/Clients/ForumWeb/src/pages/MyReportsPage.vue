<script setup lang="ts">
// My reports (spec/06 §4): GET /reports/mine, read again every two seconds while one is pending.
import { onMounted, onUnmounted, ref } from 'vue'
import type { ApiResult } from '../api'
import ErrorText from '../components/ErrorText.vue'
import { api, when } from '../forum'
import { pollUntil } from '../polling'
import { canWithdraw, statusText } from '../reportText'
import type { Account, Report } from '../types'
import { loadAccounts, nameOf } from '../users'

const reports = ref<Report[]>()
const accounts = ref(new Map<string, Account>())
const failed = ref<ApiResult>()
const withdrawn = ref<Record<string, ApiResult>>({})
const stop = new AbortController()

async function read(): Promise<Report[]> {
  const result = await api<Report[]>('GET', '/reports/mine')
  if (result.ok && result.body) reports.value = result.body
  else failed.value = result
  return reports.value ?? []
}

async function watch() {
  await pollUntil(read, (list) => !list.some((report) => report.status === 'Pending'), { everyMs: 2000, timeoutMs: 120_000, signal: stop.signal })
}

onMounted(async () => {
  accounts.value = await loadAccounts(api)
  await watch()
})
onUnmounted(() => stop.abort())

async function withdraw(report: Report) {
  if (!confirm('Withdraw this report?')) return
  const result = await api('DELETE', `/reports/${report.id}`)
  withdrawn.value[report.id] = result
  if (result.ok) await read()
}

const tone = (report: Report) => ({ Pending: 'warn', Accepted: 'ok', Rejected: 'bad' })[report.status as string] ?? 'muted'
</script>

<template>
  <h1>My reports</h1>
  <ErrorText :result="failed" />
  <p v-if="reports && !reports.length" class="muted">You haven't reported anyone.</p>
  <div v-for="report in reports" :key="report.id" class="panel report">
    <div class="row">
      <strong>{{ nameOf(accounts, report.reportedUserId) }}</strong>
      <span class="muted small">{{ when(report.createdAt) }}</span>
      <span class="status" :class="tone(report)">{{ statusText(report) }}</span>
    </div>
    <p class="reason">“{{ report.reason }}”</p>
    <div class="row">
      <button v-if="canWithdraw(report)" class="link small" @click="withdraw(report)">Withdraw</button>
    </div>
    <ErrorText :result="withdrawn[report.id]" />
  </div>
</template>

<style scoped>
.report { margin-bottom: 0.75rem; }
.status { margin-left: auto; font-weight: 600; }
.reason { margin: 0.4rem 0; }
</style>
