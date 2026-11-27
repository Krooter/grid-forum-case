<!-- spec: as-built -->
# 11 — Messages

The services exchange commands and events through RabbitMQ. This doc lists them, and says how a message gets from one service's database to another's without being lost or handled twice.

Code: `src/BuildingBlocks/EventBus/` (the contracts in `Contracts/Messages.cs`, and `IEventBus`, `IMessageHandler<T>`), `src/BuildingBlocks/EventBus.RabbitMq/` (outbox, inbox, dispatcher, RabbitMQ).

## 1. Contracts

A **command** asks one service to do something and has one handler. An **event** says something happened; any service can listen.

| Message | Kind | From → to | Fields |
|---|---|---|---|
| `ValidatePost` | command | reports → posts | `reportId`, `postId` (a post or a reply), `reportedUserId` |
| `PostValidated` | event | posts → reports | `reportId`, `postId`, `title`, `content`; for a reply, `title` is `Re: <the post's title>` |
| `PostValidationFailed` | event | posts → reports | `reportId`, `postId`, `reason`: `post-not-found` or `post-not-by-reported-user` |
| `AssessReport` | command | reports → moderation | `reportId`, `postId`, `postTitle`, `postContent`, `reportReason` |
| `ReportAssessed` | event | moderation → reports | `reportId`, `isViolation`, `ruleCode`, `rationale`, `assessor` |
| `BlockUser` | command | reports → users | `userId`, `reportId`, `reason` |
| `UserBlocked` | event | users → reports, posts | `userId`, `reason`, `blockedAt` |
| `UserBlockFailed` | event | users → reports | `userId`, `reportId`, `reason`: `user-not-found` or `protected-account` |
| `UserUnblocked` | event | users → reports, posts | `userId`, `unblockedAt` |

The types are C# records in the `EventBus` building block, namespace `Forum.Contracts`, serialised as JSON with camelCase names ([D-14](../decisions/D-14.md)).

**The envelope** around every message:

| Field | AMQP property | Use |
|---|---|---|
| `messageId` | `message_id` | Unique per message. The inbox uses it to drop a second delivery. |
| `type` | `type`, and the routing key | The contract's name. |
| `correlationId` | `correlation_id` | The report the message belongs to; for `UserUnblocked`, the user. |
| `occurredAt` | `timestamp` | When the message was written to the outbox. |
| payload | body | The message as JSON. |

## 2. Broker topology

- **One topic exchange, `forum`,** durable. Every message is published to it with its type as the routing key.
- **One queue per service,** named after the service (`users-service`, `posts-service`, `reports-service`, `moderation-service`), bound to `forum` once for each type the service handles ([00 §1](00-architecture.md#1-services)). An event that two services handle is copied to both queues.
- **The queues are quorum queues,** durable, with a delivery limit of 5 and the dead-letter exchange `forum.dlx`.
- **A message is acknowledged after its handler's transaction commits.** When the handler throws, the message goes back to the queue; after five deliveries RabbitMQ moves it to `forum.dlx`, a fanout exchange bound to the queue `forum.dead-letters`, where it stays for someone to look at.
- **Publishing uses publisher confirms:** the outbox marks a message as sent only after the broker has confirmed it.
- Each service declares the exchanges, its own queue and its bindings when it starts, so the order the containers start in doesn't matter.

## 3. Outbox and inbox

Each service has two tables for messaging in its own database, `outbox_messages` and `inbox_messages`. They are EF Core entities that every service adds to its own model (`AddEventBusTables`), so they are created by the service's migrations and written through its own context.

**Outbox.** Application code doesn't publish to the broker. It calls `IEventBus.Publish`, which adds a row to `outbox_messages` on the same context as the change that causes it: a report and its `ValidatePost`, an acceptance and its `BlockUser`. One `SaveChanges`, one transaction: either both are stored or neither. A background worker, `OutboxPublisher`, reads the unsent rows in order, 50 at a time, publishes each, and sets `published_at` once the broker confirms. It polls every 200 ms when there is nothing to send.

If the worker stops after publishing and before marking the rows, it publishes them again on the next pass. **Delivery is at least once.** Two instances of a service could also publish the same row twice.

**Inbox.** The consumer makes that safe. For each delivery, the dispatcher opens a scope with the service's context, starts a transaction, inserts the message id into `inbox_messages`, and runs the handler in the same scope and transaction. If the id is there already, the primary key refuses the insert and the message is acknowledged without running the handler. The inbox row, the handler's changes and the messages it publishes commit together, so **a message is handled exactly once however often it arrives.**

On top of that, each handler is safe to repeat by its own logic: the saga acts on a reply only in the state that waits for it ([10 §3](10-report-saga.md#3-states)), an assessment exists once per report, and blocking a blocked account changes nothing.

## 4. Order

A service's consumer handles one message at a time, in the order the queue delivers them. The saga's messages for one report are sequential by construction: the next command is sent only when the previous reply has been handled. Messages about different reports can interleave freely; what they share, the count per reported user, is protected by a row lock ([04 §1](../features/04-blocking.md#1-the-count)).
