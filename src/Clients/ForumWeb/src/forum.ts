// The client's one session, its call function and its router, wired together (spec/06, D-25).
import { createRouter, createWebHashHistory } from 'vue-router'
import { createApi } from './api'
import { guard, type PageAccess } from './guard'
import { createSession } from './session'

function sessionStorageOrNothing(): Storage | undefined {
  try {
    return window.sessionStorage
  } catch {
    return undefined // storage blocked: the session lives in memory (spec/06 §2)
  }
}

export const session = createSession(sessionStorageOrNothing())

export const api = createApi({
  fetch: (input, init) => fetch(input, init),
  token: () => session.state.token ?? undefined,
  onResult: (result) => {
    // A 401 ends the session and opens Sign in; a block ends it with the notice (spec/06 §2, §5).
    if (session.observe(result) === 'signed-out') void router.push({ name: 'login', query: { next: router.currentRoute.value.fullPath } })
  },
})

declare module 'vue-router' {
  interface RouteMeta extends PageAccess {
    title?: string
  }
}

export const router = createRouter({
  // Hash addresses never reach the gateway, so no page path can collide with an API path (D-25).
  history: createWebHashHistory(),
  routes: [
    { path: '/', name: 'threads', component: () => import('./pages/ThreadListPage.vue') },
    { path: '/threads/new', name: 'new-thread', component: () => import('./pages/NewThreadPage.vue'), meta: { signedIn: true } },
    { path: '/threads/:id', name: 'thread', component: () => import('./pages/ThreadPage.vue'), props: true },
    { path: '/login', name: 'login', component: () => import('./pages/LoginPage.vue') },
    { path: '/register', name: 'register', component: () => import('./pages/RegisterPage.vue') },
    { path: '/my-reports', name: 'my-reports', component: () => import('./pages/MyReportsPage.vue'), meta: { signedIn: true } },
    { path: '/support', name: 'support', component: () => import('./pages/SupportPage.vue'), meta: { support: true } },
    { path: '/support-only', name: 'support-only', component: () => import('./pages/SupportOnlyPage.vue') },
    { path: '/:rest(.*)', redirect: '/' },
  ],
})

router.beforeEach((to) => {
  switch (guard(to.meta, session.state.account?.role)) {
    case 'sign-in':
      return { name: 'login', query: { next: to.fullPath } }
    case 'support-only':
      return { name: 'support-only' }
    default:
      return true
  }
})

/** "3 minutes ago" for the last day, a date after that. */
export function when(iso: string): string {
  const at = new Date(iso)
  const seconds = Math.round((Date.now() - at.getTime()) / 1000)
  if (seconds < 60) return 'just now'
  if (seconds < 3600) return `${Math.floor(seconds / 60)} min ago`
  if (seconds < 86400) return `${Math.floor(seconds / 3600)} h ago`
  return at.toLocaleDateString(undefined, { year: 'numeric', month: 'short', day: 'numeric' })
}
