# Agent briefs, second round: four layers, EF Core, controllers

The instructions given to the three subagents that moved users-service, posts-service and moderation-service to the new structure, kept as they were sent. Each agent got this file and its own brief. The first round's briefs are in [`README.md`](README.md).

## Common rules

The engineer changed three things ([D-18](../../spec/decisions/D-18.md), [D-19](../../spec/decisions/D-19.md), [D-20](../../spec/decisions/D-20.md)): data access is Entity Framework Core with no hand-written SQL; each service has a `Controllers/` folder instead of minimal API endpoints; and each service is four projects, `<Service>.API`, `<Service>.Application`, `<Service>.Domain`, `<Service>.Infrastructure`, with its tests beside them in `<Service>.Tests`.

reports-service is already moved and its 64 tests pass. **Move your service the same way. The behaviour doesn't change:** every route, status code, error `code`, field name, message and rule of your feature doc stays exactly as it is. This is a restructuring; the old tests are the proof that nothing moved.

**Read first, in this order:**

1. `CLAUDE.md`, sections *The constitution*, *Code* and *Tests*; `spec/references/12-constitution.md` (C-09 and C-10 are new).
2. Decisions `spec/decisions/D-18.md`, `D-19.md`, `D-20.md`, `D-22.md`.
3. The reference: everything under `src/Services/Reports/` except `_old/`: `Reports.Domain`, `Reports.Application`, `Reports.Infrastructure` (context, `Configurations/`, `Repositories/`, `DependencyInjection.cs`, `Migrations/`), `Reports.API` (`Program.cs`, `Controllers/`, `Models/`), `Reports.Tests`. Compare it with `src/Services/Reports/_old/` to see how each old piece was moved.
4. The building blocks you build on, read-only: `src/BuildingBlocks/` (`Common.Domain`, `EventBus`, `EventBus.RabbitMq`, `Persistence`, `Web`, `Logging`) and `tests/Testing/`.
5. Your own old code, which you are moving: `src/Services/<Service>/_old/Api`, `_old/db/schema.sql`, `_old/Tests`. And your feature doc, which is still the source of truth for behaviour.

**What goes where:**

- **Domain:** the entities with private setters and the methods that change them, enums, and any rule that needs no I/O. Entities derive from `Entity<TId>`. No package references; the only project reference is `Common.Domain`. The time is passed in as an argument (`DateTime now`), never read from the clock.
- **Application:** one service class per area that the controllers call, returning result types or DTOs, never an entity and never an HTTP result; the message handlers (`IMessageHandler<T>`); the repository interfaces; DTOs. No package references: no EF Core, no ASP.NET, no `ILogger`. It gets the time from `TimeProvider`, saves through `IUnitOfWork`, and publishes through `IEventBus`.
- **Infrastructure:** the `DbContext` (with `modelBuilder.AddEventBusTables()`), a design-time factory, entity configurations that reproduce the old `schema.sql` (same table and column names, the same indexes with the same names, the same check constraints), the repositories, the `Migrations/` folder, and `DependencyInjection.cs` with one `Add<Service>Infrastructure` method that calls `AddForumPersistence<TDbContext>` **first**, then registers the repositories and the event bus with the handlers. Anything that talks to the outside world lives here.
- **API:** `Program.cs` like the reference's; controllers in `Controllers/` deriving from `ForumControllerBase`, with `[Route]`, `[Authorize]` and the error helpers of the base class; request bodies in `Models/` as records with **nullable** properties, so a missing field reaches your validation instead of the framework's automatic 400. `/health` stays `app.MapForumHealth("<service-name>")`.

**EF Core, not SQL (C-09):**

- No SQL strings anywhere: no Dapper, `FromSql`, `ExecuteSql`, `NpgsqlCommand`. LINQ, tracked entities, `ExecuteUpdateAsync` and `ExecuteDeleteAsync` only. The filter of a partial index and the expression of a check constraint, in an entity configuration, are the one place a SQL fragment is allowed.
- A unique index refusing a row arrives as `UniqueConstraintException` from `IUnitOfWork.SaveChangesAsync`; turn it into your result. Don't check first (C-05).
- A row lock (`SELECT … FOR UPDATE` in the old code) is `RowLock.LockAsync` on a query, inside a transaction, **before** loading the entity (D-22). Keep every lock the old code had.
- "Insert unless it exists" (`ON CONFLICT DO NOTHING` in the old code): either insert and treat `UniqueConstraintException` as "it exists", when the insert is the whole operation; or, inside a larger transaction that must survive losing the race, a check followed by an insert is acceptable **if** the message would simply be handled again and find the row. Say which you chose and why.
- Timestamps are `DateTime` in UTC from `TimeProvider`, not `now()` in SQL. Enums are stored as strings (`HasConversion<string>()`).
- Create the migration once the model is right: `dotnet ef migrations add Initial --project src/Services/<Service>/<Service>.Infrastructure --startup-project src/Services/<Service>/<Service>.Infrastructure --output-dir Migrations`. Read the generated migration and compare it with `_old/db/schema.sql`: every table, column, index and constraint must be there. Seed data goes into the model (`HasData`) or the migration, not into startup code.

**Tests** go to `src/Services/<Service>/<Service>.Tests/`. Move every old test; change only what the new structure forces (the fixture uses `ServiceFactory<Program, TDbContext>`; `PostgresFixture` no longer applies SQL files, the service migrates at startup; a test that used SQL to look at the database uses `Service.QueryAsync(db => …)` or `OutboxRowsAsync<T>()`). **Don't weaken or delete a test to make it pass**; if a test can't be kept, say which and why. Add plain unit tests for the rules you moved into the Domain.

**Boundaries:**

- Edit only `src/Services/<Service>/`. Don't edit the building blocks, `tests/Testing/`, `Directory.Packages.props`, another service, `spec/` or anything else. If you need a change there, don't make it: say so in your report. Every package you need already has its version in `Directory.Packages.props`; reference it without a version.
- Two other agents are working in the same solution. Build and test only your own projects (`dotnet test src/Services/<Service>/<Service>.Tests`). If a build fails on a locked file of a shared project, run it again.
- `TreatWarningsAsErrors` is on. Project and namespace names follow the reference exactly: `<Service>.API` (capital API), `<Service>.Application`, `<Service>.Domain`, `<Service>.Infrastructure`, `<Service>.Tests`.
- When your tests pass, delete `src/Services/<Service>/_old/`. Don't commit, and don't start Docker Compose.

**Report back,** briefly:

1. the projects and files you wrote, by layer;
2. the test result line, from a run after your last edit, and the old test count beside it;
3. for each lock and each "insert unless it exists" of the old code: how it is done now;
4. the generated migration against the old `schema.sql`: anything that differs, however small;
5. any behaviour that changed, any test you changed beyond the fixture, anything you couldn't keep;
6. anything you would change in the building blocks or the reference;
7. anything you didn't finish or couldn't verify.
