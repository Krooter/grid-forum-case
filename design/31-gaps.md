# 31 — Gaps between the target design and the prototype

What [the target design](30-system-design.md) has and the prototype doesn't. Each row says what the prototype does instead, with the spec section, and what closing the gap would take. A gap that gets built is removed from this list in the same change that adds it to the spec.

## Architecture

| # | Target | Prototype today | To close it |
|---|---|---|---|
| G-01 | The gateway validates tokens, limits rates and refuses blocked accounts ([30 §3](30-system-design.md#3-architecture)). | The gateway routes by path and forwards; each service validates the token ([spec 00 §1](../spec/references/00-architecture.md#1-services), [D-21](../spec/decisions/D-21.md)). | Token validation and rate limiting in the gateway; a private network behind it. |
| G-02 | An identity provider issues tokens signed with an asymmetric key. | users-service signs with a key every service shares ([spec 01 §2](../spec/features/01-accounts.md#2-signing-in), [D-12](../spec/decisions/D-12.md)). | Switch to RS256 with a JWKS endpoint; services fetch the public key. |
| G-03 | An Enforcement service owns strikes, policy, blocks and appeals. | reports-service counts and asks for the block ([spec 04](../spec/features/04-blocking.md)). | Move `reported_users` and the threshold to a new service fed by a `ReportAccepted` event. |
| G-04 | Notification, audit, read-model and analytics services. | None. The saga's history per report is the only trail ([spec 10 §4](../spec/references/10-report-saga.md#4-what-is-stored)). | Publish `ReportAccepted` and `ReportRejected` as events; add consumers. |
| G-05 | Kafka, partitioned by reported user, with a schema registry. | RabbitMQ, one queue per service; contracts in a shared building block ([spec 11](../spec/references/11-messages.md), [D-14](../spec/decisions/D-14.md)). | Another implementation of the broker behind `IBroker` in `BuildingBlocks/EventBus.RabbitMq`; versioned contracts. |
| G-06 | Change data capture reads the outbox. | A worker polls every 200 ms; two instances of a service could publish the same row twice, which the inbox absorbs ([spec 11 §3](../spec/references/11-messages.md#3-outbox-and-inbox)). | Debezium on `outbox_messages`. |
| G-07 | Migrations run as a deploy step, before the new version starts. | Each service applies its EF Core migrations when it starts ([spec 00 §4](../spec/references/00-architecture.md#4-deployment), [D-20](../spec/decisions/D-20.md)). | A migration job in the deploy pipeline; the service only checks that none is pending. |

## Behaviour

| # | Target | Prototype today | To close it |
|---|---|---|---|
| G-10 | The post's author is checked in the request, from Reporting's own copy of the posts. | The saga asks posts-service afterwards; a report on someone else's post is accepted and later rejected ([spec 03 §2](../spec/features/03-reporting.md#2-filing-a-report), [D-17](../spec/decisions/D-17.md)). | Publish `PostCreated`; keep `(post_id, author_id)` in reports-db. |
| G-11 | A post is assessed once per version; verdicts are reused. | Every report is assessed, even on a post already assessed ([spec 05 §2](../spec/features/05-moderation.md#2-assessing-a-report)). | Key assessments on the post and a hash of its text. |
| G-12 | Classifier, then LLM, then a person; a failed model call waits for review. | One assessor; a failed Claude call falls back to keywords ([spec 05 §2](../spec/features/05-moderation.md#2-assessing-a-report)). | A review queue and a support action to decide a report. |
| G-13 | The model call happens outside the database transaction. | The handler calls Claude while its transaction is open ([D-11](../spec/decisions/D-11.md)). | Assess first, then open the transaction that stores the verdict and the reply. |
| G-14 | Strikes are weighted, expire, and coordinated reporters are grouped. | Every accepted report counts one, for ever ([spec 04 §1](../spec/features/04-blocking.md#1-the-count)). | With G-03. |
| G-15 | A block from reports is temporary and reviewed; the user can appeal. | A block lasts until support lifts it; no appeal ([spec 01 §4](../spec/features/01-accounts.md#4-what-a-blocked-account-means)). | With G-03. |
| G-16 | The gateway refuses a blocked account at once, from a cache. | posts-service and reports-service learn of the block from an event, a moment later; reads still work until the token expires ([D-09](../spec/decisions/D-09.md)). | With G-01. |
| G-17 | A snapshot of the reported post is kept as evidence. | The saga carries the post's text to moderation and stores none of it; an edit or a delete after the report removes the evidence. | Store the title and content with the assessment. |
| G-18 | The reporter and the blocked user are told the outcome. | The reporter polls `GET /reports/{id}`. | With G-04. |
| G-19 | Rate limits on filing reports. | None. | With G-01. |

## Operations

| # | Target | Prototype today | To close it |
|---|---|---|---|
| G-20 | Saga timeouts escalate a stuck report. | None; a saga waits for ever ([spec 10 §5](../spec/references/10-report-saga.md#5-what-the-saga-doesnt-do)). | A sweeper over `report_sagas.updated_at`. |
| G-21 | Retries with backoff before the dead-letter queue; a way to replay dead letters. | Five immediate redeliveries, then the dead-letter queue, with nothing reading it ([spec 11 §2](../spec/references/11-messages.md#2-broker-topology)). | A delayed-retry exchange; a replay command. |
| G-22 | Tracing, metrics and alerts. | Console logs from a shared logging block, with the correlation id on every line written while a message is handled; no traces, no metrics ([spec 00 §3](../spec/references/00-architecture.md#3-inside-a-service)). | OpenTelemetry in `BuildingBlocks/Logging` and `EventBus.RabbitMq`. |
| G-23 | The inbox and the outbox are trimmed. | Both tables grow for ever. | A scheduled delete of old published and handled rows. |
| G-24 | Events carry a version per entity, so a consumer can ignore an older one. | Order is whatever the queue delivers; `UserBlocked` and `UserUnblocked` for one user are assumed to arrive in order. | A version column on accounts, carried in the events. |
| G-25 | A health check that includes the database and the broker; several instances per service. | `/health` answers without checking anything; one instance each. The outbox worker and the saga handlers are written to be safe with several. | Readiness checks; scale in Compose or Kubernetes. |
| G-26 | A build and test pipeline per service, and Kubernetes manifests or Helm charts in `deploy/`. | `deploy/` holds the Dockerfiles and one Compose file; checks run locally with `tool/checks.py`. | A CI workflow that runs `tool/checks.py`; a chart per service. |
