// Reading something again until it is settled (spec/06 §4, §5). The services decide a report and
// apply a block after they answer (D-17), so the page asks again rather than waiting for a push.

export interface PollOptions {
  everyMs: number
  timeoutMs: number
  signal?: AbortSignal
}

export type PollOutcome = 'done' | 'timeout' | 'cancelled'

/**
 * Calls `read`, then again every `everyMs`, until `done` says the value is settled, `timeoutMs`
 * has passed, or `signal` is aborted. The first read is immediate.
 */
export async function pollUntil<T>(
  read: () => Promise<T>,
  done: (value: T) => boolean,
  options: PollOptions,
): Promise<{ outcome: PollOutcome; value?: T }> {
  const deadline = Date.now() + options.timeoutMs
  let value: T | undefined
  for (;;) {
    if (options.signal?.aborted) return { outcome: 'cancelled', value }
    value = await read()
    if (options.signal?.aborted) return { outcome: 'cancelled', value }
    if (done(value)) return { outcome: 'done', value }
    if (Date.now() + options.everyMs > deadline) return { outcome: 'timeout', value }
    if (!(await sleep(options.everyMs, options.signal))) return { outcome: 'cancelled', value }
  }
}

/** Waits; answers false when the signal aborted the wait. */
export function sleep(ms: number, signal?: AbortSignal): Promise<boolean> {
  return new Promise((resolve) => {
    if (signal?.aborted) return resolve(false)
    const timer = setTimeout(() => {
      signal?.removeEventListener('abort', onAbort)
      resolve(true)
    }, ms)
    const onAbort = () => {
      clearTimeout(timer)
      resolve(false)
    }
    signal?.addEventListener('abort', onAbort, { once: true })
  })
}
