---
story: S-002
title: Block at five reports
status: approved
approved-by: Cristian Voroneanu
approved-date: 2026-11-27
spec: [spec/features/04-blocking.md, spec/features/01-accounts.md, spec/features/02-posts.md, spec/references/10-report-saga.md]
gaps: []
---

## Summary

reports-service keeps one row per reported user. When a report is accepted, it locks that row, recounts the accepted reports, and at the threshold records that the block was requested and sends `BlockUser` to users-service, all in one transaction. users-service applies the block and publishes `UserBlocked`; posts-service and reports-service keep their own lists of blocked accounts from that event. A refused block is compensated; an unblock resets the count.

## Requirements

| Criterion | What it needs | Tasks | Tests |
|---|---|---|---|
| AC-1 | Count below the threshold sends nothing | T2 | `BlockingTests.Four_accepted_reports_do_not_block`; `ReportSagaTests.The_block_is_due_at_the_threshold_and_asked_for_once` |
| AC-2 | Fifth acceptance sends `BlockUser`; users-service blocks | T2, T3 | `BlockingTests.The_fifth_accepted_report_from_a_different_user_asks_users_service_to_block_the_account`; `tests/Users.Tests`; e2e `Five_different_reporters_block_the_account` |
| AC-3 | S-001's unique index | T2 | `BlockingTests.Five_reports_by_the_same_user_are_one_report_and_do_not_block` |
| AC-4 | Row lock, recount, `block_requested_at` | T2 | `BlockingTests.Reports_accepted_at_the_same_moment_are_all_counted_and_block_once`, `The_block_is_asked_for_once_however_many_reports_follow` |
| AC-5 | Sign-in refused; blocked lists in posts and reports | T3, T4 | `tests/Users.Tests`, `tests/Posts.Tests/BlockedAuthorsTests.cs`; `BlockingTests.When_users_service_confirms_the_block_…`; e2e |
| AC-6 | Check in `POST /reports` | T2 | `BlockingTests.When_users_service_confirms_the_block_…` |
| AC-7 | `UserBlockFailed` handler | T2, T3 | `BlockingTests.A_block_that_fails_is_compensated_and_asked_for_again_by_the_next_accepted_report`; e2e `A_block_that_users_service_refuses_is_compensated` |
| AC-8 | `POST /users/{id}/unblock`, `UserUnblocked` handlers | T2, T3, T4 | `BlockingTests.Unblocking_resolves_the_reports_and_starts_the_count_again`; e2e `Unblocking_lets_the_user_back_in_and_starts_the_count_again` |
| AC-9 | Inbox; state-guarded saga | T1, T2 | `ReportingTests.A_message_delivered_twice_is_handled_once`, `A_second_copy_of_a_reply_with_a_new_message_id_changes_nothing` |

## Current state

S-001: reports, the saga up to the post's validation, the messaging building blocks.

## Spec change

- `spec/features/04-blocking.md`: new.
- `spec/features/01-accounts.md` §4 and §5: what blocked means; blocking and unblocking.
- `spec/features/02-posts.md` §3: blocked authors.
- `spec/references/10-report-saga.md`: steps 4 and 5, the states `BlockingUser` and `Failed`.
- Decisions D-08, D-09, D-10.

## Tasks

- [x] **T1 · Spec.**
- [x] **T2 · reports-service:** `reported_users`, the count and the block in the `ReportAssessed` handler; `UserBlocked`, `UserBlockFailed`, `UserUnblocked` handlers; `/reported-users`.
- [x] **T3 · users-service:** `BlockUser` handler, unblock; delegated, same brief as S-001 T5.
- [x] **T4 · posts-service:** blocked authors; delegated, same brief as S-001 T4.
- [x] **T5 · Self-check.**

## Tests

- **Automated:** as in the table.
- **Mutation check, by hand:** remove `FOR UPDATE` from `ReportStore.LockReportedUserAsync` and run `Reports_accepted_at_the_same_moment_are_all_counted_and_block_once`; remove the partial unique index and run `Of_many_reports_sent_at_the_same_moment_by_one_reporter_exactly_one_gets_in`. Both must fail. Results in [`docs/ai-workflow.md`](../../docs/ai-workflow.md).

## Risks and open questions

- A blocked account's old token works in posts-service and reports-service until `UserBlocked` arrives (D-09).

## Out of scope

As the story.

## Implementation notes

- As S-001: written in the build session, not approved before implementation.
