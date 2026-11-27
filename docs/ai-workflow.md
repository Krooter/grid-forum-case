# AI workflow record

How this prototype was built with AI agents, story by story: the instruction that started each story, the questions the agent asked and the engineer's answers, the plan, what the agent proposed and what became of it, and how the result was verified. The method is in [`development-workflow.md`](development-workflow.md); this is the record of one run of it.

**How to read it.** The work is six stories ([`plan/`](../plan/README.md)), each with a plan made by the `forum-dev-plan` skill, built with `forum-dev-implement` and checked with `forum-dev-verify`. Every plan is approved by the engineer, Cristian Voroneanu, but not every plan was approved at the same point:

- **S-005 and S-006** were planned first and approved before any code was written. The engineer changed both plans before approving them.
- **S-001 to S-004** were built in two long sessions, on the instruction to complete the case in one go. The agent wrote the spec before the code and the plans alongside it. The engineer reviewed the result, sent back three structural changes (which became S-004), and approved the four plans against the built code on 2026-11-27.

Each plan's implementation notes record which of the two it was.

## 1. Setup

| | |
|---|---|
| Tool | Claude Code, desktop app, on macOS |
| Lead agent | Wrote the spec, the decisions, the shared libraries, reports-service and its tests, the Docker setup, the end-to-end tests, the design, the skills and these docs; briefed and reviewed the subagents |
| Subagents | Three, in parallel, one service each (users, posts, moderation), in S-001 to S-003 and again in S-004 |
| Standing instructions | [`CLAUDE.md`](../CLAUDE.md), the [constitution](../spec/references/12-constitution.md) (C-01 to C-10), the [review rules](review-rules.md) |
| Skills | [`.claude/skills/`](../.claude/skills/): `forum-dev-plan`, `forum-dev-implement`, `forum-dev-verify` |
| Decision log | [`spec/decisions/`](../spec/decisions/20-decisions.md): one page per decision; *Accepted* means the engineer decided or confirmed it, *Provisional* means the agent proposed it and it waits for the engineer |

## 2. The method

```
story (plan/stories/S-n)  →  forum-dev-plan  →  plan/S-n/plan.md  →  engineer approves
   →  forum-dev-implement: spec first, then code and tests, then the decision log
   →  forum-dev-verify: acceptance criteria, spec against code, constitution, tests
   →  python3 tool/checks.py
```

A plan names the spec change (written before the code), the tasks, the test for every acceptance criterion, the risks, and what is out of scope. A decision the agent takes while planning or building goes to the decision log as *Provisional*; only the engineer makes it *Accepted*.

| Story | Started by | Plan approved | Built by |
|---|---|---|---|
| [S-001](../plan/stories/S-001-report-a-user.md) · Report a user, once | The case and the engineer's brief | 2026-11-27, after the build | Lead agent + 2 subagents |
| [S-002](../plan/stories/S-002-block-at-five-reports.md) · Block at five reports | The case | 2026-11-27, after the build | Lead agent + users subagent |
| [S-003](../plan/stories/S-003-only-valid-reports-count.md) · Only valid reports count | The engineer's answer: "Yes, pluggable" | 2026-11-27, after the build | Lead agent + moderation subagent |
| [S-004](../plan/stories/S-004-layers-ef-core-controllers.md) · Layers, EF Core, controllers, gateway | The engineer's review of S-001 to S-003 | 2026-11-27, after the build | Lead agent + 3 subagents |
| [S-005](../plan/stories/S-005-demo-web-page.md) · A demo web page | The engineer's request | 2026-11-25, **before the code**, after one change | Lead agent, new session |
| [S-006](../plan/stories/S-006-forum-ui-with-replies.md) · A forum UI with replies | The engineer's review of S-005 | 2026-11-25, **before the code**, after one change | Lead agent, same session |

## 3. Story by story

### S-001 · Report a user, once ([plan](../plan/S-001/plan.md))

**The instruction.** The session's first message, with the case pasted under it (one project name replaced by "[the client project]"):

>
> Idealy at the end we need a pet project, which was done by agentic workflow. The infrastructure should be a simple simulation with a microservice infrastructure which is communication thorugh events, each microservice with their own database, simple cruds on each microservice, with implemented saga patern.

