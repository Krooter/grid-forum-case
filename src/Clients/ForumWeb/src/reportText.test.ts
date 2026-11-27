import { describe, expect, it } from 'vitest'
import { canWithdraw, statusText } from './reportText'

describe('statusText()', () => {
  it('puts each status in words', () => {
    expect(statusText({ status: 'Pending', rejectionReason: null })).toBe('being checked')
    expect(statusText({ status: 'Accepted', rejectionReason: null })).toBe('accepted')
    expect(statusText({ status: 'Withdrawn', rejectionReason: null })).toBe('withdrawn')
    expect(statusText({ status: 'Resolved', rejectionReason: null })).toBe('resolved: the block was lifted')
  })

  it('gives the reason of a rejection in plain words', () => {
    expect(statusText({ status: 'Rejected', rejectionReason: 'no-violation' })).toBe('rejected: no forum rule is broken')
    expect(statusText({ status: 'Rejected', rejectionReason: 'post-not-found' })).toBe('rejected: the post was deleted')
    expect(statusText({ status: 'Rejected', rejectionReason: 'post-not-by-reported-user' })).toBe("rejected: the post isn't by that user")
  })

  it('shows an unknown rejection reason as it is', () => {
    expect(statusText({ status: 'Rejected', rejectionReason: 'something-new' })).toBe('rejected: something-new')
  })
})

describe('canWithdraw()', () => {
  it('is true for a pending or accepted report only', () => {
    expect(['Pending', 'Accepted', 'Rejected', 'Withdrawn', 'Resolved'].filter((status) => canWithdraw({ status: status as never }))).toEqual(['Pending', 'Accepted'])
  })
})
