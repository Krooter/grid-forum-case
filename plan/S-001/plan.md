---
story: S-001
title: Report a user, once
status: approved
approved-by: Cristian Voroneanu
approved-date: 2026-11-27
spec: [spec/features/03-reporting.md, spec/features/02-posts.md, spec/references/10-report-saga.md, spec/references/11-messages.md]
gaps: []
---

## Summary

reports-service stores reports and enforces one live report per reporter and reported user with a partial unique index. Filing a report starts a saga: reports-service asks posts-service whether the post is by the reported user, and rejects the report if not. Services exchange messages through an outbox and an inbox on RabbitMQ.

## Requirements

| Criterion | What it needs | Tasks | Tests |
|---|---|---|---|
| AC-1 | `POST /reports`, 202, report + saga + `ValidatePost` in one transaction | T3 | `ReportingTests.Filing_a_report_stores_it_as_pending_and_asks_posts_service_to_validate_the_post` |
| AC-2 | JWT check | T2 | `ReportingTests.A_report_needs_a_logged_in_user` |
| AC-3 | Validation | T3 | `ReportingTests.A_report_needs_a_reason`, `A_report_needs_a_post` |
| AC-4 | Unique index, 409 with the existing id | T3 | `ReportingTests.A_second_report_on_the_same_user_is_refused_whatever_the_post`, `A_duplicate_report_does_not_increase_the_count`; e2e `A_duplicate_report_is_refused_and_does_not_increase_the_count` |
| AC-5 | The index decides under concurrency | T3 | `ReportingTests.Of_many_reports_sent_at_the_same_moment_by_one_reporter_exactly_one_gets_in` |
| AC-6 | `ValidatePost` in posts-service; `PostValidationFailed` rejects | T3, T4 | `ReportingTests.A_report_that_does_not_point_at_a_post_by_the_reported_user_is_rejected`; `tests/Posts.Tests/ValidatePostTests.cs`; e2e `A_report_must_name_a_post_by_the_reported_user` |
| AC-7 | Check in the endpoint and in the table | T3 | `ReportingTests.A_user_cannot_report_themself` |
| AC-8 | `GET /reports/{id}`, `/reports/mine`, `/reports` | T3 | `ReportingTests.A_report_is_visible_to_its_reporter_and_to_support_only`, `The_saga_records_each_step_it_took` |
| AC-9 | `DELETE /reports/{id}` | T3 | `ReportingTests.Withdrawing_an_accepted_report_takes_it_out_of_the_count_and_frees_the_slot`, `A_reply_that_arrives_after_a_withdrawal_changes_nothing` |

## Current state

Nothing: an empty folder.

## Spec change

- `spec/features/03-reporting.md`: new, all of it.
- `spec/features/01-accounts.md`, `02-posts.md`: new; 02 §4 is the saga's first step.
- `spec/references/00-architecture.md`, `10-report-saga.md`, `11-messages.md`, `12-constitution.md`: new.
- Decisions D-01 to D-07, D-12 to D-17.

## Tasks

- [x] **T1 · Spec:** the docs above.
- [x] **T2 · Building blocks:** `src/Forum.Contracts`, `src/Forum.BuildingBlocks` (outbox, inbox, RabbitMQ consumer and publisher, JWT check, error format), `tests/Forum.Testing`.
- [x] **T3 · reports-service:** `src/Services/Reports/`: schema, `ReportSaga`, `ReportStore`, `SagaHandlers`, `Endpoints`; `tests/Reports.Tests/`.
- [x] **T4 · posts-service:** delegated; brief [`plan/briefs/posts-service.md`](../briefs/posts-service.md).
- [x] **T5 · users-service:** delegated; brief [`plan/briefs/users-service.md`](../briefs/users-service.md).
- [x] **T6 · Docker:** `docker/db.Dockerfile`, `docker/service.Dockerfile`, `docker-compose.yml`.
- [x] **T7 · End to end:** `tests/Forum.E2E/`, `scripts/demo.sh`.
- [x] **T8 · Self-check:** `python3 tool/checks.py --e2e`.

## Tests

- **Automated:** as in the table.
- **By hand:** `scripts/demo.sh` against `docker compose up`; the queues in the RabbitMQ management UI.

## Risks and open questions

- The post is validated after the report is answered (D-17): a client must read the report back to learn it was rejected.

## Out of scope

As the story.

## Implementation notes

- This plan was written by the agent in the build session, after the spec and alongside the code, and was not approved before implementation: the engineer's instruction was to complete the case in one go. It records the task split as it was carried out.
- What the review of the delegated tasks changed is in [`docs/ai-workflow.md`](../../docs/ai-workflow.md).
