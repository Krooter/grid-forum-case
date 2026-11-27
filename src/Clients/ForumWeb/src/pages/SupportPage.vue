<script setup lang="ts">
// The support area (spec/06 §6): reports, reported users, rules.
import { ref } from 'vue'
import SupportReports from '../components/SupportReports.vue'
import SupportRules from '../components/SupportRules.vue'
import SupportUsers from '../components/SupportUsers.vue'

const tabs = { reports: 'Reports', users: 'Reported users', rules: 'Rules' } as const
const tab = ref<keyof typeof tabs>('reports')
</script>

<template>
  <h1>Support</h1>
  <div class="tabs row" role="tablist">
    <button v-for="(label, key) in tabs" :key="key" role="tab" :aria-selected="tab === key" :class="{ primary: tab === key }" @click="tab = key">
      {{ label }}
    </button>
  </div>
  <SupportReports v-if="tab === 'reports'" />
  <SupportUsers v-else-if="tab === 'users'" />
  <SupportRules v-else />
</template>

<style scoped>
.tabs { margin-bottom: 1rem; }
</style>
