---
id: S-001
title: Report a user, once
requirements: [R1, R2]
status: draft
---

## Story

As a logged-in forum user, I want to report another user by pointing at one of their posts and saying why, so that support learns about inappropriate content, and I can do it once per user, so that nobody can raise a user's count alone.

## Context

The forum has accounts and posts (Specification 01 "Accounts and sign-in", 02 "Posts") and no way to report. This story adds reports and the rule that a reporter has one report per reported user.

## Acceptance criteria

- **AC-1:** Given a logged-in user, when they file a report with a reported user, a post and a reason, then the report is stored and its id is returned.
- **AC-2:** Given a request with no valid token, when a report is filed, then it is refused with 401.
- **AC-3:** Given a report with no reason, no post or no reported user, when it is filed, then it is refused with 400 and nothing is stored.
- **AC-4:** Given a reporter with a live report on a user, when they file another report on that user, about the same post or another, then it is refused with 409 `duplicate-report`, no report is added, and the user's count is unchanged.
- **AC-5:** Given twenty reports on one user sent by one reporter at the same moment, then exactly one is stored.
- **AC-6:** Given a report that names a post that doesn't exist or isn't by the reported user, then the report ends as `Rejected` and doesn't count.
- **AC-7:** Given a user, when they report themself, then it is refused with 400.
- **AC-8:** Given a reporter, when they ask for their report, then they see its status and the steps it went through; another user doesn't see it; support sees every report.
- **AC-9:** Given a reporter with a live report, when they withdraw it, then it no longer counts and they can report that user again.

## Out of scope

- Reporting a post without reporting its author.
- Editing a report.

## Open questions

1. Does a report that was rejected use up the reporter's one report on that user? *Assumption:* no; only a live report does (D-07).
2. Should a duplicate answer with an error or with the existing report? *Assumption:* 409, with the existing report's id (D-06).
