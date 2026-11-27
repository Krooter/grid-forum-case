import { describe, expect, it } from 'vitest'
import { createApi, type ApiResult } from './api'

function fakeFetch(status: number, body?: unknown) {
  const calls: { url: string; init: RequestInit }[] = []
  const fetch = (async (url: string, init: RequestInit) => {
    calls.push({ url, init })
    return new Response(body === undefined ? null : JSON.stringify(body), { status })
  }) as unknown as typeof globalThis.fetch
  return { fetch, calls }
}

describe('api()', () => {
  it("sends the session's bearer token and the body as JSON", async () => {
    const { fetch, calls } = fakeFetch(201, { id: 'p1' })
    const api = createApi({ fetch, token: () => 'alice-token' })

    const result = await api('POST', '/posts', { title: 't', content: 'c' })

    const headers = calls[0].init.headers as Record<string, string>
    expect(headers.Authorization).toBe('Bearer alice-token')
    expect(headers['Content-Type']).toBe('application/json')
    expect(calls[0].init.body).toBe('{"title":"t","content":"c"}')
    expect(result).toMatchObject({ ok: true, status: 201, body: { id: 'p1' } })
  })

  it('sends no token when no one is signed in', async () => {
    const { fetch, calls } = fakeFetch(200, [])
    const api = createApi({ fetch, token: () => undefined })

    await api('GET', '/posts')

    expect((calls[0].init.headers as Record<string, string>).Authorization).toBeUndefined()
  })

  it('reads the code of a problem details answer and does not throw on a 409', async () => {
    const { fetch } = fakeFetch(409, { title: 'Conflict', status: 409, detail: 'already reported', code: 'duplicate-report' })
    const api = createApi({ fetch, token: () => 't' })

    expect(await api('POST', '/reports', {})).toMatchObject({ ok: false, status: 409, code: 'duplicate-report', detail: 'already reported' })
  })

  it('tells the session about every answer', async () => {
    const { fetch } = fakeFetch(403, { code: 'account-blocked' })
    const seen: [ApiResult, string, string][] = []
    const api = createApi({ fetch, token: () => 't', onResult: (result, method, path) => seen.push([result, method, path]) })

    await api('POST', '/posts', {})

    expect(seen).toHaveLength(1)
    expect(seen[0][0]).toMatchObject({ status: 403, code: 'account-blocked' })
    expect(seen[0].slice(1)).toEqual(['POST', '/posts'])
  })

  it('answers status 0 and network-error when no answer comes', async () => {
    const fetch = (async () => {
      throw new TypeError('Failed to fetch')
    }) as unknown as typeof globalThis.fetch
    const api = createApi({ fetch, token: () => undefined })

    expect(await api('GET', '/posts')).toMatchObject({ ok: false, status: 0, code: 'network-error' })
  })

  it('reads an empty answer as no body', async () => {
    const { fetch } = fakeFetch(204)
    const api = createApi({ fetch, token: () => 't' })

    expect(await api('DELETE', '/reports/r1')).toMatchObject({ ok: true, status: 204, body: undefined })
  })
})
