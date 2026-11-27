# Brief, second round: users-service

Read `plan/briefs/layers-README.md` first; it applies in full.

**Move:** `src/Services/Users/_old/` to `Users.Domain`, `Users.Application`, `Users.Infrastructure`, `Users.API`, `Users.Tests` under `src/Services/Users/`. Spec: `spec/features/01-accounts.md`. Queue name `users-service`; context `UsersDbContext`. Old test count: 93.

**Points to get right:**

- The account is the entity; blocking, unblocking and renaming are its methods, with the rules of 01 §5 (a support account can't be blocked; a blocked account has a reason and a time). Username and display-name rules are domain rules.
- Password hashing is not domain logic and not EF: an interface in Application (`IPasswordHasher` or similar), the PBKDF2 implementation in Infrastructure, the same parameters as now. The hash never leaves the service.
- Token issuing uses `ForumAuth.IssueToken` from `Forum.Web`, which needs configuration: that belongs in the API layer (the controller issues the token for the account the application service returns) or behind an interface that Infrastructure or API implements. Application has no package references.
- The username's unique index: insert, and `UniqueConstraintException` is `username-taken`. Keep the test with two registrations at the same moment.
- The account row is locked (`RowLock.LockAsync`) for `BlockUser`, unblock and rename, as now. Keep the concurrency tests; the old report says both fail without the lock, so check that again by removing your lock once.
- `SupportSeed` stays a hosted service, registered **after** `AddUsersInfrastructure`, so the migrations have run when it starts. It goes through the application layer, not straight to the context.
- The table's constraints (`ck_users_block`, `ck_users_support_not_blocked`, the username pattern) stay, as check constraints in the entity configuration.