**The agent's questions and the engineer's answers.**

| Question | Options offered | Answer |
|---|---|---|
| Which stack? The machine has .NET 10, Node 24 and Dart; there is no Docker, so the broker and the databases would be simulated with SQLite files and a small broker process. | .NET 10 (recommended), TypeScript on Node 24, Dart | "We would like to have docker still so install docker as well and create images for microservice db, also we need a queue for messages in docker." |
| Should the optional AI moderation be built as a saga step? | Yes, pluggable (recommended); yes, rules only; no | "Yes, pluggable" (S-003) |

The first answer **rejected** the agent's proposal and became [D-02](../spec/decisions/D-02.md): Docker, a PostgreSQL image per service, RabbitMQ. The brief itself became [D-15](../spec/decisions/D-15.md). Both are *Accepted*.

**The plan.** Spec first: the architecture, the saga, the messages, the constitution, and the feature docs for accounts, posts and reporting. Then the shared libraries (contracts, outbox, inbox, RabbitMQ, JWT check), reports-service as the reference, and users-service and posts-service by subagents from written briefs.

**What the agent proposed.**

| Decision | Status |
|---|---|
| Four services, each with its own database ([D-03](../spec/decisions/D-03.md)) | Provisional |
| Messages only, through an outbox and an inbox ([D-04](../spec/decisions/D-04.md)) | Provisional |
| The report flow as a saga orchestrated by reports-service ([D-05](../spec/decisions/D-05.md)) | Provisional |
| One report per reporter and reported user, enforced by a partial unique index ([D-06](../spec/decisions/D-06.md)) | Provisional |
| A rejected, withdrawn or resolved report frees the slot ([D-07](../spec/decisions/D-07.md)) | Provisional |
| "Logged in" is a JWT signed by users-service with a shared key ([D-12](../spec/decisions/D-12.md)) | Provisional |
| The message contracts are one shared assembly ([D-14](../spec/decisions/D-14.md)) | Provisional |
| A report is answered with 202 and decided afterwards ([D-17](../spec/decisions/D-17.md)) | Provisional |
| .NET 10 minimal APIs, Dapper, hand-written messaging ([D-16](../spec/decisions/D-16.md)) | Superseded in S-004 |

**Verified by.** `Of_many_reports_sent_at_the_same_moment_by_one_reporter_exactly_one_gets_in` (20 at once: one 202, nineteen 409) and the duplicate tests, each **mutation-checked**: with the unique index removed, all three fail (§5).

### S-002 · Block at five reports ([plan](../plan/S-002/plan.md))

**Started by** requirement 3 of the case, which leaves "what blocking means" to be decided and documented.

**The plan.** Count accepted reports per reported user in reports-service, ask users-service for the block at the threshold, apply it there, and let posts-service and reports-service react to `UserBlocked`.

**What the agent proposed.**

| Decision | Status |
|---|---|
| The count is recalculated under a row lock, and the block is requested once ([D-08](../spec/decisions/D-08.md)) | Provisional |
| What blocking means: no sign-in, no writes, posts hidden, nothing deleted ([D-09](../spec/decisions/D-09.md)) | Provisional |
| An unblock resolves the reports that led to it and starts the count again ([D-10](../spec/decisions/D-10.md)) | Provisional |
| Three kinds of test: the saga as pure functions, each service on a real PostgreSQL, the whole flow on Compose ([D-13](../spec/decisions/D-13.md)) | Provisional |

**Verified by.** `Reports_accepted_at_the_same_moment_are_all_counted_and_block_once` (8 accepted at once: counted 8, one `BlockUser`), mutation-checked: without the row lock it counts 1 or 2 of 8. End to end: `Five_different_reporters_block_the_account`.

### S-003 · Only valid reports count ([plan](../plan/S-003/plan.md))

**Started by** the engineer's answer "Yes, pluggable" (S-001's second question).

**The plan.** Four forum rules in moderation-service; the saga sends `AssessReport` after the post is validated; only a violation makes the report *Accepted*, and only accepted reports are counted.

**What the agent proposed.** [D-11](../spec/decisions/D-11.md), *Accepted*: Claude assesses the post with structured output, a keyword assessor is the fallback and the offline mode. Accepted from the moderation subagent's work, in the review (§4): the official Anthropic SDK, `claude-haiku-5-5` for a small classification, the post and reason passed as JSON inside tags against prompt injection, the fallback on any failure.

