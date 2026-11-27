<!-- spec: as-built -->
# 03 — Reporting a user

A logged-in user reports another user by pointing at one of that user's posts or replies and giving a reason. reports-service owns the reports. It listens on port 5103 and keeps its data in `reports-db`.

Code: `src/Services/Reports/` (`Reports.Domain`, `Reports.Application`, `Reports.Infrastructure` with the schema in `Configurations/` and `Migrations/`, `Reports.API/Controllers/`), tests `src/Services/Reports/Reports.Tests/`.

## 1. A report

A report has an id, the reporter, the reported user, the post or reply (`postId` names either, [02 §5](02-posts.md#5-validating-a-reported-post)), the reason (1 to 1000 characters) and a status:

| Status | Meaning | Counts towards the block |
|---|---|---|
| `Pending` | Filed; the saga is still checking it ([10](../references/10-report-saga.md)). | no |
| `Accepted` | The post or reply is by the reported user and breaks a forum rule ([05](05-moderation.md)). | yes |
| `Rejected` | The post or reply isn't by the reported user (`post-not-found`, `post-not-by-reported-user`), or it breaks no rule (`no-violation`). The reason is in `rejectionReason`. | no |
| `Withdrawn` | The reporter took it back (§4). | no |
| `Resolved` | It was accepted, and support has since lifted the block it led to ([04 §4](04-blocking.md#4-unblocking)). | no |

## 2. Filing a report

`POST /reports` with `{ "reportedUserId", "postId", "reason" }`, from a logged-in user, who is the reporter.

The answer is **202** with the report in status `Pending` and a `Location` header: the report is stored, and the checks that need other services run afterwards ([10](../references/10-report-saga.md)). `GET /reports/{id}` shows how it ended.

Refused at once:

| Case | Answer |
|---|---|
| The reason is empty or longer than 1000 characters, or an id is missing | 400 `invalid-report` |
| The reporter reports themself | 400 `cannot-report-self` |
| The reporter's account is blocked | 403 `account-blocked` |
| The reported account is blocked already | 409 `user-already-blocked` |
| The reporter already has a `Pending` or `Accepted` report on this user | 409 `duplicate-report`, with the id of that report in `details.reportId` |
| The reporter has already reported this post | 409 `post-already-reported` |

Whether the post or reply exists and belongs to the reported user is checked by the saga, not here: reports-service has no copy of the posts. A report on someone else's post ends as `Rejected`.

## 3. One report per reported user

**A user can report another user once, however many posts that user has.** A second report by the same reporter on the same user, about the same post or another one, is refused with 409 `duplicate-report` and changes nothing: no row is added, and the reported user's count stays as it was.

- **The database decides, not a check in the code** ([D-06](../decisions/D-06.md)). `reports` has a unique index on `(reporter_id, reported_user_id)` over the rows in status `Pending` or `Accepted`. The service inserts the report and turns the unique violation into the 409, so two requests sent at the same moment can't both get in.
- **Only a live report takes the slot** ([D-07](../decisions/D-07.md)). When a report ends as `Rejected` or `Withdrawn`, or becomes `Resolved`, the reporter can report that user again, about another post.
- **A post can be reported once per reporter, ever.** A second unique index, on `(reporter_id, post_id)` over all rows, refuses the same post again with 409 `post-already-reported`, so a rejected report can't be sent again unchanged.

## 4. Reading and withdrawing

| Call | Who | What it does |
|---|---|---|
| `GET /reports/{id}` | the reporter, or support | The report, with its saga: the state and the list of steps so far ([10 §4](../references/10-report-saga.md#4-what-is-stored)). 404 `report-not-found`, also for a report that isn't the caller's. |
| `GET /reports/mine` | logged in | The caller's reports, newest first. |
| `GET /reports` | support | Every report, newest first; `?reportedUserId=` and `?status=` narrow it. |
| `DELETE /reports/{id}` | the reporter | Withdraws a `Pending` or `Accepted` report: its status becomes `Withdrawn`, its saga ends as `Cancelled`, and the reported user's count is recalculated. 204. 409 `report-closed` for a report in any other status; 409 `block-in-progress` once the block of the reported user has been requested ([04 §2](04-blocking.md#2-the-block)). |

A report in a response is `{ "id", "reporterId", "reportedUserId", "postId", "reason", "status", "rejectionReason", "createdAt", "updatedAt" }`; `GET /reports/{id}` adds `"saga": { "state", "history" }`.

A reply from another service that arrives after a withdrawal finds the saga `Cancelled` and changes nothing.
