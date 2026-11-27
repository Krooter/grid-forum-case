# Forum reporting prototype

Logged-in forum users report each other's posts. A user can report another user once; a report names one of that user's posts and gives a reason; when five different users have a valid report on someone, that account is blocked. Built for an interview case ([`docs/case.md`](docs/case.md)) as a small microservice system on .NET 10 and Entity Framework Core, with AI agents, on a spec-first workflow.

| If you want | Read |
|---|---|
| The system design (Part 1) | [`design/30-system-design.md`](design/30-system-design.md) |
| What the prototype does, exactly | [`spec/`](spec/README.md) |
| Why it is built this way, and what was rejected | [`spec/decisions/`](spec/decisions/20-decisions.md) |
| How it was built with AI agents | [`docs/ai-workflow.md`](docs/ai-workflow.md) |

## Architecture

Four services behind an API gateway, each with its own PostgreSQL database, that talk to each other only through messages on RabbitMQ. Handling a report crosses all four, as a saga that reports-service orchestrates.

```mermaid
flowchart LR
    client(["Client"])
    gw["API gateway :5100<br/>YARP, routes by path"]
    subgraph users["users-service"]
        uapi["Accounts, sign-in<br/>applies the block"] --- udb[("users-db")]
    end
    subgraph posts["posts-service"]
        papi["Posts<br/>validates the reported post"] --- pdb[("posts-db")]
    end
    subgraph reports["reports-service"]
        rapi["Reports, count per user<br/>saga orchestrator"] --- rdb[("reports-db")]
    end
    subgraph moderation["moderation-service"]
        mapi["Forum rules<br/>assesses the post"] --- mdb[("moderation-db")]
    end
    mq{{"RabbitMQ"}}
    claude(["Claude API<br/>optional"])

    client -- "HTTP + JWT" --> gw
    gw --> uapi & papi & rapi & mapi
    rapi -- "1 ValidatePost" --> mq --> papi
    papi -- "2 PostValidated" --> mq --> rapi
    rapi -- "3 AssessReport" --> mq --> mapi
    mapi -- "4 ReportAssessed" --> mq
    rapi -- "5 BlockUser, at five" --> mq --> uapi
    uapi -- "6 UserBlocked" --> mq
    mapi -.-> claude
```

| Service | Owns | In the report flow |
|---|---|---|
| **api-gateway** | Nothing | The one address a client uses; routes by path |
| **users-service** | Accounts, sign-in, the blocked status | Applies the block; publishes `UserBlocked` |
| **posts-service** | Posts and their replies | Says whether the reported post or reply is by the reported user |
| **reports-service** | Reports, the count per reported user, the saga | Stores the report, enforces "once", counts, asks for the block |
| **moderation-service** | Forum rules, assessments | Says whether the post breaks a rule (Claude, or keywords) |

- **A database per service.** A service never reads another's data; posts-service and reports-service keep their own list of blocked accounts, fed by events.
- **Messages only.** No service calls another over HTTP. A message leaves through a transactional **outbox** and is received through an idempotent **inbox**, so a state change and its message can't come apart and a message delivered twice is handled once.
- **A saga, not a distributed transaction.** Store, validate, assess, count, block: five local transactions joined by messages. A step that fails is compensated: an invalid report is rejected and frees the reporter's slot; a refused block is taken back.

**Inside a service:** four projects with dependencies pointing inwards, on Entity Framework Core.

| Project | What is in it |
|---|---|
| `<Service>.Domain` | Entities and the rules they keep: the saga's state machine, the threshold, what a valid report is. No I/O. |
| `<Service>.Application` | The use cases the controllers call, the message handlers, the repository interfaces. No EF Core, no ASP.NET. |
| `<Service>.Infrastructure` | The EF Core context, entity configurations, migrations, repositories; the Claude client in moderation. |
| `<Service>.API` | `Program.cs` and thin controllers in `Controllers/`. |

Each service applies its own EF Core migrations when it starts. `tests/ArchitectureTests` fails the build when a layer reaches outwards or a service references another.

More: [architecture](spec/references/00-architecture.md), [the saga](spec/references/10-report-saga.md) with its sequence and state diagrams, [messages, outbox and inbox](spec/references/11-messages.md).

### The two rules that matter

| Requirement | How it holds | Decision |
|---|---|---|
| **One report per reporter and reported user; duplicates don't count** | A partial unique index on `reports (reporter_id, reported_user_id)` over live reports, declared in the EF model. The service saves the report and turns the refused row into 409 `duplicate-report`; it never checks first. A refused report adds no row, so there is nothing to count. | [D-06](spec/decisions/D-06.md) |
| **Five different reporters block the account** | In the transaction that accepts a report: lock the reported user's row, recount the accepted reports from the table, and at five set `block_requested_at` and put `BlockUser` in the outbox. The lock orders concurrent acceptances; the flag sends the command once; users-service ignores a repeat. With EF Core and no SQL strings, the lock is an update of the row. | [D-08](spec/decisions/D-08.md), [D-22](spec/decisions/D-22.md) |

