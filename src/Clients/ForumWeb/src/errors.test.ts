import { describe, expect, it } from 'vitest'
import { refusal } from './errors'

describe('refusal()', () => {
  it('has a sentence for a known code, with the status and the code', () => {
    expect(refusal({ ok: false, status: 409, code: 'duplicate-report' })).toBe('You have already reported this user. (409 duplicate-report)')
    expect(refusal({ ok: false, status: 403, code: 'account-blocked' })).toBe('Your account is blocked. (403 account-blocked)')
  })

  it("falls back to the problem's detail for an unknown code", () => {
    expect(refusal({ ok: false, status: 418, code: 'teapot', detail: 'I am a teapot.' })).toBe('I am a teapot. (418 teapot)')
  })

  it('says something even with no code and no detail', () => {
    expect(refusal({ ok: false, status: 500 })).toBe('Something went wrong. (500)')
  })

  it('says the forum cannot be reached when no answer came', () => {
    expect(refusal({ ok: false, status: 0, code: 'network-error' })).toBe("The forum can't be reached.")
  })

  it('is nothing for an answer that was not refused', () => {
    expect(refusal({ ok: true, status: 200 })).toBeUndefined()
  })
})
