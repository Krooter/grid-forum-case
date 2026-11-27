---
id: S-002
title: Block at five reports
requirements: [R3]
status: draft
---

## Story

As customer support, I want an account to be blocked when five different users have reported it, so that an account that many people find inappropriate stops posting without waiting for me.

## Context

Reports exist (S-001). This story counts them per reported user and blocks the account at the threshold. What "blocked" means isn't given by the case and is decided here (Specification 01 §4, D-09).

## Acceptance criteria

- **AC-1:** Given a user with four accepted reports from four users, then the account is active.
- **AC-2:** Given a user with four accepted reports, when a fifth user's report is accepted, then the account is blocked.
- **AC-3:** Given one user who tries to report the same user five times, then the count is one and the account is active.
- **AC-4:** Given several reports accepted at the same moment that take the count past five, then all are counted and the block is requested once.
- **AC-5:** Given a blocked account, then it can't sign in, can't post, and can't report; its posts leave the post list; nothing is deleted.
- **AC-6:** Given a blocked account, when another user reports it, then the report is refused with 409 `user-already-blocked`.
- **AC-7:** Given a block that the accounts service refuses, then the block request is cleared, the failure is recorded, and the next accepted report asks again.
- **AC-8:** Given a blocked account, when support unblocks it, then it can sign in, its posts are listed again, its accepted reports become `Resolved`, and its count starts from zero.
- **AC-9:** Given a message delivered twice, then the count and the block are the same as if it had been delivered once.

## Out of scope

- Temporary blocks and appeals.
- Blocking by support without reports.

## Open questions

1. What does blocking mean? *Assumption:* no sign-in, no writes, posts hidden, reversible (D-09).
2. What happens to the count after an unblock? *Assumption:* the reports are resolved and the count starts again (D-10).
