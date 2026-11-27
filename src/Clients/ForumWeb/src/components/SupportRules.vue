<script setup lang="ts">
// The forum rules, for support (spec/06 §6): read, add, edit, switch on or off, delete.
import { onMounted, reactive, ref } from 'vue'
import type { ApiResult } from '../api'
import { api } from '../forum'
import type { Rule } from '../types'
import ErrorText from './ErrorText.vue'

const rules = ref<Rule[]>()
const failed = ref<ApiResult>()
/** The rule being added or edited. */
const form = reactive({ open: false, isNew: true, code: '', title: '', description: '', keywords: '', active: true })
const saved = ref<ApiResult>()
const actions = ref<Record<string, ApiResult>>({})

async function load() {
  const result = await api<Rule[]>('GET', '/rules')
  if (result.ok && result.body) rules.value = result.body
  else failed.value = result
}

onMounted(load)

function open(rule?: Rule) {
  Object.assign(form, rule
    ? { open: true, isNew: false, code: rule.code, title: rule.title, description: rule.description, keywords: rule.keywords.join(', '), active: rule.active }
    : { open: true, isNew: true, code: '', title: '', description: '', keywords: '', active: true })
  saved.value = undefined
}

async function save() {
  const rule = {
    title: form.title,
    description: form.description,
    keywords: form.keywords.split(',').map((k) => k.trim()).filter(Boolean),
    active: form.active,
  }
  saved.value = form.isNew
    ? await api('POST', '/rules', { code: form.code.trim(), ...rule })
    : await api('PUT', `/rules/${encodeURIComponent(form.code)}`, rule)
  if (saved.value.ok) {
    form.open = false
    await load()
  }
}

async function toggle(rule: Rule) {
  const { code, ...rest } = rule
  actions.value[code] = await api('PUT', `/rules/${encodeURIComponent(code)}`, { ...rest, active: !rule.active })
  await load()
}

async function remove(rule: Rule) {
  if (!confirm(`Delete the rule ${rule.code}?`)) return
  actions.value[rule.code] = await api('DELETE', `/rules/${encodeURIComponent(rule.code)}`)
  await load()
}
</script>

<template>
  <ErrorText :result="failed" />
  <div class="row bar"><button class="primary" @click="open()">Add a rule</button></div>
  <form v-if="form.open" class="panel form" @submit.prevent="save">
    <label>Code <input v-model="form.code" :disabled="!form.isNew" maxlength="64" required /></label>
    <label>Title <input v-model="form.title" maxlength="200" required /></label>
    <label>Description <textarea v-model="form.description" rows="3" maxlength="2000" required /></label>
    <label>Keywords, separated by commas <input v-model="form.keywords" /></label>
    <label class="check"><input v-model="form.active" type="checkbox" /> Active</label>
    <div class="row">
      <button class="primary" type="submit">{{ form.isNew ? 'Add' : 'Save' }}</button>
      <button type="button" @click="form.open = false">Cancel</button>
    </div>
    <ErrorText :result="saved" />
  </form>
  <div v-for="rule in rules" :key="rule.code" class="panel rule" :class="{ off: !rule.active }">
    <div class="row">
      <strong>{{ rule.code }}</strong>
      <span>{{ rule.title }}</span>
      <span class="small" :class="rule.active ? 'ok' : 'muted'">{{ rule.active ? 'active' : 'off' }}</span>
      <span class="row actions">
        <button class="link small" @click="open(rule)">Edit</button>
        <button class="link small" @click="toggle(rule)">{{ rule.active ? 'Switch off' : 'Switch on' }}</button>
        <button class="link small" @click="remove(rule)">Delete</button>
      </span>
    </div>
    <p class="small">{{ rule.description }}</p>
    <p v-if="rule.keywords.length" class="muted small">Keywords: {{ rule.keywords.join(', ') }}</p>
    <ErrorText :result="actions[rule.code]" />
  </div>
</template>

<style scoped>
.bar { margin-bottom: 0.75rem; }
.rule { margin-bottom: 0.75rem; }
.rule.off { opacity: 0.7; }
.rule p { margin: 0.35rem 0 0; }
.actions { margin-left: auto; gap: 0.9rem; }
.check { flex-direction: row; align-items: center; gap: 0.4rem; }
.check input { width: auto; }
</style>
