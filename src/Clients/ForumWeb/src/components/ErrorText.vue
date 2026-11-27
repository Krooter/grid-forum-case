<script setup lang="ts">
// A refused action, as a sentence next to it (spec/06 §7).
import { computed } from 'vue'
import type { ApiResult } from '../api'
import { refusal } from '../errors'

const props = defineProps<{ result?: ApiResult }>()
const text = computed(() => (props.result ? refusal(props.result) : undefined))
</script>

<template>
  <p v-if="text" class="error" role="alert">{{ text }}</p>
</template>

<style scoped>
.error { color: var(--bad); margin: 0.4rem 0 0; font-size: 0.92em; }
</style>
