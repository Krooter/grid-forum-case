---
story: S-003
title: Only valid reports count
status: approved
approved-by: Cristian Voroneanu
approved-date: 2026-11-27
spec: [spec/features/05-moderation.md, spec/references/10-report-saga.md]
gaps: []
---

## Summary

A fourth service, moderation-service, holds the forum rules and answers the saga's `AssessReport` command with a verdict. reports-service accepts a report only on a violation. The assessor is pluggable: Claude when a key is set, keywords otherwise and as the fallback.

## Requirements

| Criterion | What it needs | Tasks | Tests |
|---|---|---|---|
| AC-1 | Rules table, seed, `/rules` API | T3 | `tests/Moderation.Tests` |
| AC-2 | `ReportAssessed` with a violation accepts | T2, T3 | `ReportingTests.A_report_assessed_as_a_violation_is_accepted_and_counts`; e2e `Only_reports_assessed_as_a_violation_count` |
| AC-3 | No violation rejects | T2, T3 | `ReportingTests.A_report_assessed_as_no_violation_is_rejected_and_does_not_count`; e2e |
| AC-4 | Rejected reports aren't counted | T2 | `BlockingTests.Only_accepted_reports_count_towards_the_threshold`; e2e |
| AC-5 | Assessor choice and fallback | T3 | `tests/Moderation.Tests` |
| AC-6 | Delimited input, instruction in the prompt | T3 | `tests/Moderation.Tests` (the request's shape); the model's behaviour isn't tested |
| AC-7 | One assessment per report | T3 | `tests/Moderation.Tests` |

## Current state

S-001 and S-002. The saga goes from a validated post straight to counting.

## Spec change

- `spec/features/05-moderation.md`: new.
- `spec/references/10-report-saga.md`: step 3 and the state `AssessingContent`.
- Decision D-11.

## Tasks

- [x] **T1 · Spec.**
- [x] **T2 · reports-service:** `AssessReport` after `PostValidated`; the `ReportAssessed` handler decides.
- [x] **T3 · moderation-service:** delegated; brief [`plan/briefs/moderation-service.md`](../briefs/moderation-service.md).
- [x] **T4 · Self-check.**

## Tests

- **Automated:** as in the table. The Claude assessor is tested against a fake HTTP handler.
- **By hand:** with `ANTHROPIC_API_KEY` set, `scripts/demo.sh` and `GET /assessments` to see `assessor: claude`.

## Risks and open questions

- The Claude assessor has not been run against the real API in the build session: no key was available. Its request and its parsing are tested against a fake.

## Out of scope

As the story.

## Implementation notes

- As S-001: written in the build session, not approved before implementation.
