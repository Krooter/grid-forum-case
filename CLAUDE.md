# CLAUDE.md

A prototype of a forum's user reporting feature: four .NET 10 services behind an API gateway, each in four layers on EF Core with its own PostgreSQL database, talking through RabbitMQ, with the report flow run as a saga. It was built for an interview case (`docs/case.md`) with AI agents, on the spec-first workflow of `docs/development-workflow.md`. Build, run and test instructions are in [README.md](README.md).

## Spec, design and code must stay in sync

Two folders ([D-01](spec/decisions/D-01.md)):

- **`spec/`** is the **source of truth for behaviour**: the prototype **as built**.
- **`design/`** is **where it could go**: the target system design, which goes further than the prototype, and the list of what the target has and the prototype doesn't.

- **Layout:**
  - `spec/features/`: one doc per feature
  - `spec/references/`: architecture, the report saga, messages, the constitution
  - `spec/decisions/`: the decision log: one page per decision, `D-<n>.md`, and the index `20-decisions.md` with one line per decision (its title and a link to its page). To find the decisions on a topic, search the index and open only the pages that apply.
  - `design/`: the target design (30) and its gaps against the prototype (31)
  - Doc numbers are stable IDs, unique across both folders; don't renumber.
- **The as-built rule:** `spec/` says what the prototype does now. No priorities or build status, no "not built yet", no links into `design/`; those go to `design/`, which links into `spec/`. Every numbered spec doc starts with `<!-- spec: as-built -->`. `python3 tool/validate.py` checks it.
- **Every change that affects behaviour updates the spec in the same piece of work:**
  - a new or changed behaviour, route, error code, message or table → the relevant `spec/features/` or `spec/references/` doc, described as built;
  - a decision → a new page `spec/decisions/D-<next>.md`, titled `D-<n> · <title>`, and its line in `spec/decisions/20-decisions.md` with the same title; supersede old decisions, never edit them;
  - something built that `design/31-gaps.md` lists as missing → close or narrow that gap, pointing to the spec section.
- **A decision's status** is *Accepted* (the engineer decided or confirmed it), *Provisional* (an agent proposed it and it is in force, waiting for the engineer's confirmation) or *Superseded*. Only the engineer moves a decision to *Accepted*.
- **At the end of a task that touched `spec/` or `design/`,** `python3 tool/validate.py` passes.

## The constitution

`spec/references/12-constitution.md`, C-01 to C-10. The ones that are easiest to break:

- a service uses only its own database, and never calls another service over HTTP;
- a message is published only through the outbox (`IEventBus.Publish`), in the transaction of the change that causes it;
- every handler is safe to run twice;
- a rule that must hold under concurrency is a unique index or a row lock, not a read followed by a write;
- data access goes through EF Core: no SQL strings (no Dapper, `FromSql`, `ExecuteSql`, `NpgsqlCommand`);
- dependencies point inwards: Domain ← Application ← Infrastructure ← API.

## Code

The layout is [D-19](spec/decisions/D-19.md):

- `src/BuildingBlocks/`: shared libraries with no business rules. `Common.Domain` (entity base, unit of work), `EventBus` (message contracts in `Contracts/`, `IEventBus`, `IMessageHandler<T>`), `EventBus.RabbitMq` (outbox, inbox, RabbitMQ), `Persistence` (EF Core setup, migrations at startup, the row lock), `Web` (JWT check, controller base with the error format), `Logging`.
- `src/Gateways/ApiGateway`: the YARP gateway, the client's entry point ([D-21](spec/decisions/D-21.md)); it serves the forum client from `wwwroot`. Its tests are in `src/Gateways/ApiGateway.Tests`.
- `src/Clients/ForumWeb`: the forum client, Vite + Vue 3 + Vue Router (hash addresses) + TypeScript ([D-25](spec/decisions/D-25.md), [spec 06](spec/features/06-demo-page.md)). It calls only the gateway; `npm run build` writes it to the gateway's `wwwroot` (git-ignored); its logic has Vitest tests beside it. Exact versions in `package.json`, `package-lock.json` committed.
- `src/Services/<Service>/`: one service, four projects and its tests:
  - `<Service>.Domain`: entities and the rules they keep. No I/O, no packages.
  - `<Service>.Application`: the use cases the controllers call, the message handlers, the repository interfaces, the DTOs. No packages: no EF Core, no ASP.NET.
  - `<Service>.Infrastructure`: the `DbContext`, entity configurations, `Migrations/`, repositories, `DependencyInjection.cs`, and anything that talks to the outside.
  - `<Service>.API`: `Program.cs`, `Controllers/`, `Models/` (request bodies). Controllers derive from `ForumControllerBase`, are thin, and return errors with the `code` the spec names.
  - `<Service>.Tests`: the service's tests.
- `deploy/`: the Dockerfiles and `docker-compose.yml`.
- NuGet versions are in `Directory.Packages.props`; a project file names a package without a version.
- **EF Core only** ([D-18](spec/decisions/D-18.md)). A schema change is a model change plus a migration: `dotnet ef migrations add <Name> --project src/Services/<Service>/<Service>.Infrastructure --startup-project src/Services/<Service>/<Service>.Infrastructure --output-dir Migrations`. A row lock is `RowLock.LockAsync` ([D-22](spec/decisions/D-22.md)).
- Comments say why, and point at the spec section or the decision.

## Tests

`src/Services/<Service>/<Service>.Tests/`: the domain as plain unit tests, and the service in memory on a real PostgreSQL (Testcontainers; Docker must be running), with the broker off and messages delivered by the test. `tests/ArchitectureTests/`: the dependency rules. `tests/EndToEndTests/`: the whole flow through the gateway against the Compose stack, run only with `FORUM_E2E=1` ([D-13](spec/decisions/D-13.md)). Test names are sentences about behaviour.

While working, run the tests of the service you changed: `dotnet test src/Services/<Service>/<Service>.Tests`. Before calling a task done, run `python3 tool/checks.py`: `tool/validate.py`, the forum client's tests and build (Node 24), the .NET build, and every unit, service, architecture and gateway test.

## Workflow

Plan, then spec, then code, then verify (`docs/development-workflow.md`). The skills in `.claude/skills/` run each step: `forum-dev-plan`, `forum-dev-implement`, `forum-dev-verify`. Review rules are in `docs/review-rules.md`. Don't commit or push unless asked.
