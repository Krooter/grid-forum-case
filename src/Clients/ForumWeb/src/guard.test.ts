import { describe, expect, it } from 'vitest'
import { guard } from './guard'

describe('guard()', () => {
  it('lets anyone open a public page', () => {
    expect(guard({}, undefined)).toBe('enter')
    expect(guard({}, 'user')).toBe('enter')
  })

  it('sends a visitor to sign in for a page that needs a user', () => {
    expect(guard({ signedIn: true }, undefined)).toBe('sign-in')
    expect(guard({ signedIn: true }, 'user')).toBe('enter')
  })

  it('lets only support into the support area', () => {
    expect(guard({ support: true }, undefined)).toBe('sign-in')
    expect(guard({ support: true }, 'user')).toBe('support-only')
    expect(guard({ support: true }, 'support')).toBe('enter')
  })
})
