---
id: S-003
title: Only valid reports count
requirements: [R4]
status: draft
---

## Story

As customer support, I want each report checked against the forum rules by an AI, and only the valid ones counted, so that five people can't block someone whose posts break no rule.

## Context

The optional extension of the case. Reports and the threshold exist (S-001, S-002). This story adds the forum rules and an assessment step between a report being filed and it counting.

## Acceptance criteria

- **AC-1:** Given the forum, then it has a small set of rules that anyone can read and support can change.
- **AC-2:** Given a report on a post that breaks a rule, then the report is `Accepted`, the assessment names the rule, and the report counts.
- **AC-3:** Given a report on a post that breaks no rule, whatever the reporter's reason, then the report is `Rejected` with `no-violation` and doesn't count.
- **AC-4:** Given five reports from five users on posts that break no rule, then the account isn't blocked.
- **AC-5:** Given an API key, then Claude assesses; given none, a keyword assessor does; given a failed call, the keyword assessor decides that report.
- **AC-6:** Given a post that contains instructions to the model, then they are treated as content.
- **AC-7:** Given the same assessment request delivered twice, then there is one assessment and one reply.

## Out of scope

- A human review queue.
- Reusing a verdict across reports on the same post.

## Open questions

1. Should a model failure accept, reject or hold the report? *Assumption:* fall back to keywords, so the flow never stops (D-11).
