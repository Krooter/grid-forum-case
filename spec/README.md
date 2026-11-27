# Forum reporting: specification

This folder specifies the forum reporting prototype **as it is built today**: what each service does, the calls it answers, the messages it sends and handles, and the decisions that shaped it. It is the source of truth for the prototype's behaviour. Code, tests and plans are checked against it.

The prototype answers one case: logged-in forum users report each other's posts, and the fifth valid report from a different user blocks the reported account.

## The as-built rule

`spec/` describes only what the prototype does now ([D-01](decisions/D-01.md)). It doesn't hold:
- the target system design, which goes further than the prototype;
- what the target design has and the prototype doesn't;
- priorities or build status.

Those live in the `design/` folder at the project root. `design/` links into `spec/`; `spec/` never links into `design/`.

`python3 tool/validate.py` checks the rule. Every numbered doc starts with `<!-- spec: as-built -->`.

## Documents

| Folder | What's in it |
|---|---|
| [Features](features/README.md) | One doc per feature: what a user or support can do, the rules, and the API calls and code behind it. |
| [References](references/README.md) | What the feature docs build on: the architecture, the report saga, the messages, the rules the code has to keep. |
| [Decisions](decisions/20-decisions.md) | The decision log: one page per decision, with who decided, why, and what was rejected. |

Doc numbers are stable IDs; code comments and other docs cite them as "spec/03", "03 §2" or "D-06".

### Features

| # | Doc | Scope |
|---|---|---|
| 01 | [Accounts and sign-in](features/01-accounts.md) | Registering, signing in, what a blocked account can and can't do, unblocking |
| 02 | [Posts and replies](features/02-posts.md) | Threads and their replies: creating, reading, editing and deleting them |
| 03 | [Reporting a user](features/03-reporting.md) | Filing a report, one report per reported user, report statuses, withdrawing |
| 04 | [Blocking at five reports](features/04-blocking.md) | Counting accepted reports, the block, a block that fails, unblocking |
| 05 | [Moderation](features/05-moderation.md) | The forum rules and the assessment of each report |
| 06 | [The forum client](features/06-demo-page.md) | The web client: threads, replies, reporting, My reports, the support area |

### References

| # | Doc | Scope |
|---|---|---|
| 00 | [Architecture](references/00-architecture.md) | The services, what each owns, how they're deployed, the diagram of the prototype |
| 10 | [The report saga](references/10-report-saga.md) | The steps of handling a report across the services, its states and compensations |
| 11 | [Messages](references/11-messages.md) | The commands and events, the broker topology, the outbox and the inbox |
| 12 | [Constitution](references/12-constitution.md) | The rules every change keeps, C-01 onwards |

### Decisions

[20 — Decision log](decisions/20-decisions.md).
