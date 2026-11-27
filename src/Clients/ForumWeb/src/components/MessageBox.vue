<script setup lang="ts">
// One message of a thread, the opening post or a reply (spec/06 §3, §4): who wrote it and when,
// the text, and the actions the signed-in user may take on it.
import { computed, ref } from 'vue'
import type { ApiResult } from '../api'
import { session, when } from '../forum'
import ErrorText from './ErrorText.vue'
import ReportForm from './ReportForm.vue'

// The post's or reply's other fields are passed with v-bind too; they aren't HTML attributes.
defineOptions({ inheritAttrs: false })

const props = defineProps<{
  id: string
  authorId: string
  authorName: string
  content: string
  createdAt: string
  updatedAt: string
  authorBlocked: boolean
  /** The opening post has a title to edit too. */
  title?: string
}>()
const emit = defineEmits<{
  save: [text: { title?: string; content: string }, done: (result: ApiResult) => void]
  remove: [done: (result: ApiResult) => void]
}>()

const mine = computed(() => session.state.account?.id === props.authorId)
const canDelete = computed(() => mine.value || session.isSupport())
const canReport = computed(() => !!session.state.account && !mine.value)

const editing = ref(false)
const draft = ref({ title: '', content: '' })
const result = ref<ApiResult>()

function edit() {
  draft.value = { title: props.title ?? '', content: props.content }
  result.value = undefined
  editing.value = true
}

function save() {
  const text = props.title === undefined ? { content: draft.value.content } : { ...draft.value }
  emit('save', text, (answer) => {
    result.value = answer
    if (answer.ok) editing.value = false
  })
}

function remove() {
  if (!confirm(props.title === undefined ? 'Delete this reply?' : 'Delete this thread and all its replies?')) return
  emit('remove', (answer) => (result.value = answer))
}
</script>

<template>
  <article class="message panel">
    <aside class="author">
      <strong>{{ authorName }}</strong>
      <span v-if="authorBlocked" class="bad small">blocked</span>
    </aside>
    <div class="body">
      <div class="meta muted small">
        {{ when(createdAt) }}<span v-if="updatedAt !== createdAt"> · edited</span>
      </div>
      <form v-if="editing" class="form" @submit.prevent="save">
        <input v-if="title !== undefined" v-model="draft.title" maxlength="200" required />
        <textarea v-model="draft.content" rows="6" maxlength="5000" required />
        <div class="row">
          <button class="primary" type="submit">Save</button>
          <button type="button" @click="editing = false">Cancel</button>
        </div>
      </form>
      <p v-else class="text">{{ content }}</p>
      <div class="row actions">
        <button v-if="mine && !editing" class="link small" @click="edit">Edit</button>
        <button v-if="canDelete && !editing" class="link small" @click="remove">Delete</button>
        <ReportForm v-if="canReport" :author-id="authorId" :content-id="id" />
      </div>
      <ErrorText :result="result" />
    </div>
  </article>
</template>

<style scoped>
.message { display: grid; grid-template-columns: 9rem minmax(0, 1fr); gap: 1rem; margin-bottom: 0.75rem; }
.author { display: flex; flex-direction: column; gap: 0.2rem; border-right: 1px solid var(--line); padding-right: 0.75rem; overflow-wrap: anywhere; }
.text { white-space: pre-wrap; overflow-wrap: anywhere; margin: 0.4rem 0 0.6rem; }
.actions { gap: 0.9rem; }
@media (max-width: 560px) {
  .message { grid-template-columns: minmax(0, 1fr); }
  .author { flex-direction: row; border-right: none; border-bottom: 1px solid var(--line); padding: 0 0 0.4rem; }
}
</style>
