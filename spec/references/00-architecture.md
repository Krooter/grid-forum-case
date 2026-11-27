<!-- spec: as-built -->
# 00 — Architecture

Four services behind an API gateway, each with its own PostgreSQL database, that talk to each other only through messages on RabbitMQ. Everything runs in Docker with Compose ([D-02](../decisions/D-02.md)).

## 1. Services

| Service | Port | Database | Owns | Sends | Handles |
|---|---|---|---|---|---|
| users-service | 5101 | `users-db` (5441) | Accounts, sign-in, the blocked status ([01](../features/01-accounts.md)) | `UserBlocked`, `UserBlockFailed`, `UserUnblocked` | `BlockUser` |
| posts-service | 5102 | `posts-db` (5442) | Posts and their replies, its list of blocked authors ([02](../features/02-posts.md)) | `PostValidated`, `PostValidationFailed` | `ValidatePost`, `UserBlocked`, `UserUnblocked` |
| reports-service | 5103 | `reports-db` (5443) | Reports, the report saga, the count per reported user ([03](../features/03-reporting.md), [04](../features/04-blocking.md)) | `ValidatePost`, `AssessReport`, `BlockUser` | `PostValidated`, `PostValidationFailed`, `ReportAssessed`, `UserBlocked`, `UserBlockFailed`, `UserUnblocked` |
| moderation-service | 5104 | `moderation-db` (5444) | Forum rules, assessments ([05](../features/05-moderation.md)) | `ReportAssessed` | `AssessReport` |

**The API gateway** listens on port 5100 and is the only address a client uses ([D-21](../decisions/D-21.md)). It is a YARP reverse proxy that routes by path and forwards the request unchanged, `Authorization` header included; each service checks the token itself. It also serves the forum client's files from its web root, ahead of the routes ([06](../features/06-demo-page.md), [D-25](../decisions/D-25.md)). It has no business rules and no database.

| Path | Goes to |
|---|---|
| `/users`, `/auth` | users-service |
| `/posts`, `/replies` | posts-service |
| `/reports`, `/reported-users` | reports-service |
| `/rules`, `/assessments` | moderation-service |
| `/`, `/assets/` | the forum client's files ([06](../features/06-demo-page.md)) |

`GET /health` on the gateway answers for the gateway itself. The services' own ports (5101 to 5104) and the databases' ports (in brackets) are published on the host for looking inside during a demo; a service reaches only its own database, by its Compose name.

**Rules of the split** ([D-03](../decisions/D-03.md), [D-04](../decisions/D-04.md), [12](12-constitution.md)):