**Verified by.** The demo's accepted report (an advertisement, `R2-spam`) and rejected one (a harmless opinion, `no-violation`); `Only_reports_assessed_as_a_violation_count` end to end. The Claude assessor is tested against a fake HTTP handler only; it has not called the real API (§6, #9).

### S-004 · Layers, EF Core, controllers and a gateway ([plan](../plan/S-004/plan.md))

**The instruction.** The engineer's review of the working S-001 to S-003:

> 1. We should use entity framework not raw sql executions.
> 2. Each api (microservice) should have Controllers folders please instead of Endpoints.
> 3. The structure of the folders inside each microservices hould be:

followed by a repository layout: `deploy/`, `src/BuildingBlocks/` (event bus, logging, common domain), `src/Gateways/ApiGateway`, `src/Services/<Service>/<Service>.API | .Application | .Domain | .Infrastructure`, `tests/ArchitectureTests`, and central NuGet versions.

**The agent's questions and the engineer's answers.**

| Question | Options offered | Answer |
|---|---|---|
| The layout shows more than the per-service layers. Which of the other parts should be built? | API gateway (YARP); logging block; GitHub Actions CI (can't be run here); Kubernetes or Helm (can't be run here) | The gateway and the logging block |
| With Entity Framework the schema comes from the model. How should each database get it? | EF migrations at startup (recommended); EF-generated SQL baked into each database image | "EF migrations at startup" |
| EF Core has no `SELECT … FOR UPDATE`. How should a row be locked? | One `FromSql("… FOR UPDATE")`; optimistic concurrency with retries; an `UPDATE` of the row as the lock | "Yes, accept D-22" (the update) |

**What it decided.** [D-18](../spec/decisions/D-18.md) EF Core, no SQL strings; [D-19](../spec/decisions/D-19.md) four projects per service with controllers; [D-20](../spec/decisions/D-20.md) migrations at startup; [D-21](../spec/decisions/D-21.md) the API gateway; [D-22](../spec/decisions/D-22.md) the row lock. All *Accepted*. They supersede the agent's [D-16](../spec/decisions/D-16.md) (Dapper, minimal APIs, one project per service), and the constitution gained C-09 (EF Core only) and C-10 (dependencies point inwards).

**The plan.** Behaviour doesn't change, so the existing tests are the acceptance test. reports-service moved first as the reference; the other three by subagents with a brief each; then the gateway, the logging block and architecture tests.

**Verified by.** Every service test of S-001 to S-003 kept, unchanged in what it asserts; the mutation checks repeated on the new code; `LayerTests` fails when a controller is given the `DbContext` (§5).

### S-005 · A web page to demonstrate the case ([plan](../plan/S-005/plan.md))

**Started by** the engineer asking for a web page to present the case on a screen instead of in a terminal.

**The plan, and the change before approval.** The agent planned a plain HTML and JavaScript page. The engineer approved it, then asked for Vue before any code was written. The agent revised the plan; the engineer approved the revision ("Approve as written"). The choice of Vue is the engineer's; how it is built and served (Vite, built into the gateway's `wwwroot`, no router or store library) is the agent's, [D-23](../spec/decisions/D-23.md), since superseded by D-25.

**Built** in a new session with `/forum-dev-implement S-005`: the spec first (doc 06, D-23), then the gateway serving files, with a test that fails when the static files are removed, then the Vue client with Vitest tests, then the gateway's Dockerfile with a Node stage.

**Verified by.** `tool/checks.py --e2e` with the stack rebuilt, and by hand in a browser: the check showed that the saga's chain left out its first state, which was fixed.

### S-006 · A classic forum UI, with replies ([plan](../plan/S-006/plan.md))

**The instruction.** After reviewing the S-005 page, the engineer asked for "a classic forum UI, not a showcase of infrastructure", chose to add replies as a posts-service feature rather than a UI-only change, and chose to replace the demo page.

