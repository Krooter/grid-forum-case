// Who may open which page (spec/06 §2, §6): the router's guard as a function with no router, so it
// can be tested on its own.
import type { Role } from './types'

export interface PageAccess {
  /** The page needs a signed-in user. */
  signedIn?: boolean
  /** The page is for support only; anyone else sees the page's own "for support only" message. */
  support?: boolean
}

export type GuardAnswer = 'enter' | 'sign-in' | 'support-only'

export function guard(access: PageAccess, role: Role | undefined): GuardAnswer {
  if ((access.signedIn || access.support) && !role) return 'sign-in'
  if (access.support && role !== 'support') return 'support-only'
  return 'enter'
}
