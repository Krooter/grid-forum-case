<!-- spec: as-built -->
# 01 — Accounts and sign-in

users-service owns the accounts: who exists, how they sign in, and whether an account is blocked. It listens on port 5101 and keeps its data in `users-db`.

Code: `src/Services/Users/` (`Users.Domain`, `Users.Application`, `Users.Infrastructure` with the schema in `Configurations/` and `Migrations/`, `Users.API/Controllers/`), tests `src/Services/Users/Users.Tests/`.

## 1. Accounts

An account has an id, a username, a display name, a role and a status.

- **Username:** 3 to 32 characters from `a-z`, `0-9`, `_` and `-`; unique. Upper-case letters are accepted and stored in lower case, at registration and at sign-in, so `Alice` and `alice` are one account. Nothing is trimmed.
- **Display name:** 1 to 64 characters, after the white space around it is removed.
- **Password:** at least 8 characters; stored as a PBKDF2-SHA256 hash (600,000 iterations, a random 16-byte salt per account), never in clear. The iteration count is stored with the hash.
- **Role:** `user` or `support`. Registering creates a `user`. The one `support` account is created at startup from `Seed:SupportUsername` and `Seed:SupportPassword`, when both are set and the username is free. Its display name is `Seed:SupportDisplayName`; when that is missing or blank, the username, as at registration. Seed values that break the rules above stop the service at startup, with a message that names the setting.
- **Status:** `Active` or `Blocked`. A blocked account also has the reason and the time of the block.

## 2. Signing in

`POST /auth/login` with `{ "username", "password" }` answers 200 with `{ "accessToken", "expiresIn", "user" }`.

- **The token** is a JWT signed with HMAC-SHA256 and the key `Jwt:Secret`, which every service shares ([D-12](../decisions/D-12.md)). Its claims are `sub` (the account id), `name` (the username) and `role`; issuer and audience are both `forum`. It lasts `Jwt:LifetimeMinutes`, 60 by default; `expiresIn` is that time in seconds.
- **A logged-in user,** everywhere in this spec, is a request with such a token in `Authorization: Bearer`. Each service checks the token by itself; none calls users-service to do it.
- Wrong username or password: 401 `invalid-credentials`. An unknown username costs the same hashing work as a wrong password.
- Blocked account, right password: 403 `account-blocked` (§4). The password is checked first, so only someone who knows it learns that the account is blocked.

## 3. API

| Call | Who | What it does |
|---|---|---|
| `POST /users` | anyone | Registers an account from `{ "username", "password", "displayName" }`; a missing or blank `displayName` becomes the username. 201 with the account and a `Location` header. 400 `invalid-username`, 400 `invalid-password`, 400 `invalid-display-name`, 409 `username-taken`. |
| `POST /auth/login` | anyone | Signs in (§2). |
| `GET /users` | logged in | Every account, by username. |
| `GET /users/me` | logged in | The caller's account. 404 `user-not-found` for a token whose account isn't here. |
| `GET /users/{id}` | logged in | One account. 404 `user-not-found`. |
| `PUT /users/{id}` | the account itself, or support | Changes the display name from `{ "displayName" }`. 200 with the account. Checked in this order: 403 `not-allowed` for someone else's account, 400 `invalid-display-name`, 403 `account-blocked` when the caller is blocked, 404 `user-not-found`. Support can rename a blocked account. |
| `POST /users/{id}/unblock` | support | Lifts a block (§5). 200 with the account. 409 `not-blocked` when the account is active; 404 `user-not-found`. |

An account in a response is `{ "id", "username", "displayName", "role", "status", "blockedReason", "blockedAt" }`; the last two are null on an active account. The password hash never leaves the service.

The username's uniqueness is a unique index: of two registrations of one name at the same moment, one gets 409. A block, an unblock and a rename lock the account's row before deciding, so they are applied one after the other.

## 4. What a blocked account means

Blocking is decided by reports-service ([04](04-blocking.md)) and applied here ([D-09](../decisions/D-09.md)). A blocked account:

- **can't sign in:** `POST /auth/login` answers 403 `account-blocked`;
- **can't write with a token it got before the block:** users-service refuses its `PUT /users/{id}`, posts-service refuses a new post, an edit or a delete ([02 §4](02-posts.md#4-blocked-authors)), and reports-service refuses a new report or a withdrawal ([03 §2](03-reporting.md#2-filing-a-report)), each with 403 `account-blocked`. posts-service and reports-service learn of the block from the `UserBlocked` event, so there is a short time, normally under a second, in which they still accept the token;
- **can still read** with that token until it expires;
- **keeps its posts,** which leave the post list while the block lasts ([02 §4](02-posts.md#4-blocked-authors));
- **stays in `GET /users`,** with status `Blocked`, the reason and the time.

Nothing is deleted, and the block has no end date: it lasts until support lifts it.

## 5. Blocking and unblocking

**Blocking** happens only through the `BlockUser` command ([11 §1](../references/11-messages.md#1-contracts)); no API call blocks an account. On `BlockUser`:

| The account | Result |
|---|---|
| is active, role `user` | Status becomes `Blocked` with the command's reason and the current time; `UserBlocked` is published. |
| is blocked already | Nothing changes; `UserBlocked` is published again with the stored reason and time. |
| doesn't exist | `UserBlockFailed` with reason `user-not-found`. |
| has the role `support` | `UserBlockFailed` with reason `protected-account`: reports can't block support staff. |

**Unblocking:** `POST /users/{id}/unblock` sets the status back to `Active`, clears the reason and the time, and publishes `UserUnblocked`. The account can sign in again at once; the other services lift their restrictions when the event reaches them.

The status change and the outgoing message are written in one database transaction ([11 §3](../references/11-messages.md#3-outbox-and-inbox)).
