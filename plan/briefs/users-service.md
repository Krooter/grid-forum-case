# Brief: users-service

Read `plan/briefs/README.md` first; it applies in full.

**Build:** `src/Services/Users/Users.Api/`, `src/Services/Users/db/schema.sql`, `tests/Users.Tests/`. Queue name `users-service`.

**Spec:** `spec/features/01-accounts.md`, all of it. For blocking, also `spec/features/04-blocking.md` §2 to §4, to see what reports-service expects from you.

**Points to get right:**

- Passwords: PBKDF2-SHA256 with a random salt per account (`Rfc2898DeriveBytes.Pbkdf2`), compared in constant time. The hash never appears in a response or a log.
- The token comes from `ForumAuth.IssueToken`; its lifetime is `Jwt:LifetimeMinutes`, default 60.
- The username's uniqueness is a unique index; turn the violation into 409 `username-taken`.
- The support account is created at startup from `Seed:SupportUsername` and `Seed:SupportPassword` (a hosted service; do nothing when either is missing or the username exists).
- `BlockUser` handler: the four rows of the table in 01 §5, each with the status change and the reply in the handler's transaction. Lock the account row (`SELECT … FOR UPDATE`) before deciding.
- `POST /users/{id}/unblock`: the status change and `UserUnblocked` in one transaction, through `Outbox.EnqueueAsync`.
- A blocked caller with a token from before the block: `PUT /users/{id}` answers 403 `account-blocked`.

**Tests to include, at least:** register (valid, each invalid case, a taken username, two registrations of one username at the same moment); sign in (right, wrong password, unknown user, blocked); each API row with the allowed and the refused caller; `BlockUser` for each of the four cases, and delivered twice; unblock (publishes `UserUnblocked`, sign-in works again, `not-blocked`); the support seed.
