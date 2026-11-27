<!-- spec: as-built -->
# 06 — The forum client

The forum's web client: threads, replies, reporting, and a support area. It adds no call and no rule: everything it shows comes from the calls of [01](01-accounts.md) to [05](05-moderation.md), made through the gateway ([D-25](../decisions/D-25.md)).

Code: `src/Clients/ForumWeb/` (Vite, Vue 3, Vue Router, TypeScript: `src/forum.ts` wires the session, the call function and the router; `src/api.ts`, `src/session.ts`, `src/guard.ts`, `src/errors.ts`, `src/reportText.ts`, `src/users.ts`, `src/polling.ts`; the pages in `src/pages/`, the components in `src/components/`); tests `src/Clients/ForumWeb/src/*.test.ts` (Vitest), and `src/Gateways/ApiGateway.Tests/` for the gateway serving it.

## 1. What it is

- **Served by the gateway at `/`.** `npm run build` writes the client to `src/Gateways/ApiGateway/wwwroot/`; the gateway serves those files ahead of its proxy routes ([00 §1](../references/00-architecture.md#1-services)), so the client and the API share one address, `http://localhost:5100`. The gateway's image builds the client in its first stage ([00 §4](../references/00-architecture.md#4-deployment)).
- **Pages are addressed with a hash:** `/#/`, `/#/threads/<id>`, `/#/threads/new`, `/#/login`, `/#/register`, `/#/my-reports`, `/#/support`. No page address reaches the server, so none can collide with an API path and the gateway needs no fallback route.
- **On its own for development:** `npm run dev` in `src/Clients/ForumWeb` serves it on port 5173 and forwards `/users`, `/auth`, `/posts`, `/replies`, `/reports`, `/reported-users`, `/rules`, `/assessments` and `/health` to `http://localhost:5100`.

## 2. Signing in

- **Register** (`#/register`: username, display name, password) makes `POST /users`, then signs in. **Sign in** (`#/login`) makes `POST /auth/login`.
- **The session** (the account and the token) is kept in the tab's session storage: a reload keeps it, closing the tab ends it. A 401 from any call ends it and opens Sign in.
- **The header** shows the forum's name, linking to the thread list; when signed in, *New thread*, *My reports*, *Support* for support only, and the display name with *Sign out*; otherwise *Sign in* and *Register*.

## 3. Threads

- **The thread list** (`#/`) is `GET /posts`, latest activity first: title, author, number of replies, and the time of the latest activity.
- **A thread** (`#/threads/<id>`) shows the post (`GET /posts/{id}`) and its replies, oldest first (`GET /posts/{id}/replies`), then a reply form for a signed-in user (`POST /posts/{id}/replies`).
- **New thread** (`#/threads/new`) makes `POST /posts` and opens the thread.
- **Edit and Delete** are on the user's own post and replies (`PUT`, `DELETE` on `/posts/{id}` and `/replies/{id}`); support has Delete on every post and reply. Deleting the post goes back to the list.

## 4. Reporting

- **Report** is on every post and reply by someone else, for a signed-in user. It opens a reason field; Send makes `POST /reports` with the author, the post's or reply's id, and the reason, and says *Report sent* or why it was refused (§7).
- **My reports** (`#/my-reports`) lists `GET /reports/mine`, newest first: the reported user, the reason, the time, and the status in words: *being checked* (`Pending`), *accepted* (`Accepted`), *rejected* with the reason (`no-violation`: *no forum rule is broken*; `post-not-found`: *the post was deleted*; `post-not-by-reported-user`: *the post isn't by that user*), *withdrawn*, *resolved: the block was lifted*. While one is `Pending`, the list is read again every two seconds. A `Pending` or `Accepted` report has *Withdraw* (`DELETE /reports/{id}`).

## 5. A blocked account

A 403 `account-blocked`, on signing in or on any write, shows *Your account is blocked* on the page; on a write it also ends the session.

## 6. Support

`#/support`, for the role `support`; anyone else sees *This page is for support only*. Three tabs:

- **Reports:** `GET /reports`, with a status filter. Each shows the reporter and the reported user by name (`GET /users`), the reported content (`GET /posts/{id}`, or `GET /replies/{id}` when that is 404), the reason, the status and the rejection reason, and, once it isn't `Pending`, the verdict, the rule, the rationale and the assessor (`GET /assessments/{reportId}`; a 404 shows *not assessed*).
- **Reported users:** `GET /reported-users`: the user's name, accepted reports out of the threshold, the account's status and block reason (`GET /users/{id}`), and *Unblock* (`POST /users/{id}/unblock`) for a blocked account; after an Unblock the list is read again every half second, for at most five seconds, until reports-service has reset the user's count ([04 §4](04-blocking.md#4-unblocking)).
- **Rules:** `GET /rules`: each rule's code, title, description, keywords and whether it is active; *Add*, *Edit*, *Switch on* or *off*, and *Delete* (`POST /rules`, `PUT /rules/{code}`, `DELETE /rules/{code}`).

## 7. Errors

Every call goes through one function that adds the session's token, sends and reads JSON, and returns the status, the body and, for an error, the problem details' `code`; it doesn't throw on an HTTP error. A refused action shows a sentence next to it, with the code: a known code has its own sentence (for example 409 `duplicate-report`: *You have already reported this user*), any other the problem's `detail`; a call that got no answer says *The forum can't be reached*.
