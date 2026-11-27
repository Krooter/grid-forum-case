<script setup lang="ts">
// Report a post or a reply (spec/06 §4): the author, the post's or reply's id, and a reason.
import { ref } from 'vue'
import type { ApiResult } from '../api'
import { api } from '../forum'
import ErrorText from './ErrorText.vue'

const props = defineProps<{ authorId: string; contentId: string }>()
const emit = defineEmits<{ done: [] }>()

const open = ref(false)
const reason = ref('')
const sending = ref(false)
const result = ref<ApiResult>()

async function send() {
  sending.value = true
  result.value = await api('POST', '/reports', { reportedUserId: props.authorId, postId: props.contentId, reason: reason.value })
  sending.value = false
  if (result.value.ok) {
    open.value = false
    emit('done')
  }
}
</script>

<template>
  <span class="report">
    <span v-if="result?.ok" class="ok small">Report sent. Follow it in <RouterLink :to="{ name: 'my-reports' }">My reports</RouterLink>.</span>
    <button v-else-if="!open" class="link small" @click="open = true">Report</button>
    <form v-else class="box" @submit.prevent="send">
      <label>Why are you reporting this?
        <input v-model="reason" maxlength="1000" placeholder="For example: spam, insults" autofocus />
      </label>
      <div class="row">
        <button class="primary" type="submit" :disabled="sending">Send report</button>
        <button type="button" @click="open = false">Cancel</button>
      </div>
      <ErrorText :result="result" />
    </form>
  </span>
</template>

<style scoped>
.box { display: flex; flex-direction: column; gap: 0.5rem; margin-top: 0.5rem; padding: 0.75rem; border: 1px solid var(--line); border-radius: 8px; background: var(--bg); }
label { display: flex; flex-direction: column; gap: 0.3rem; }
</style>
