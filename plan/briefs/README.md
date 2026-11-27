# Agent briefs

The instructions given to the three subagents that built users-service, posts-service and moderation-service, kept as they were sent. Each agent got this file and its own brief; `docs/ai-workflow.md` says what came back and what the review changed.

## Common rules

You are building one service of the forum reporting prototype in `soft-test/`. The specification is written already and is the source of truth; a reference service, reports-service, is built and tested. Build yours the same way.

**Read first, in this order:**

1. `CLAUDE.md` and `spec/references/12-constitution.md`: the rules every change keeps.
2. `spec/references/00-architecture.md` §1 and §3, and `spec/references/11-messages.md`: what your service owns, sends and handles, and how messages travel.
3. Your feature doc (named in your brief). Build exactly what it says: the routes, the status codes, the error `code` values, the field names, the message replies.
4. The reference implementation: `src/Services/Reports/Reports.Api/` (`Program.cs`, `Endpoints.cs`, `ReportStore.cs`, `SagaHandlers.cs`), `src/Services/Reports/db/schema.sql`, and its tests in `tests/Reports.Tests/` (`ReportsApp.cs` for the fixture, `ReportingTests.cs` for the style).
5. The shared code you build on, read-only: `src/Forum.Contracts/Messages.cs`, `src/Forum.BuildingBlocks/` (`Messaging/`, `Web/`), `tests/Forum.Testing/`.

**Conventions:**

- .NET 10 minimal API; SQL by hand with Dapper on Npgsql; row classes with `{ get; init; }` properties (snake_case columns map by themselves); timestamps read as `DateTime`, written with `now()` in SQL.
- `Program.cs` ends with `public partial class Program;`, maps `GET /health`, and calls `AddForumDb`, `AddForumAuth` and `AddForumMessaging(builder.Configuration, "<your-service-name>")`. Enums in JSON are strings.
- Errors go through `ApiError` with the `code` from the spec.
- A handler writes its reply with `context.PublishAsync(...)`, never to the broker. Anything an endpoint publishes goes through `Outbox.EnqueueAsync` in the same transaction as the change.
- Every handler must be safe to run twice.
- A rule that must hold under concurrency is a unique index or a row lock, not a read followed by a write.
- `db/schema.sql` uses `CREATE TABLE IF NOT EXISTS`; don't repeat the outbox and inbox tables, they come from `src/Forum.BuildingBlocks/Sql/messaging.sql`.
- Comments say why, briefly, and point at the spec section or decision. No secrets in code.

**Tests** go in `tests/<Service>.Tests/`, on the pattern of `tests/Reports.Tests/`: one collection fixture that starts `PostgresFixture` and a `ServiceFactory<Program>`; tests use fresh ids or names so they don't see each other's rows; a test delivers messages with `DeliverAsync` and reads replies with `OutboxAsync<T>()`. Test names are sentences about behaviour. Cover every row of every table in your feature doc, the handler run twice, and anything that must hold under concurrency. Docker is running; Testcontainers works as it is.

**Boundaries:**

- Edit only `src/Services/<Service>/` and `tests/<Service>.Tests/`. Don't edit the shared libraries, `tests/Forum.Testing/`, another service, `spec/`, or anything else. If you need a change there, don't make it: say so in your report.
- Two other agents are building in the same solution. Build and test only your own projects (`dotnet test tests/<Service>.Tests`), never the whole solution. If a build fails on a locked file of a shared project, run it again.
- `TreatWarningsAsErrors` is on. `nuget.config` allows nuget.org only. If you add a package, add it to your own project.
- Don't commit, and don't start Docker Compose.

**The spec is the source of truth.** If it is wrong, unclear or incomplete, don't decide silently: build the closest reading and list the point in your report.

**Report back,** briefly:

1. the files you wrote;
2. the test result line (`Passed: n`), from a run after your last edit;
3. every place where you deviated from the spec or had to interpret it, and why;
4. anything you would change in the shared code or the spec;
5. anything you didn't finish or couldn't verify.
