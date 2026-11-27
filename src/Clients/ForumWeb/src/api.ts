// The one function every call of the client goes through (spec/06 §7). It adds the session's token,
// sends and reads JSON, and never throws on an HTTP error: a refusal is an answer to show, not an
// exception.

export type Method = 'GET' | 'POST' | 'PUT' | 'DELETE'

export interface ApiResult<T = unknown> {
  ok: boolean
  /** The HTTP status, or 0 when no answer came. */
  status: number
  body: T | undefined
  /** The problem details' code of an error answer; `network-error` when no answer came. */
  code?: string
  detail?: string
}

export interface ApiDeps {
  fetch: typeof fetch
  /** The token of the signed-in user, if any. */
  token: () => string | undefined
  /** Told about every answer, so the session can react to a 401 or a block (spec/06 §2, §5). */
  onResult?: (result: ApiResult, method: Method, path: string) => void
}

export type Api = <T = unknown>(method: Method, path: string, body?: unknown) => Promise<ApiResult<T>>

export function createApi(deps: ApiDeps): Api {
  return async function api<T>(method: Method, path: string, body?: unknown): Promise<ApiResult<T>> {
    const headers: Record<string, string> = { Accept: 'application/json' }
    const token = deps.token()
    if (token) headers.Authorization = `Bearer ${token}`
    if (body !== undefined) headers['Content-Type'] = 'application/json'

    let result: ApiResult<T>
    try {
      const response = await deps.fetch(path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) })
      const parsed = parse(await response.text())
      const problem = !response.ok && isObject(parsed) ? (parsed as { code?: unknown; detail?: unknown }) : undefined
      result = {
        ok: response.ok,
        status: response.status,
        body: parsed as T | undefined,
        code: typeof problem?.code === 'string' ? problem.code : undefined,
        detail: typeof problem?.detail === 'string' ? problem.detail : undefined,
      }
    } catch (error) {
      result = { ok: false, status: 0, body: undefined, code: 'network-error', detail: String(error) }
    }

    deps.onResult?.(result, method, path)
    return result
  }
}

function parse(text: string): unknown {
  if (!text) return undefined
  try {
    return JSON.parse(text)
  } catch {
    return text
  }
}

function isObject(value: unknown): value is object {
  return typeof value === 'object' && value !== null
}