**The plan, and the change before approval.** The engineer asked for threads ordered by latest activity; the agent added it to the spec and the plan, and the engineer approved the revision ("Approve as revised"). [D-24](../spec/decisions/D-24.md) (a reply is reported through the same `postId`) and [D-25](../spec/decisions/D-25.md) (Vue Router in hash mode) are *Provisional*: replies and replacing the page are the engineer's choices, the way they are built the agent's.

**Built** with `/forum-dev-implement S-006`: the spec first, then replies in posts-service, the end-to-end case of a reported reply, then the client rewritten as a forum.

**Verified by.** `/forum-dev-verify S-006`; a mutation check (without the time condition in the "move the last reply forward" update, two new tests fail); `tool/checks.py --e2e`; and by hand as three users and support, which showed the support page reading the count after an unblock before reports-service had reset it. The page now reads again until it has.

## 4. Subagents: briefs and review

### 4.1 The briefs

Each subagent got two files, as they are in the repo, and was told to read both and do what they say: a shared README and its own brief.

| Story | Shared | Per service |
|---|---|---|
| S-001 to S-003 | [`plan/briefs/README.md`](../plan/briefs/README.md) | [users](../plan/briefs/users-service.md), [posts](../plan/briefs/posts-service.md), [moderation](../plan/briefs/moderation-service.md) |
| S-004 | [`plan/briefs/layers-README.md`](../plan/briefs/layers-README.md) | [users](../plan/briefs/layers-users-service.md), [posts](../plan/briefs/layers-posts-service.md), [moderation](../plan/briefs/layers-moderation-service.md) |

What made them work:

- **A reference implementation.** reports-service and its tests passed before the subagents started, so "build yours the same way" had something to point at.
- **A spec to build to.** Routes, status codes and error codes were decided before the briefs.
- **Boundaries.** "Edit only your two folders. If you need a change elsewhere, don't make it: say so in your report." All three kept to it.
- **"Don't decide silently."** Each subagent listed every place it interpreted the spec (14, 15 and 13 points); most became spec text.
- **In S-004:** "**the behaviour doesn't change**; the old tests are the proof", and "**don't weaken or delete a test to make it pass**". Each reported how every lock and every "insert unless it exists" is done now, and compared its migration with the old `schema.sql`.

### 4.2 Review, S-001 to S-003

The lead agent read every source file, reran the tests, and went through each list of interpretations.

| Service | Reported | Outcome |
|---|---|---|
| posts-service | 61 tests passing, 14 interpretations, 2 open points | Accepted, with one fix |
| users-service | 93 tests passing, 15 interpretations, 1 request for the shared code | Accepted, with one change |
| moderation-service | 134 tests passing, 13 interpretations, the Claude call explained | Accepted, with one fix |

