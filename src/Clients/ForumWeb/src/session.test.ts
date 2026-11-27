import { describe, expect, it } from 'vitest'
import type { Api, ApiResult } from './api'
import { STORAGE_KEY, createSession, type SessionStorage } from './session'
import type { Account } from './types'

const account: Account = { id: 'u1', username: 'clara', displayName: 'Clara', role: 'user', status: 'Active', blockedReason: null, blockedAt: null }

function fakeStorage(initial: Record<string, string> = {}): SessionStorage & { items: Record<string, string> } {
  const items = { ...initial }
  return {
    items,
    getItem: (key) => items[key] ?? null,
    setItem: (key, value) => void (items[key] = value),
    removeItem: (key) => void delete items[key],
  }
}

const loginApi = ((async () => ({ ok: true, status: 200, body: { accessToken: 'tok', expiresIn: 3600, user: account } })) as unknown) as Api

describe('the session', () => {
  it('is stored on sign-in and restored by a new session from the same storage', async () => {
    const storage = fakeStorage()
    await createSession(storage).signIn(loginApi, 'clara', 'pw')

    const restored = createSession(storage)

    expect(restored.state.account?.username).toBe('clara')
    expect(restored.state.token).toBe('tok')
  })

  it('is cleared on sign-out', async () => {
    const storage = fakeStorage()
    const session = createSession(storage)
    await session.signIn(loginApi, 'clara', 'pw')

    session.signOut()

    expect(session.state.account).toBeNull()
    expect(storage.items[STORAGE_KEY]).toBeUndefined()
  })

  it('ends on a 401 and says so', async () => {
    const session = createSession(fakeStorage())
    await session.signIn(loginApi, 'clara', 'pw')

    expect(session.observe({ ok: false, status: 401, body: undefined })).toBe('signed-out')
    expect(session.state.token).toBeNull()
  })

  it('ends on account-blocked and keeps the notice until the next sign-in', async () => {
    const session = createSession(fakeStorage())
    await session.signIn(loginApi, 'clara', 'pw')

    expect(session.observe({ ok: false, status: 403, body: undefined, code: 'account-blocked' })).toBe('blocked')
    expect(session.state).toMatchObject({ account: null, blocked: true })

    await session.signIn(loginApi, 'clara', 'pw')
    expect(session.state.blocked).toBe(false)
  })

  it('ignores other refusals', async () => {
    const session = createSession(fakeStorage())
    await session.signIn(loginApi, 'clara', 'pw')
    const refused: ApiResult = { ok: false, status: 403, body: undefined, code: 'not-allowed' }

    expect(session.observe(refused)).toBeUndefined()
    expect(session.state.token).toBe('tok')
  })

  it('does not sign in on a refused sign-in', async () => {
    const refusing = ((async () => ({ ok: false, status: 401, body: undefined, code: 'invalid-credentials' })) as unknown) as Api
    const session = createSession(fakeStorage())

    await session.signIn(refusing, 'clara', 'wrong')

    expect(session.state.account).toBeNull()
  })

  it('starts signed out when the storage holds nothing usable', () => {
    expect(createSession(fakeStorage({ [STORAGE_KEY]: 'not json' })).state.account).toBeNull()
    expect(createSession(undefined).state.account).toBeNull()
  })
})