- A service reads and writes only its own database. What it needs to know about another service's data, it keeps as its own copy, fed by events: posts-service and reports-service each keep the ids of the blocked accounts.
- No service calls another service's HTTP API. A client calls the gateway, which forwards to one service; the services exchange commands and events through the broker.
- A message leaves a service through its outbox and enters through its inbox ([11 §3](11-messages.md#3-outbox-and-inbox)), so a state change and its messages can't come apart, and a message handled twice changes nothing.
- The one flow that crosses services, handling a report, is a saga that reports-service orchestrates ([10](10-report-saga.md), [D-05](../decisions/D-05.md)).

## 2. Diagram

```mermaid
flowchart LR
    client(["Client<br/>the forum client, curl, demo.sh, tests"])
    gw["API gateway :5100<br/>routes by path"]

    subgraph users["users-service :5101"]
        uapi["Accounts, sign-in<br/>applies the block"]
        udb[("users-db")]
        uapi --- udb
    end
    subgraph posts["posts-service :5102"]
        papi["Posts<br/>validates the reported post"]
        pdb[("posts-db")]
        papi --- pdb
    end
    subgraph reports["reports-service :5103"]
        rapi["Reports, count per user<br/>saga orchestrator"]
        rdb[("reports-db")]
        rapi --- rdb
    end
    subgraph moderation["moderation-service :5104"]
        mapi["Forum rules<br/>assesses the post"]
        mdb[("moderation-db")]
        mapi --- mdb
    end

    mq{{"RabbitMQ<br/>topic exchange 'forum'"}}
    claude(["Claude API<br/>optional"])

    client -- "HTTP + JWT" --> gw
    gw --> uapi
    gw --> papi
    gw --> rapi
    gw --> mapi

    rapi -- "ValidatePost, AssessReport, BlockUser" --> mq
    mq -- "PostValidated, PostValidationFailed, ReportAssessed,<br/>UserBlocked, UserBlockFailed, UserUnblocked" --> rapi
    mq -- "ValidatePost, UserBlocked, UserUnblocked" --> papi
    papi -- "PostValidated, PostValidationFailed" --> mq
    mq -- "AssessReport" --> mapi
    mapi -- "ReportAssessed" --> mq
    mq -- "BlockUser" --> uapi
    uapi -- "UserBlocked, UserBlockFailed, UserUnblocked" --> mq
    mapi -. "HTTPS" .-> claude
```

Each arrow into or out of RabbitMQ passes through the sending service's outbox table and the receiving service's inbox table.

## 3. Inside a service

Every service is four projects on .NET 10, with dependencies pointing inwards only ([D-19](../decisions/D-19.md), C-10), and its tests beside them:

| Project | What is in it | Depends on |
|---|---|---|
| `<Service>.Domain` | The entities and the rules they keep: a report's statuses, the saga's state machine, the threshold, what a valid username or post is. No I/O; the time is passed in. | `Common.Domain` |
| `<Service>.Application` | The use cases: a service class that the controllers call, the message handlers (`IMessageHandler<T>`), the repository interfaces, the DTOs and result types. | Domain, `EventBus` |
| `<Service>.Infrastructure` | The EF Core `DbContext`, the entity configurations (tables, indexes, check constraints, seed data), the migrations, the repositories, `DependencyInjection.cs`, and anything that talks to the outside (moderation's Claude client). | Application, `Persistence`, `EventBus.RabbitMq` |
| `<Service>.API` | `Program.cs`, the controllers in `Controllers/`, the request bodies in `Models/`. A controller reads the caller from the token, calls an application service and turns its result into a status code. | Application, Infrastructure, `Web`, `Logging` |
| `<Service>.Tests` | The service's tests (§5). | API |

**Data access is EF Core** ([D-18](../decisions/D-18.md), C-09): LINQ and tracked entities, with no SQL strings in the code. The two things that need more than a query are done as [D-22](../decisions/D-22.md) says: a row lock is an update of the row's `updated_at` (`RowLock.LockAsync`), taken before the entity is loaded; a unique index that refuses a row surfaces as `UniqueConstraintException` from `IUnitOfWork.SaveChangesAsync`.

**The building blocks,** `src/BuildingBlocks/`, are what the services share. They hold no business rules and no data (C-06):

| Building block | What it is |
|---|---|
| `Common.Domain` | `Entity<TId>`, `IAggregateRoot`, `IUnitOfWork` and `UniqueConstraintException`. |
| `EventBus` | The message types in `Contracts/` ([11 §1](11-messages.md#1-contracts)), and the abstractions the application layer uses: `IMessage`, `IEventBus`, `IMessageHandler<T>`. No packages. |
| `EventBus.RabbitMq` | The outbox and inbox as EF entities, the dispatcher, the outbox publisher, the RabbitMQ publisher and consumer ([11 §3](11-messages.md#3-outbox-and-inbox)). |
| `Persistence` | The EF Core setup shared by every context (PostgreSQL, snake_case names), the unit of work on EF, the migration runner, the row lock, and the clock: the system's, cut to the microsecond PostgreSQL keeps, so a time in a response or a message equals the one read back later. |
| `Web` | The JWT check, `ForumControllerBase` with the error format, `/health`. |
| `Logging` | The console logging every service and the gateway use: one line per entry, one line per HTTP request (method, path, status, time, caller), and one per handled message with its correlation id. `Logging:Format=json` switches to JSON lines with scopes. EF Core's own error entries for a refused row are silenced: a unique index refusing a row is an expected answer. |

NuGet versions are in `Directory.Packages.props`, once for the whole solution.

## 4. Deployment

`deploy/docker-compose.yml` starts ten containers. It is run from the project root: `docker compose -f deploy/docker-compose.yml up --build -d`.

| Container | Image | Built from |
|---|---|---|
| `api-gateway` | `soft-test/api-gateway` | `deploy/docker/gateway.Dockerfile`: a Node stage builds the forum client (`src/Clients/ForumWeb`), a .NET stage publishes the gateway with the client in its `wwwroot` |
| `rabbitmq` | `rabbitmq:4-management-alpine` | the public image; the management UI is on port 15672 (`guest` / `guest`) |
| `users-db`, `posts-db`, `reports-db`, `moderation-db` | `soft-test/<service>-db` | `deploy/docker/db.Dockerfile`: `postgres:17-alpine` with that service's database name and user and a health check. The image holds no tables. |
| `users-service`, `posts-service`, `reports-service`, `moderation-service` | `soft-test/<service>-service` | `deploy/docker/service.Dockerfile`: a two-stage build of the service's API project with the building blocks |

- **The schema comes from the service.** When a service starts it applies its own EF Core migrations to its database, before its background workers start ([D-20](../decisions/D-20.md)). A new migration is applied at the next start; the data stays.
- A service starts after its database and RabbitMQ report healthy; the gateway starts after the services.
- Each database keeps its data in a named volume. `docker compose -f deploy/docker-compose.yml down -v` removes the volumes.
- Configuration comes from the environment in the Compose file: the connection string, the broker address, `Jwt__Secret`, the gateway's four destinations, and for moderation-service `ANTHROPIC_API_KEY`, passed through from the host when it is set. The secrets in the file are for local use only.

## 5. Tests

Five kinds: the first four are [D-13](../decisions/D-13.md)'s, the client tests come with the web client ([D-23](../decisions/D-23.md), [D-25](../decisions/D-25.md)):

| Kind | Where | Needs | Covers |
|---|---|---|---|
| Unit | `src/Services/<Service>/<Service>.Tests/`, the tests of the domain | nothing | The saga's state machine, the threshold rule and the other domain rules, on the entities, with no database; the keyword assessor. |
| Service | `src/Services/<Service>/<Service>.Tests/` | Docker | One service in memory on a real PostgreSQL started by Testcontainers. The service applies its migrations when it starts, as in Docker. The broker is off: a test delivers a message through the same dispatcher the consumer uses, and reads the outbox to see what the service sent. |
| Architecture | `tests/ArchitectureTests/` | nothing | The dependency rules of C-02, C-03, C-09 and C-10 on the compiled assemblies: the layers point inwards, controllers go through the application layer, no service references another. |
| Client | `src/Clients/ForumWeb/src/*.test.ts` and `src/Gateways/ApiGateway.Tests/` | Node 24 for the Vitest tests; nothing for the gateway tests, which use a stub page | The forum client's logic without a browser, with Vitest: the call function, the session, the router's support guard, the error sentences, the report statuses in words, the polling; and that the gateway serves the client at `/` without hiding an API route ([06](../features/06-demo-page.md)). |
| End to end | `tests/EndToEndTests/` | the Compose stack | The whole flow through the gateway, RabbitMQ and four databases: five reporters block a user, a duplicate doesn't count, a rejected report doesn't count, a failed block is compensated, an unblock resets the count. They run only with `FORUM_E2E=1`. |

`python3 tool/checks.py` runs `tool/validate.py`, the client's tests and build, the .NET build and the unit, service, architecture and gateway tests.
