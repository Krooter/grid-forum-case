<!-- spec: as-built -->
# 04 — Blocking at five reports

When five different users each have an accepted report on the same user, that user's account is blocked. reports-service counts and asks for the block; users-service applies it ([01 §5](01-accounts.md#5-blocking-and-unblocking)).

Code: `src/Services/Reports/Reports.Domain/ReportedUser.cs` (the count and the threshold rule), `Reports.Application/ReportSagaHandlers.cs`, `Reports.Infrastructure/Repositories/`; tests `src/Services/Reports/Reports.Tests/`.

## 1. The count

reports-service keeps one row per reported user in `reported_users`: the number of accepted reports, when the block was requested, when the account was blocked, and why a block failed.

- **What counts:** the reports on that user in status `Accepted`. Because a reporter holds at most one live report per reported user ([03 §3](03-reporting.md#3-one-report-per-reported-user)), that number is the number of different reporters.
- **What doesn't:** `Pending`, `Rejected`, `Withdrawn` and `Resolved` reports. A duplicate never becomes a row, so it can't count.
- **The threshold** is `Reports:BlockThreshold`, 5 by default.

The count is recalculated from the `reports` table every time a report is accepted or withdrawn, in the transaction that changes the report and with the reported user's row locked ([D-08](../decisions/D-08.md)). Two reports accepted at the same moment are counted one after the other.

## 2. The block

When the count reaches the threshold and no block has been requested for that user:

1. `reported_users.block_requested_at` is set, in the same transaction as the report's acceptance;
2. the `BlockUser` command for users-service goes to the outbox in that transaction, with the reason "5 accepted reports" (the number is the count);
3. the saga of the report that crossed the threshold waits in `BlockingUser` ([10 §3](../references/10-report-saga.md#3-states)).

`block_requested_at` is the guard: a sixth accepted report finds it set and sends nothing. From that moment a report on the user can't be withdrawn ([03 §4](03-reporting.md#4-reading-and-withdrawing)).

On `UserBlocked`, reports-service sets `blocked_at` and completes the waiting saga. New reports on the user are then refused with 409 `user-already-blocked`, and the blocked user's own reports with 403 `account-blocked` ([03 §2](03-reporting.md#2-filing-a-report)). What the block means for the account is in [01 §4](01-accounts.md#4-what-a-blocked-account-means).

`GET /reported-users/{userId}` (support) answers `{ "userId", "acceptedReports", "threshold", "blockRequestedAt", "blockedAt", "blockFailure" }`; `GET /reported-users` lists them. A user who has never had an accepted report answers 404 `user-not-reported`.

## 3. A block that fails

users-service answers `UserBlockFailed` when the account doesn't exist or belongs to support ([01 §5](01-accounts.md#5-blocking-and-unblocking)). reports-service then compensates:

- `block_requested_at` is cleared and `block_failure` keeps the reason, so the request isn't left hanging;
- the saga that asked for the block ends as `Failed`;
- the accepted reports stay accepted: they were valid.

The next accepted report on that user asks for the block again.

## 4. Unblocking

Support lifts a block with `POST /users/{id}/unblock` on users-service. On `UserUnblocked`, reports-service ([D-10](../decisions/D-10.md)):

- moves the user's `Accepted` reports to `Resolved`;
- resets the user's row: count 0, no block requested, not blocked, no failure.

The user starts again from zero, and the users who reported them before can report them again. `Pending` reports are left alone and count when they're accepted.
