<!-- spec: as-built -->
# 12 — Constitution

The rules every change keeps, C-01 to C-10. A change that breaks one is a blocker in a review (`docs/review-rules.md`). A rule changes only through a decision.

| ID | Rule | Checked by |
|---|---|---|
| C-01 | **A service uses only its own database.** No connection string of another service's database, no shared tables, no query across databases. | Review; each service's configuration has one connection string. |
| C-02 | **Services talk only through messages.** No service calls another service's HTTP API. Message types live in `BuildingBlocks/EventBus/Contracts`. | Review; `tool/validate.py` fails on an `HttpClient` in a service, except in `Moderation.Infrastructure`, which uses one for the Claude API. `tests/ArchitectureTests` fails when a service's assembly depends on another service's. |
| C-03 | **A message is published only through the outbox,** in the transaction of the change that causes it: application code calls `IEventBus.Publish` and never touches the broker. | Review; only `BuildingBlocks/EventBus.RabbitMq` references `RabbitMQ.Client`. |
| C-04 | **Every handler is safe to run twice.** It runs through the message dispatcher, and its own logic also tolerates a repeat. | Service tests deliver a message twice. |
| C-05 | **A rule that must hold under concurrency is enforced by the database:** a unique index or a row lock ([D-22](../decisions/D-22.md)), not a read followed by a write. | Review; the concurrency tests in each service's test project. |
| C-06 | **The building blocks hold no business rules and no data.** `EventBus/Contracts` is message types; the rest is plumbing. | Review. |
| C-07 | **No secret in the code.** Keys and passwords come from configuration; the values in `docker-compose.yml` are for local use only. | Review. |
| C-08 | **The spec changes with the code.** Behaviour that changes is described in `spec/` in the same change, as built. | `tool/validate.py`; review. |
| C-09 | **Data access goes through EF Core** ([D-18](../decisions/D-18.md)). No SQL strings in the code: no Dapper, `FromSql`, `ExecuteSql` or `NpgsqlCommand`. The schema is the EF model and reaches the database as migrations. | `tool/validate.py` fails on a SQL API in `src/`. |
| C-10 | **Dependencies point inwards** ([D-19](../decisions/D-19.md)). Domain depends on nothing but `Common.Domain`. Application depends on Domain and the event bus abstractions, never on EF Core, ASP.NET or Infrastructure. Infrastructure depends on Application. API depends on Application and Infrastructure; a controller holds no business rule and no data access. | `tests/ArchitectureTests`. |
