# Features

One doc per feature. Each says what a user or support can do, the rules that apply, the API calls, and where the code is. A client reaches every call through the API gateway on port 5100 ([00 §1](../references/00-architecture.md#1-services)); the port in each doc is the service's own.

| # | Doc | Service |
|---|---|---|
| 01 | [Accounts and sign-in](01-accounts.md) | users-service |
| 02 | [Posts and replies](02-posts.md) | posts-service |
| 03 | [Reporting a user](03-reporting.md) | reports-service |
| 04 | [Blocking at five reports](04-blocking.md) | reports-service, users-service |
| 05 | [Moderation](05-moderation.md) | moderation-service |
| 06 | [The forum client](06-demo-page.md) | the gateway serves it; it calls all four |

Every error is a problem details response (`application/problem+json`) with a `code` field; the docs name each error by its status and code, for example 409 `duplicate-report`.
