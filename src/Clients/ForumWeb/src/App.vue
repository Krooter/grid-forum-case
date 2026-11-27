<script setup lang="ts">
// The frame of every page: the header and the blocked notice (spec/06 §2, §5).
import { useRouter } from 'vue-router'
import { session } from './forum'

const router = useRouter()

function signOut() {
  session.signOut()
  void router.push({ name: 'threads' })
}
</script>

<template>
  <header class="topbar">
    <div class="wrap row">
      <RouterLink to="/" class="brand">Forum</RouterLink>
      <nav class="row">
        <template v-if="session.state.account">
          <RouterLink :to="{ name: 'new-thread' }">New thread</RouterLink>
          <RouterLink :to="{ name: 'my-reports' }">My reports</RouterLink>
          <RouterLink v-if="session.isSupport()" :to="{ name: 'support' }">Support</RouterLink>
          <span class="who">{{ session.state.account.displayName }}</span>
          <button class="link" @click="signOut">Sign out</button>
        </template>
        <template v-else>
          <RouterLink :to="{ name: 'login' }">Sign in</RouterLink>
          <RouterLink :to="{ name: 'register' }">Register</RouterLink>
        </template>
      </nav>
    </div>
  </header>
  <main class="wrap">
    <div v-if="session.state.blocked" class="notice bad" role="alert">
      Your account is blocked. You can still read the forum, but you can't sign in or write.
      <button class="link" @click="session.state.blocked = false">Dismiss</button>
    </div>
    <RouterView />
  </main>
</template>

<style scoped>
.topbar { background: var(--header); color: #fff; margin-bottom: 1.25rem; }
.topbar .wrap { justify-content: space-between; padding-top: 0.7rem; padding-bottom: 0.7rem; }
.topbar a, .topbar .link { color: #fff; }
.brand { font-weight: 700; font-size: 1.2rem; text-decoration: none; }
nav { gap: 1rem; }
.who { opacity: 0.85; }
.notice { border: 1px solid currentColor; border-radius: 8px; padding: 0.6rem 0.9rem; margin-bottom: 1rem; background: var(--panel); }
</style>
