---
story: S-004
title: Layered services on EF Core, with controllers and a gateway
status: approved
approved-by: Cristian Voroneanu
approved-date: 2026-11-27
spec: [spec/references/00-architecture.md, spec/references/10-report-saga.md, spec/references/11-messages.md, spec/references/12-constitution.md, spec/features/01-accounts.md, spec/features/02-posts.md, spec/features/03-reporting.md, spec/features/04-blocking.md, spec/features/05-moderation.md]
gaps: [G-01, G-07, G-22]
---

## Summary

Restructure the repository to the engineer's layout, and move every service from one minimal API project with Dapper to four projects on EF Core with controllers. reports-service is moved first, as the reference; the other three are delegated with a brief each. A YARP gateway, a logging building block and architecture tests are added. Behaviour doesn't change, so the existing tests are the acceptance test.

## Requirements

| Criterion | What it needs | Tasks | Tests |
|---|---|---|---|
| AC-1 | Four projects per service | T3, T4 | `tests/ArchitectureTests/LayerTests.cs`; `tool/validate.py` |
| AC-2 | Controllers on `ForumControllerBase` | T3, T4 | `LayerTests.Controllers_live_in_the_controllers_folder_and_go_through_the_application_layer` |
| AC-3 | EF Core contexts, repositories, outbox and inbox as entities | T2, T3, T4 | `tool/validate.py` (C-09); `LayerTests.Only_the_event_bus_building_block_talks_to_the_broker_and_no_service_uses_dapper` |
| AC-4 | Migrations per service, applied at startup | T2, T3, T4 | Every service test starts from an empty PostgreSQL; the end-to-end run starts from empty volumes |
| AC-5 | Nothing else | T3, T4, T7 | The service tests of S-001 to S-003, moved unchanged; the mutation checks repeated |
| AC-6 | `src/Gateways/ApiGateway` | T5 | `tests/EndToEndTests`, which use only the gateway |
| AC-7 | The layout | T2, T6 | `tool/validate.py` |
| AC-8 | NetArchTest rules | T5 | `tests/ArchitectureTests` |

## Current state

S-001 to S-003, as built: `src/Forum.Contracts`, `src/Forum.BuildingBlocks`, `src/Services/<Service>/<Service>.Api` with `Endpoints.cs` and a store class of SQL, `db/schema.sql` baked into the database images, 352 service tests and 6 end-to-end tests.

## Spec change

- New decisions D-18 (EF Core), D-19 (four projects, controllers, the layout), D-20 (migrations at startup), D-21 (the gateway), D-22 (row locks and inserts through EF Core). D-16 superseded.
- `spec/references/12-constitution.md`: C-09 (EF Core only) and C-10 (dependencies point inwards); C-02, C-03, C-05 and C-06 reworded for the new names.
- `spec/references/00-architecture.md`: the gateway in §1 and the diagram; §3 rewritten for the four projects and the building blocks; §4 for `deploy/`, ten containers and migrations at startup; §5 for the test locations and the architecture tests.
- `spec/references/10-report-saga.md` §4: the saga's history is a table, `report_saga_steps`. `spec/references/11-messages.md` §3: the outbox and inbox through EF Core.
- The feature docs: where the code is. No behaviour changes.

## Tasks

- [x] **T1 · Spec:** the decisions and the spec change above.
- [x] **T2 · Building blocks:** `Common.Domain`, `EventBus`, `EventBus.RabbitMq`, `Persistence`, `Web`, `Logging`; `Directory.Packages.props`; `tests/Testing`.
- [x] **T3 · reports-service,** the reference: `Reports.Domain`, `Reports.Application`, `Reports.Infrastructure` with its migration, `Reports.API` with controllers, `Reports.Tests`.
- [x] **T4 · users-service, posts-service, moderation-service:** delegated; briefs [`layers-README.md`](../briefs/layers-README.md) and one per service.
- [x] **T5 · Gateway and architecture tests:** `src/Gateways/ApiGateway`, `tests/ArchitectureTests`.
- [x] **T6 · Deploy:** `deploy/docker/`, `deploy/docker-compose.yml`; end-to-end tests and the demo through the gateway; `tool/validate.py`.
- [x] **T7 · Self-check:** `python3 tool/checks.py --e2e`, the demo, the mutation checks.

## Tests

- **Automated:** as in the table.
- **Mutation checks, by hand:** remove the row lock in `ReportedUserRepository.LockAsync` and run `Reports_accepted_at_the_same_moment_are_all_counted_and_block_once`; remove the filter-and-unique of `ux_reports_live_per_reporter_and_user` and run the duplicate tests. Results in [`docs/ai-workflow.md`](../../docs/ai-workflow.md).

## Risks and open questions

- EF Core can't express `FOR UPDATE` or `ON CONFLICT`; D-22 is the agent's answer and is *Provisional*.
- The outbox worker loses `SKIP LOCKED`: two instances could publish a row twice. The inbox absorbs it.

## Out of scope

As the story.

## Implementation notes

- Asked for by the engineer after reviewing the first version: "We should use entity framework not raw sql executions", "Each api (microservice) should have Controllers folders please instead of Endpoints", and the folder structure. The agent asked which of the layout's other parts to build (the engineer chose the gateway and the logging block, not CI or Kubernetes) and how the schema should reach the database (migrations at startup).
- Like the earlier plans, this one was written by the agent in the session and not approved before implementation.
- The saga's history moved from a JSON column to its own table, `report_saga_steps`: plain rows map more simply in EF Core than a JSON list, and the API's answer is the same.
- The pure functions of the old `ReportSaga` (state and reply in, next step out) became methods on the `ReportSaga` and `ReportedUser` entities; the commands they returned are now sent by the handlers in the application layer, so the Domain doesn't reference the message contracts.
