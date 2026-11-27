// A report's status in words (spec/06 §4).
import type { Report } from './types'

const REJECTIONS: Record<string, string> = {
  'no-violation': 'no forum rule is broken',
  'post-not-found': 'the post was deleted',
  'post-not-by-reported-user': "the post isn't by that user",
}

export function statusText(report: Pick<Report, 'status' | 'rejectionReason'>): string {
  switch (report.status) {
    case 'Pending':
      return 'being checked'
    case 'Accepted':
      return 'accepted'
    case 'Rejected':
      return report.rejectionReason ? `rejected: ${REJECTIONS[report.rejectionReason] ?? report.rejectionReason}` : 'rejected'
    case 'Withdrawn':
      return 'withdrawn'
    case 'Resolved':
      return 'resolved: the block was lifted'
  }
}

/** A Pending or Accepted report can be withdrawn by its reporter (spec/03 §4). */
export const canWithdraw = (report: Pick<Report, 'status'>) => report.status === 'Pending' || report.status === 'Accepted'
