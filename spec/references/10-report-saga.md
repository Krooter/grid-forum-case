<!-- spec: as-built -->
# 10 — The report saga

Handling one report takes four services: reports-service stores it, posts-service says whether the post belongs to the reported user, moderation-service says whether the post breaks a rule, and users-service blocks the account when the report is the fifth. No transaction spans them. The steps run as a **saga**: a sequence of local transactions, each in one service, joined by messages, where a step that fails is answered by undoing what the earlier steps did instead of rolling back.

reports-service **orchestrates** the saga ([D-05](../decisions/D-05.md)): it sends a command to the next service, waits for the reply, and decides what follows. The other services know nothing about reports beyond the command they answer.

Code: `src/Services/Reports/Reports.Domain/ReportSaga.cs` (the state machine, with no I/O), `Reports.Application/ReportSagaHandlers.cs` (one handler per reply), `Reports.Infrastructure/Repositories/` (storage and locks).

## 1. Sequence

```mermaid
sequenceDiagram
    autonumber
    actor R as Reporter
    participant RS as reports-service
    participant PS as posts-service
    participant MS as moderation-service
    participant US as users-service

    R->>RS: POST /reports
    Note over RS: one transaction: report Pending,<br/>saga ValidatingPost, ValidatePost in the outbox
    RS-->>R: 202 Accepted
    RS-)PS: ValidatePost
    alt the post is by the reported user
        PS-)RS: PostValidated (title, content)
        Note over RS: saga AssessingContent
        RS-)MS: AssessReport
        alt the post breaks a rule
            MS-)RS: ReportAssessed (violation)
            Note over RS: report Accepted, count recalculated
            alt the count reaches 5, block not requested yet
                Note over RS: block requested, saga BlockingUser
                RS-)US: BlockUser
                alt the account can be blocked
                    US-)RS: UserBlocked
                    Note over RS: saga Completed
                else no such account, or support
                    US-)RS: UserBlockFailed
                    Note over RS: compensation: request cleared,<br/>saga Failed
                end
            else below 5, or block already requested
                Note over RS: saga Completed
            end
        else no rule broken
            MS-)RS: ReportAssessed (no violation)
            Note over RS: compensation: report Rejected,<br/>saga Rejected
        end
    else no such post, or someone else's
        PS-)RS: PostValidationFailed
        Note over RS: compensation: report Rejected,<br/>saga Rejected
    end
```

Solid arrows are HTTP; open arrows are messages through RabbitMQ.

## 2. Steps

| # | Service | Local transaction | Message out | Compensation when a later step fails |
|---|---|---|---|---|
| 1 | reports | Insert the report as `Pending` (this takes the reporter's one slot for the reported user, [03 §3](../features/03-reporting.md#3-one-report-per-reported-user)) and its saga as `ValidatingPost`. | `ValidatePost` | The report becomes `Rejected`, which frees the slot. |
| 2 | posts | Look the post up; the id can name a reply, which is looked up the same way ([02 §5](../features/02-posts.md#5-validating-a-reported-post)). Reads only. | `PostValidated` or `PostValidationFailed` | None needed. |
| 3 | moderation | Assess the post and store the assessment. | `ReportAssessed` | None: the assessment is a record of what was decided. |
| 4 | reports | Mark the report `Accepted`, recalculate the reported user's count, and at the threshold set `block_requested_at` ([04 §2](../features/04-blocking.md#2-the-block)). | `BlockUser`, only at the threshold | `block_requested_at` is cleared and the failure recorded ([04 §3](../features/04-blocking.md#3-a-block-that-fails)). The report stays `Accepted`. |
| 5 | users | Set the account to `Blocked`. | `UserBlocked` or `UserBlockFailed` | None: it is the last step. |

Steps 2, 3 and 5 can be delivered more than once and give the same result each time ([11 §3](11-messages.md#3-outbox-and-inbox)).

## 3. States

```mermaid
stateDiagram-v2
    [*] --> ValidatingPost: report filed
    ValidatingPost --> AssessingContent: PostValidated
    ValidatingPost --> Rejected: PostValidationFailed
    AssessingContent --> Completed: ReportAssessed, violation, no block due
    AssessingContent --> BlockingUser: ReportAssessed, violation, count reaches the threshold
    AssessingContent --> Rejected: ReportAssessed, no violation
    BlockingUser --> Completed: UserBlocked
    BlockingUser --> Failed: UserBlockFailed
    ValidatingPost --> Cancelled: report withdrawn
    AssessingContent --> Cancelled: report withdrawn
    Completed --> Cancelled: report withdrawn
    Failed --> Cancelled: report withdrawn
    Completed --> [*]
    Rejected --> [*]
    Failed --> [*]
    Cancelled --> [*]
```

| Saga state | Report status | Meaning |
|---|---|---|
| `ValidatingPost` | `Pending` | Waiting for posts-service. |
| `AssessingContent` | `Pending` | Waiting for moderation-service. |
| `BlockingUser` | `Accepted` | This report crossed the threshold; waiting for users-service. |
| `Completed` | `Accepted` | Done. The report counts. |
| `Rejected` | `Rejected` | Compensated: the report doesn't count and the reporter's slot is free. |
| `Failed` | `Accepted` | The block wasn't applied; the request was cleared. |
| `Cancelled` | `Withdrawn` | The reporter withdrew the report. |

**A reply is acted on only in the state that waits for it.** `ReportAssessed` for a saga that isn't in `AssessingContent` (a late reply after a withdrawal, a second copy of a message) changes nothing. The rule is in the `ReportSaga` entity: each reply is a method that moves the saga and answers true, or answers false and changes nothing when the saga isn't in the state that waits for it. The handler then changes the report and sends the next command.

## 4. What is stored

`report_sagas` has one row per report: the report id and the state. `report_saga_steps` has one row per transition: when, from which state, to which, and what triggered it. `GET /reports/{id}` returns both as `"saga": { "state", "history": [{ "at", "from", "to", "trigger" }] }`, so the path a report took can be read back.

Each reply is handled in one transaction that locks the saga row, applies the decision, and adds the next command to the outbox. The count is changed with the reported user's row locked, always after the saga row, so two handlers can't wait on each other. How a row is locked through EF Core is in [D-22](../decisions/D-22.md).

## 5. What the saga doesn't do

- **It has no timeouts.** A service that is down doesn't fail the saga: its queue is durable, and the saga goes on when the service is back.
- **A message that keeps failing** is delivered five times and then moved to the dead-letter queue ([11 §2](11-messages.md#2-broker-topology)). Its saga stays in the state it was in.
