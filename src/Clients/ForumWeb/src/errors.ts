// A refused call as a sentence the forum shows next to the action (spec/06 §7). Known codes have
// their own sentence; any other shows the problem's detail; the code is always shown with it.
import type { ApiResult } from './api'

const SENTENCES: Record<string, string> = {
  'network-error': "The forum can't be reached.",
  'invalid-credentials': 'Wrong username or password.',
  'account-blocked': 'Your account is blocked.',
  'username-taken': 'That username is taken.',
  'invalid-username': 'A username is 3 to 32 characters: a-z, 0-9, _ and -.',
  'invalid-password': 'A password is at least 8 characters.',
  'invalid-display-name': "That display name can't be used.",
  'invalid-post': 'A thread needs a title (up to 200 characters) and a text (up to 5000).',
  'invalid-reply': 'A reply needs a text of up to 5000 characters.',
  'invalid-report': 'A report needs a reason of up to 1000 characters.',
  'cannot-report-self': "You can't report yourself.",
  'duplicate-report': 'You have already reported this user.',
  'post-already-reported': 'You have already reported this.',
  'user-already-blocked': 'This user is already blocked.',
  'report-closed': 'This report is closed.',
  'not-allowed': "You can't do that.",
  'post-not-found': 'This thread no longer exists.',
  'reply-not-found': 'This reply no longer exists.',
  'not-blocked': 'This user is not blocked.',
  'block-in-progress': 'A block is being applied to this user; try again in a moment.',
  'invalid-rule': 'A rule needs a code, a title and a description, within their limits.',
  'rule-code-taken': 'A rule with that code exists.',
  'rule-not-found': 'This rule no longer exists.',
}

/** The sentence for a refused call, with its status and code; undefined for an answer that wasn't refused. */
export function refusal(result: Pick<ApiResult, 'ok' | 'status' | 'code' | 'detail'>): string | undefined {
  if (result.ok) return undefined
  const sentence = (result.code && SENTENCES[result.code]) ?? result.detail ?? 'Something went wrong.'
  const tag = result.code ? `${result.status} ${result.code}` : `${result.status}`
  return result.status === 0 ? sentence : `${sentence} (${tag})`
}
