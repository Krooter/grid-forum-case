import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { pollUntil } from './polling'

beforeEach(() => vi.useFakeTimers())
afterEach(() => vi.useRealTimers())

describe('pollUntil', () => {
  it('stops when the report is no longer Pending', async () => {
    const statuses = ['Pending', 'Pending', 'Accepted', 'Accepted']
    let reads = 0
    const polling = pollUntil(async () => statuses[reads++], (s) => s !== 'Pending', { everyMs: 1000, timeoutMs: 30_000 })

    await vi.advanceTimersByTimeAsync(5000)

    expect(await polling).toEqual({ outcome: 'done', value: 'Accepted' })
    expect(reads).toBe(3)
  })

  it('stops at the timeout', async () => {
    let reads = 0
    const polling = pollUntil(async () => (reads++, 'Pending'), (s) => s !== 'Pending', { everyMs: 1000, timeoutMs: 3000 })

    await vi.advanceTimersByTimeAsync(10_000)

    expect((await polling).outcome).toBe('timeout')
    expect(reads).toBe(4) // at 0, 1, 2 and 3 seconds
  })

  it('stops when cancelled, without reading again', async () => {
    let reads = 0
    const stop = new AbortController()
    const polling = pollUntil(async () => (reads++, 'Pending'), () => false, { everyMs: 1000, timeoutMs: 30_000, signal: stop.signal })

    await vi.advanceTimersByTimeAsync(1500)
    stop.abort()
    await vi.advanceTimersByTimeAsync(5000)

    expect((await polling).outcome).toBe('cancelled')
    expect(reads).toBe(2)
  })
})