| Found | By | What was done |
|---|---|---|
| A NUL character in user text passes validation and fails in PostgreSQL as a 500. | The posts subagent | Fixed in all four services, including the lead agent's reports-service, with one shared check (`ApiError.IsStorable`) and tests. |
| `ApiError` has no 401, so users-service wrote a private copy. | The users subagent | Added to the shared library; the copy removed. |
| The spec didn't give several status codes, the order of checks on a write, or trimming. | The posts subagent | Written into [spec 02](../spec/features/02-posts.md). |
| The spec didn't say usernames match case-insensitively, or which check comes first for a blocked account with a wrong password. | The users subagent | Written into [spec 01](../spec/features/01-accounts.md). Checking the password before saying an account is blocked stops anyone from testing whether an account is blocked. |
| `UserUnblocked` before the `UserBlocked` it follows would leave the account blocked in posts-service. | The posts subagent | Not fixed: the queue delivers in order. Gap [G-24](../design/31-gaps.md#operations). |

Accepted as proposed: PBKDF2 with 600,000 iterations and a decoy hash for unknown usernames (users); characters counted as code points so the C# check and the table's check agree (posts); the Anthropic SDK, structured output, the post as JSON inside tags, and the keyword fallback (moderation).

Not done: the 2,700 lines of subagent tests were not read line by line (names read, suites rerun, the wiring left to the end-to-end tests), and the Anthropic SDK usage was not checked against the real API.

### 4.3 Review, S-004

| Service | Old tests | Reported | Outcome |
|---|---|---|---|
| posts-service | 62 | 82 pass: the 62 unchanged, 19 domain tests, 1 new | Accepted |
| users-service | 93 | 135 pass: the 93 unchanged in what they assert, 42 domain tests | Accepted |
| moderation-service | 134 | 161 pass: the 134, 26 domain tests, 1 new | Accepted, with one fix |

| Found | By | What was done |
|---|---|---|
| The architecture tests' project file was corrupt: written with a shell `echo`, which turned `\U` into a NUL character. | The users subagent | Rewritten. |
| Error bodies lost the `type` field when the error format moved into a shared controller base. | The posts subagent | The base builds the body with the framework's problem-details factory. |
| The service clock is finer than PostgreSQL stores, so a time read back differed from the one written. Two subagents had each written their own truncation. | Posts and users | One clock for all services, cut to the microsecond. |
| EF Core rolls a failed save back to a savepoint inside an open transaction, so a refused insert doesn't abort the transaction. | Posts and moderation, each with a test | Recorded in [D-22](../spec/decisions/D-22.md). |
| A rule code with a final line break passed validation (`$` matches before a trailing newline). | The moderation subagent | Fixed with `\z`, with a test. |

## 5. Validation

| Check | Result after S-004 | After S-001 to S-003 |
|---|---|---|
| Build, warnings as errors | 0 warnings, 0 errors, 30 projects | 0 and 0 |
| Unit and service tests, on PostgreSQL started by Testcontainers | 443 pass: reports 64, users 135, posts 82, moderation 162 | 352 pass |
| Architecture tests | 29 pass | none |
| End-to-end tests against the Compose stack, through the gateway | 6 pass, from empty databases | 6 pass |
| `scripts/demo.sh` against the stack | Duplicate 409, rejected report, 4 reports no block, 5th blocks, blocked account refused in three services, unblock resets | the same |
| `tool/validate.py` | As-built rule, decisions match the index, links, no SQL API in `src/`, four projects and controllers per service | passes |

S-005 and S-006 added the gateway's tests and the client's Vitest tests; `python3 tool/checks.py` runs all of it.

**Mutation checks.** A concurrency test proves little unless it fails when the protection is removed. Each was tried and the code restored:

| Removed | Test | Result without it |
|---|---|---|
| S-002: `FOR UPDATE` on the reported user's row | `Reports_accepted_at_the_same_moment_are_all_counted_and_block_once` | Fails, 3 runs of 3: counted 2 of 8 |
| S-001: the partial unique index on `(reporter_id, reported_user_id)` | `Of_many_reports_sent_at_the_same_moment_by_one_reporter_exactly_one_gets_in`, and the two duplicate tests | All 3 fail |
| S-004: the EF Core row lock (`RowLock.LockAsync`) | the same concurrency test | Fails, 2 runs of 2: counted 1 of 8 |
| S-004: `unique` on the index in the EF migration | the same three duplicate tests | All 3 fail |
| S-004: a controller given the `DbContext` directly | `LayerTests.Controllers_live_in_the_controllers_folder_and_go_through_the_application_layer` | Fails, naming the controller |
| S-006: the time condition in the last-reply update | two reply tests | Both fail |

**What only the end-to-end tests could see:** that each queue is bound to the right message types, that the databases get their schema, that the JWT from users-service is accepted by the other three, and that the saga completes through the real broker.

## 6. Mistakes and limitations

Each was found by running something; none was hidden by a passing test.

| # | What | Found how | State |
|---|---|---|---|
| 1 | **The first proposal was wrong for the brief:** SQLite files and a simulated broker, because the machine had no Docker. | The engineer's answer (S-001) | Rejected; Docker installed ([D-02](../spec/decisions/D-02.md)). The agent optimised for what was installed instead of for what the case is about. |
| 2 | The first NuGet restore failed on a private feed in the machine's user-level config. | The scaffold | A project `nuget.config` that allows nuget.org only. |
| 3 | `dotnet add package` picked .NET 11 versions for a .NET 10 project. | The command's error | Pinned to `10.0.*`. |
| 4 | A test of the configurable threshold only checked that the option was read. | The agent rereading its test | Rewritten to block at a threshold of 2. |
| 5 | The spec and the code disagreed on when an unreported user answers 404. | Writing the end-to-end test | Spec corrected. |
| 6 | A NUL character in user text caused a 500 in all four services. | A subagent's report (§4.2) | Fixed, with tests. |
| 7 | `scripts/demo.sh` sent broken requests: macOS's bash 3.2 brace-expands a JSON literal in a nested substitution. | Running the demo | Bodies built with `jq`. |
| 8 | The containers logged a missing `libgssapi_krb5.so.2` at start. | The container logs | Installed in the image. |
| 9 | **The Claude assessor has never called the real API.** No key was available. Its parsing and fallbacks are tested against a fake HTTP handler. | Known from the start | **Open.** To check: `ANTHROPIC_API_KEY=… docker compose up -d`, run the demo, look for `"assessor": "claude"` in `GET /assessments`. |
| 10 | **The plans of S-001 to S-004 were not approved before implementation,** and after S-001 to S-003 most decisions were the agent's. The case was built in one go on the engineer's instruction. | By construction | The engineer reviewed the result and changed three structural choices (S-004), approved the four plans afterwards, and has approved every plan since before its code (S-005, S-006). Twelve decisions are still *Provisional* (§7.2). |
| 11 | The Claude call runs inside the handler's database transaction, for up to 20 seconds. | Design | Open: gap [G-13](../design/31-gaps.md#behaviour). |
| 12 | A blocked account's old token works in posts and reports until `UserBlocked` reaches them. | Design ([D-09](../spec/decisions/D-09.md)) | Open: gap [G-16](../design/31-gaps.md#behaviour). |
| 13 | **Three of the agent's choices in S-001 were not what the engineer wanted:** Dapper, minimal APIs, one project per service. It had asked about the language, not about persistence or API style. | The engineer's review | Rebuilt in S-004. |
| 14 | A project file written with `echo` got NUL characters in its paths. | A subagent's report (§4.3) | Rewritten. |
| 15 | The gateway answered 502 for every route in Docker: the destinations were named `users-service` etc., and an environment variable with a hyphen in its name never reached the process. | The end-to-end tests: all six failed | Destinations renamed. Only the real stack showed it. |
| 16 | Every log line carried the framework's scopes. | The container logs | Scopes off in the text format. |
| 17 | The row lock through EF Core is an update of the row, which is unusual. | Design | Confirmed by the engineer ([D-22](../spec/decisions/D-22.md)). |
| 18 | Two instances of a service could publish the same outbox row twice (no `SKIP LOCKED` in EF Core). The inbox absorbs it. | Design | Open: gap [G-06](../design/31-gaps.md#architecture). |

## 7. Decisions: the engineer's, and still open

### 7.1 What the engineer decided

| Story | Decision | Outcome for the agent's proposal |
|---|---|---|
| S-001 | Docker, a PostgreSQL image per service, RabbitMQ ([D-02](../spec/decisions/D-02.md)) | **Rejected** SQLite files and a simulated broker |
| S-001 | Microservices, events, a database each, a saga ([D-15](../spec/decisions/D-15.md)) | The engineer's brief |
| S-003 | AI moderation as a pluggable saga step ([D-11](../spec/decisions/D-11.md)) | **Accepted** as proposed |
| S-004 | Entity Framework Core, no SQL strings ([D-18](../spec/decisions/D-18.md)) | **Rejected** Dapper |
| S-004 | Controllers; four projects per service; the repository layout ([D-19](../spec/decisions/D-19.md)) | **Rejected** minimal APIs and one project per service |
| S-004 | Migrations at startup ([D-20](../spec/decisions/D-20.md)) | **Accepted** the recommendation |
| S-004 | An API gateway and a logging block; no CI, no Kubernetes ([D-21](../spec/decisions/D-21.md)) | **Chosen** from four options |
| S-004 | The row lock as an update of the row ([D-22](../spec/decisions/D-22.md)) | **Accepted**, over `FromSql("… FOR UPDATE")` and optimistic concurrency |
| S-005 | A Vue client ([D-23](../spec/decisions/D-23.md)) | **Rejected** a plain HTML page |
| S-006 | A forum UI with replies, replacing the demo page; threads by latest activity ([D-24](../spec/decisions/D-24.md), [D-25](../spec/decisions/D-25.md)) | **Chosen**, then **changed** the plan's thread order |
| S-001 to S-006 | The six plans | **Approved** (§2) |