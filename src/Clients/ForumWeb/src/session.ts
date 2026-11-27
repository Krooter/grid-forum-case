// The signed-in user (spec/06 §2, D-25): the account and its token, kept in the tab's session
// storage so a reload keeps it and closing the tab ends it. One reactive object, no store library.
import { reactive } from 'vue'
import type { Api, ApiResult } from './api'
import type { Account, LoginAnswer } from './types'

export const STORAGE_KEY = 'forum.session'

/** The part of the Storage API the session uses, so a test can hand it a fake. */
export interface SessionStorage {
  getItem(key: string): string | null
  setItem(key: string, value: string): void
  removeItem(key: string): void
}

export interface SessionState {
  account: Account | null
  token: string | null
  /** Set by a 403 account-blocked; shown as a notice until the next sign-in (spec/06 §5). */
  blocked: boolean
}

export interface Session {
  state: SessionState
  isSupport(): boolean
  signIn(api: Api, username: string, password: string): Promise<ApiResult<LoginAnswer>>
  signOut(): void
  /** What a call's answer means for the session: a 401 ends it, a 403 account-blocked ends it with the notice. */
  observe(result: ApiResult): 'signed-out' | 'blocked' | undefined
}

export function createSession(storage: SessionStorage | undefined): Session {
  const state = reactive<SessionState>({ account: null, token: null, blocked: false, ...restore(storage) })

  function save() {
    try {
      if (state.account && state.token) storage?.setItem(STORAGE_KEY, JSON.stringify({ account: state.account, token: state.token }))
      else storage?.removeItem(STORAGE_KEY)
    } catch {
      // Storage refused (a private window): the session lives in memory until the tab closes.
    }
  }

  function signOut() {
    state.account = null
    state.token = null
    save()
  }

  return {
    state,
    isSupport: () => state.account?.role === 'support',
    async signIn(api, username, password) {
      const result = await api<LoginAnswer>('POST', '/auth/login', { username, password })
      if (result.ok && result.body) {
        state.account = result.body.user
        state.token = result.body.accessToken
        state.blocked = false
        save()
      }
      return result
    },
    signOut,
    observe(result) {
      if (result.status === 403 && result.code === 'account-blocked') {
        state.blocked = true
        signOut()
        return 'blocked'
      }
      if (result.status === 401 && state.token) {
        signOut()
        return 'signed-out'
      }
      return undefined
    },
  }
}

function restore(storage: SessionStorage | undefined): Partial<SessionState> {
  try {
    const saved = storage?.getItem(STORAGE_KEY)
    if (!saved) return {}
    const { account, token } = JSON.parse(saved) as { account?: Account; token?: string }
    return account && token ? { account, token } : {}
  } catch {
    return {}
  }
}