Both are tested under concurrency, and both tests fail when the index or the lock is removed ([`docs/ai-workflow.md` §5](docs/ai-workflow.md#5-validation)).

## Assumptions

The case leaves these open. Each is a decision with its alternatives, marked *Provisional* until confirmed.

| Question | Assumption | Decision |
|---|---|---|
| What does blocking mean? | The account can't sign in and can't write (post, edit, delete, report). It can still read with a token it already has. Its posts are kept and leave the post list. Nothing is deleted; support can lift the block. Support accounts can't be blocked by reports. | [D-09](spec/decisions/D-09.md) |
| Does a rejected report use up the reporter's one report? | No. "Once" applies to live reports (pending or accepted). After a rejection or a withdrawal the reporter can report that user again, about another post; never the same post twice. | [D-07](spec/decisions/D-07.md) |
| What counts towards five? | Accepted reports only: the post is by the reported user and breaks a forum rule. Pending, rejected, withdrawn and resolved reports don't. | [D-08](spec/decisions/D-08.md), [D-11](spec/decisions/D-11.md) |
| Is a duplicate an error? | Yes: 409, with the id of the existing report. | [D-06](spec/decisions/D-06.md) |
| What does the reporter get back? | 202 and a report id. The post and the rules are checked afterwards; `GET /reports/{id}` shows the outcome and the path the saga took. | [D-17](spec/decisions/D-17.md) |
| What happens after an unblock? | The reports that led to the block become `Resolved` and the count starts from zero. | [D-10](spec/decisions/D-10.md) |
| Who is "logged in"? | A request with a JWT from users-service; the gateway forwards it and every service checks it with a shared key. | [D-12](spec/decisions/D-12.md) |
| Can a user report themself, or a blocked user? | No: 400 `cannot-report-self`, 409 `user-already-blocked`. | [spec 03 §2](spec/features/03-reporting.md#2-filing-a-report) |

### The forum rules (optional extension)

`R1-harassment`, `R2-spam`, `R3-personal-data`, `R4-threats`, defined in [spec 05 §1](spec/features/05-moderation.md#1-the-forum-rules). With `ANTHROPIC_API_KEY` set, Claude assesses each reported post against them; without it, or when the call fails, a keyword assessor does. The demo shows an accepted report (an advertisement, `R2-spam`) and a rejected one (a harmless opinion, `no-violation`).

## Run it

Needs Docker with Compose; Node 24 only to run the checks or work on the client. On macOS without Docker Desktop: `brew install colima docker docker-compose docker-buildx`, add `"cliPluginsExtraDirs": ["/opt/homebrew/lib/docker/cli-plugins"]` to `~/.docker/config.json`, then `colima start --cpu 4 --memory 6`.

From the project root:

```bash
docker compose -f deploy/docker-compose.yml up --build -d
```

Then open **http://localhost:5100/**: the forum ([spec 06](spec/features/06-demo-page.md)). Register, start a thread, reply, report a post or a reply, and follow it in *My reports*. Sign in as `maria` / `support-local-only` (Maria Ionescu, the support account) for the support area: every report with its verdict, the reported users with Unblock, and the rules. Blocking a user from the forum takes five reporter accounts; use separate private windows, or the scripted demo:

```bash
scripts/demo.sh
```

The demo (needs `curl` and `jq`) registers seven users through the gateway and walks through the case: a report, a duplicate, a rejected report, four reports without a block, the fifth with one, what blocked means, and an unblock. `PAUSE=1 scripts/demo.sh` waits for Enter between steps.

| What | Where |
|---|---|
| The forum | `http://localhost:5100/` |
| The API, through the gateway | `http://localhost:5100` (`/users`, `/auth`, `/posts`, `/reports`, `/reported-users`, `/rules`, `/assessments`, `/health`) |
| The services directly, for looking inside | `http://localhost:5101` to `5104` |
| RabbitMQ management UI | `http://localhost:15672`, `guest` / `guest` |
| The databases, from the host | ports 5441 to 5444; user, password and database as in `deploy/docker-compose.yml` |
| Support account | `maria` / `support-local-only` (Maria Ionescu) |

To let Claude assess the reports, start with a key in the environment: `ANTHROPIC_API_KEY=... docker compose -f deploy/docker-compose.yml up -d`. To stop and drop the databases: `docker compose -f deploy/docker-compose.yml down -v`.

Every password and key in the Compose file is for local use only.

**Working on the client:** `cd src/Clients/ForumWeb && npm ci && npm run dev` serves it on `http://localhost:5173` with hot reload, forwarding the API to the gateway on 5100. `npm run build` writes it to the gateway's `wwwroot`; a gateway started with `dotnet run` serves no client until then.

## Tests

```bash
python3 tool/checks.py
```

runs `tool/validate.py` (spec and decision log consistency, no SQL strings, the project layout), the forum client's tests and build, the .NET build, and the unit, service, architecture and gateway tests. The service tests start their own PostgreSQL with Testcontainers, so Docker must be running; they don't need the Compose stack. The client needs Node 24 and npm.

```bash
python3 tool/checks.py --e2e
```

also runs the end-to-end tests, through the gateway, against the running Compose stack.

| Tests | What they cover | Count |
|---|---|---|
| `src/Services/Reports/Reports.Tests` | The saga's state machine and the threshold as domain tests; filing, duplicates (also twenty at once), the count, the block at five (also eight acceptances at once), redelivery, compensation, unblock, withdrawal | 64 |
| `src/Services/Users/Users.Tests` | The account's rules; registration, sign-in, the `BlockUser` handler, unblock, the support seed | 139 |
| `src/Services/Posts/Posts.Tests` | A post's and a reply's rules; posts and replies CRUD, the thread order, a reply to a deleted post, blocked authors, `ValidatePost` for posts and replies | 121 |
| `src/Services/Moderation/Moderation.Tests` | A rule's validity, the keyword assessor, the rules API, `AssessReport`, the Claude assessor against a fake HTTP handler | 162 |
| `src/Gateways/ApiGateway.Tests` | The gateway serves the forum client at `/` and still sends the API paths to the services | 8 |
| `src/Clients/ForumWeb` (Vitest) | The client's call function, the session, the support guard, the error sentences, the report statuses in words, polling | 28 |
| `tests/ArchitectureTests` | The layers point inwards; controllers go through the application layer; no service references another; the broker and SQL stay where they belong | 29 |
| `tests/EndToEndTests` | The whole flow through the gateway, RabbitMQ and four databases: five reporters block, a duplicate doesn't count, a report must name the user's post, only violations count, unblock, a refused block is compensated, a report on a reply counts | 7 |

The tests named in the case:

- **Duplicate reports:** `ReportingTests.A_second_report_on_the_same_user_is_refused_whatever_the_post`, `A_duplicate_report_does_not_increase_the_count`, `Of_many_reports_sent_at_the_same_moment_by_one_reporter_exactly_one_gets_in`.
- **Blocking at five distinct reporters:** `BlockingTests.Four_accepted_reports_do_not_block`, `The_fifth_accepted_report_from_a_different_user_asks_users_service_to_block_the_account`, `Five_reports_by_the_same_user_are_one_report_and_do_not_block`, `Reports_accepted_at_the_same_moment_are_all_counted_and_block_once`; end to end, `ReportingFlowTests.Five_different_reporters_block_the_account`.

## Layout

| Path | What |
|---|---|
| `src/BuildingBlocks/` | Shared libraries with no business rules: `Common.Domain`, `EventBus` (contracts and abstractions), `EventBus.RabbitMq` (outbox, inbox, RabbitMQ), `Persistence` (EF Core setup, the row lock), `Web` (JWT check, error format), `Logging` |
| `src/Gateways/ApiGateway` | The YARP gateway; it also serves the forum client from `wwwroot` |
| `src/Clients/ForumWeb` | The forum client: Vite, Vue 3, Vue Router, TypeScript; built into the gateway's `wwwroot` |
| `src/Services/<Service>/` | One service: `<Service>.API`, `.Application`, `.Domain`, `.Infrastructure`, `.Tests` |
| `deploy/` | `docker-compose.yml`; Dockerfiles for the database images, the service images, and the gateway with the client |
| `tests/` | `ArchitectureTests`, `EndToEndTests`, and the helpers the service tests share (`Testing`) |
| `Directory.Build.props`, `Directory.Packages.props` | The target framework and every NuGet version, once |
| `spec/` | The specification, as built, and the decision log |
| `design/` | The target system design and its gaps against the prototype |
| `plan/` | Stories, plans and the briefs given to subagents |
| `docs/` | The case, the workflow, the review rules, the AI workflow record |
| `.claude/skills/`, `CLAUDE.md` | The agent's skills and standing instructions |
| `tool/` | `validate.py`, `checks.py` |
| `scripts/demo.sh` | The demo |

## What is not there

A prototype: a gateway that only routes, migrations applied at startup, no saga timeouts, no retry with backoff, one instance per service, no tracing, no CI pipeline or Kubernetes manifests. The full list, with what closing each gap would take, is [`design/31-gaps.md`](design/31-gaps.md). The Claude assessor is tested against a fake and has not been run against the real API.
