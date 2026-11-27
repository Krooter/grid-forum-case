<script setup lang="ts">
// The reported users, for support (spec/06 §6): accepted reports out of the threshold, the account, Unblock.
import { onMounted, onUnmounted, ref } from 'vue'
import type { ApiResult } from '../api'
import { api } from '../forum'
import { pollUntil } from '../polling'
import type { Account, ReportedUser } from '../types'
import { loadAccounts } from '../users'
import ErrorText from './ErrorText.vue'

const users = ref<ReportedUser[]>()
const accounts = ref(new Map<string, Account>())
const failed = ref<ApiResult>()
const actions = ref<Record<string, ApiResult>>({})
const stop = new AbortController()
onUnmounted(() => stop.abort())

async function load() {
  const [list, known] = await Promise.all([api<ReportedUser[]>('GET', '/reported-users'), loadAccounts(api)])
  accounts.value = known
  if (list.ok && list.body) users.value = list.body
  else failed.value = list
}

onMounted(load)

async function unblock(user: ReportedUser) {
  const result = await api<Account>('POST', `/users/${user.userId}/unblock`)
  actions.value[user.userId] = result
  if (!result.ok) return
  // users-service lifts the block at once; reports-service resets the count when UserUnblocked
  // reaches it, a moment later (spec/04 §4). Read again until it has.
  await pollUntil(
    async () => (await load(), users.value?.find((u) => u.userId === user.userId)),
    (read) => !read || read.acceptedReports === 0,
    { everyMs: 500, timeoutMs: 5000, signal: stop.signal },
  )
}
</script>

<template>
  <ErrorText :result="failed" />
  <p v-if="users && !users.length" class="muted">No user has an accepted report.</p>
  <table v-if="users?.length" class="panel list">
    <thead><tr><th>User</th><th>Accepted reports</th><th>Account</th><th /></tr></thead>
    <tbody>
      <tr v-for="user in users" :key="user.userId">
        <td>{{ accounts.get(user.userId)?.displayName ?? user.userId }}</td>
        <td>
          <span class="marks" :aria-label="`${user.acceptedReports} of ${user.threshold}`">
            <span v-for="i in Math.max(user.threshold, user.acceptedReports)" :key="i" class="mark" :class="{ filled: i <= user.acceptedReports }" />
          </span>
          {{ user.acceptedReports }} / {{ user.threshold }}
        </td>
        <td>
          <template v-if="accounts.get(user.userId)?.status === 'Blocked'">
            <strong class="bad">Blocked</strong>
            <div class="muted small">{{ accounts.get(user.userId)?.blockedReason }}</div>
          </template>
          <span v-else class="ok">Active</span>
        </td>
        <td>
          <button v-if="accounts.get(user.userId)?.status === 'Blocked'" @click="unblock(user)">Unblock</button>
          <ErrorText :result="actions[user.userId]" />
        </td>
      </tr>
    </tbody>
  </table>
</template>

<style scoped>
.list { width: 100%; border-collapse: collapse; padding: 0; }
th, td { text-align: left; padding: 0.6rem 0.9rem; border-bottom: 1px solid var(--line); vertical-align: top; }
th { font-size: 0.8rem; text-transform: uppercase; color: var(--muted); }
.marks { display: inline-flex; gap: 0.2rem; margin-right: 0.4rem; vertical-align: middle; }
.mark { width: 0.8rem; height: 0.8rem; border-radius: 50%; border: 2px solid var(--muted); }
.mark.filled { background: var(--bad); border-color: var(--bad); }
</style>
