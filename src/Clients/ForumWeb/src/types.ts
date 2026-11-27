// The shapes of the API's answers the client reads (spec/01 to spec/05). Only the fields it uses.

export type Role = 'user' | 'support'

export interface Account {
  id: string
  username: string
  displayName: string
  role: Role
  status: 'Active' | 'Blocked'
  blockedReason: string | null
  blockedAt: string | null
}

export interface LoginAnswer {
  accessToken: string
  expiresIn: number
  user: Account
}

export interface Post {
  id: string
  authorId: string
  authorName: string
  title: string
  content: string
  createdAt: string
  updatedAt: string
  lastActivityAt: string
  replyCount: number
  authorBlocked: boolean
}

export interface Reply {
  id: string
  postId: string
  authorId: string
  authorName: string
  content: string
  createdAt: string
  updatedAt: string
  authorBlocked: boolean
}

export type ReportStatus = 'Pending' | 'Accepted' | 'Rejected' | 'Withdrawn' | 'Resolved'

export interface Report {
  id: string
  reporterId: string
  reportedUserId: string
  postId: string
  reason: string
  status: ReportStatus
  rejectionReason: string | null
  createdAt: string
  updatedAt: string
}

export interface ReportedUser {
  userId: string
  acceptedReports: number
  threshold: number
  blockRequestedAt: string | null
  blockedAt: string | null
  blockFailure: string | null
}

export interface Assessment {
  reportId: string
  isViolation: boolean
  ruleCode: string | null
  rationale: string
  assessor: string
}

export interface Rule {
  code: string
  title: string
  description: string
  keywords: string[]
  active: boolean
}
