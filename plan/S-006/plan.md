---
story: S-006
title: A classic forum UI, with replies
status: approved
approved-by: Cristian Voroneanu
approved-date: 2026-11-27
spec: [spec/features/02-posts.md, spec/features/03-reporting.md, spec/features/06-demo-page.md, spec/references/00-architecture.md, spec/references/10-report-saga.md, spec/references/11-messages.md, spec/README.md, spec/features/README.md]
gaps: []
---

## Summary

Two pieces. **Replies in posts-service:** a new `replies` table (a reply belongs to a post, which is now the thread's opening post), five routes, a `last_activity_at` on each post that a new reply moves forward, so the thread list is ordered by latest activity, and the saga's `ValidatePost` also finding a reply, so a reply can be reported through the same `postId` field with no change to reports-service, moderation-service or the messages (D-24). **A forum client** in place of the demo page: the same Vite + Vue 3 + TypeScript app in `src/Clients/DemoWeb` renamed `src/Clients/ForumWeb`, now with Vue Router in hash mode, a signed-in user kept in session storage, the thread list, the thread page, *My reports*, and a support area (D-25, superseding D-23). The infrastructure views (user switcher, saga steps, call log, "Run the whole case") go.

## Requirements

| Criterion | What it needs | Tasks | Tests |
|---|---|---|---|
| AC-1 | `GET /posts` ordered by `lastActivityAt`, with `replyCount`; the thread list page; the gateway still serves `/` | T3, T4, T7, T8 | `PostsApiTests` (order by activity, reply count, blocked replies not counted); `RepliesApiTests` (a reply moves its thread up; two at once); `GatewayPageTests`; by hand |
| AC-2 | `POST /users`, `POST /auth/login`; the session in session storage; header | T7 | `session.test.ts`; by hand |
| AC-3 | `POST/PUT/DELETE /posts`; new-thread and edit forms | T8 | existing `PostsApiTests`; by hand |
| AC-4 | The reply routes; the thread page | T2–T4, T8 | `RepliesApiTests`, `ReplyDomainTests`; by hand |
| AC-5 | `POST /reports`, `GET /reports/mine` polled while a report is `Pending`; the status and rejection reason in words | T9 | `reportText.test.ts`, `polling.test.ts` (kept); by hand |
| AC-6 | The 409 `duplicate-report` shown as a sentence | T9 | `errors.test.ts`; by hand |
| AC-7 | `ValidatePost` finds a reply and answers `PostValidated` with the reply's text | T5 | `ValidatePostTests` (reply cases); `ReportingFlowTests` (a reply counts towards the block) |
| AC-8 | Replies of blocked authors hidden and refused; 403 `account-blocked` shown as a notice | T3, T4, T9 | `BlockedAuthorsTests` (replies); `errors.test.ts`; by hand |
| AC-9 | `GET /reports`, `GET /assessments/{id}`, `GET /posts/{id}`, `GET /replies/{id}`, `GET /reported-users`, `GET /users/{id}`, `POST /users/{id}/unblock` as support | T10 | by hand |
| AC-10 | `GET/POST/PUT/DELETE /rules` | T10 | by hand |
| AC-11 | The router's support guard; the header shows the link only to support | T7 | `router.test.ts` |
| AC-12 | One `api()`; one function that turns a refusal into a sentence; no infrastructure views | T6, T7 | `api.test.ts` (kept), `errors.test.ts` |

## Current state

- **Posts** ([spec 02](../../spec/features/02-posts.md)): `posts` (title 1–200, content 1–5000), `blocked_authors`; routes `/posts`, `/posts/{id}`; writes checked in the order `invalid-post`, `account-blocked`, `post-not-found`, `not-allowed`, with the author in the `UPDATE`/`DELETE` condition (C-05). `ValidatePost` reads `posts` only (02 §4). Code: `src/Services/Posts/`, tests `Posts.Tests` (82).
- **Reporting** ([spec 03](../../spec/features/03-reporting.md)): `POST /reports` takes `postId`; reports-service never reads posts; the saga asks posts-service ([10](../../spec/references/10-report-saga.md)). The unique indexes of D-06 and the `(reporter_id, post_id)` index work on any id.
- **Messages** ([spec 11](../../spec/references/11-messages.md)): `ValidatePost { reportId, postId, reportedUserId }`, `PostValidated { reportId, postId, title, content }`. Moderation stores neither title nor content; it passes them to the assessor.
- **Persistence:** `EfUnitOfWork` turns a unique violation (23505) into `UniqueConstraintException`; nothing maps a foreign-key violation (23503).
- **Gateway** routes `/users`, `/auth`, `/posts`, `/reports`, `/reported-users`, `/rules`, `/assessments` and serves `wwwroot` first (D-21, D-23).
- **Client** ([spec 06](../../spec/features/06-demo-page.md), D-23): one page, no router, tokens in memory; `api.ts`, `polling.ts` and their tests are reusable; `actions.ts`, `UserBar`, `CallLog`, `ReportsPanel`, `ReportedUserCard`, `demoUsers.ts` are the infrastructure views.
- **Accounts** ([spec 01](../../spec/features/01-accounts.md)): a blocked account's sign-in is 403 `account-blocked`; the account carries `blockedReason`.
- **Rules that apply:** C-01, C-02 (the client calls the gateway only), C-04 (`ValidatePost` only reads), C-05 (a reply to a deleted thread is refused by the foreign key, not by a check first), C-09 (EF Core, a migration), C-10.

## Spec change

Written first.

### `spec/features/02-posts.md`

- Title: **02 — Posts and replies.** Intro: a post opens a thread; a reply answers a post.
- **§1 Posts:** unchanged, plus: *a post's replies are deleted with it,* and *a post has a last-activity time: its creation time, then the time of its latest reply.* Column `last_activity_at`, filled from `created_at` for the posts that exist; index `ix_posts_activity` on `(last_activity_at DESC, id DESC)` replaces `ix_posts_newest`, and `ix_posts_author` becomes `(author_id, last_activity_at DESC, id DESC)` for `?authorId=`. An edit of the post doesn't move it; deleting or hiding a reply doesn't move it back.
- **New §2 Replies:** a reply has an id, the post it answers, an author (id and username from the token), a content of 1 to 5000 characters (trimmed, code points, as §1), and the times it was created and last changed. A reply answers a post, never another reply. Table `replies`: foreign key `post_id` → `posts(id)` `ON DELETE CASCADE`; check `char_length(content) BETWEEN 1 AND 5000`; index `(post_id, created_at, id)`.
- **§3 API** (was §2): `GET /posts` lists the 100 posts with the latest activity, latest first; a post in a response gains `lastActivityAt` and `replyCount` (the replies of authors who aren't blocked); and these rows:

| Call | Who | What it does |
|---|---|---|
| `GET /posts/{id}/replies` | anyone | The post's replies, oldest first, without the replies of blocked authors; at most 500. 404 `post-not-found`. |
| `POST /posts/{id}/replies` | logged in | Adds a reply from `{ "content" }`. 201 with the reply and a `Location` header `/replies/{replyId}`. 400 `invalid-reply`; 403 `account-blocked`; 404 `post-not-found`, also when the post is deleted while the reply is written (the foreign key refuses it). In the same transaction, the post's `last_activity_at` becomes the reply's time, by an update that only moves it forward (`WHERE last_activity_at < @time`), so two replies at once leave the later time. |
| `GET /replies/{id}` | anyone | One reply, also when its author is blocked. 404 `reply-not-found`. |
| `PUT /replies/{id}` | the author | Replaces the content. 200 with the reply. 400 `invalid-reply`; 403 `account-blocked`; 404 `reply-not-found`; 403 `not-allowed` for anyone else, support included. |
| `DELETE /replies/{id}` | the author, or support | 204. 403 `account-blocked`; 404 `reply-not-found`; 403 `not-allowed` for anyone else. |

  A reply in a response is `{ "id", "postId", "authorId", "authorName", "content", "createdAt", "updatedAt", "authorBlocked" }`. Writes are checked in the order `invalid-reply`, `account-blocked`, `*-not-found`, `not-allowed`; the author is in the `UPDATE`/`DELETE` condition, as for posts.
- **§4 Blocked authors** (was §3): the same rules for replies: writes refused with 403 `account-blocked`; `GET /posts/{id}/replies` and `replyCount` leave out blocked authors' replies; `GET /replies/{id}` still answers with `authorBlocked: true`.
- **§5 Validating a reported post** (was §4): *the id in `ValidatePost` names a post or a reply.* For a reply, the author checked is the reply's, and `PostValidated` carries the title `Re: <the post's title>` and the reply's content. A deleted reply doesn't exist.

### `spec/features/03-reporting.md`

- §1 and §2: *the post* becomes *the post or reply*; `postId` names either ([02 §5](../../spec/features/02-posts.md)). Nothing else changes: the indexes, the statuses, the codes.

### `spec/references/10-report-saga.md`, `spec/references/11-messages.md`

- 10 §2, the first step, and 11 §1, the rows of `ValidatePost` and `PostValidated`: `postId` names a post or a reply; for a reply, `title` is `Re: <the post's title>`.

### `spec/features/06-demo-page.md` → **06 — The forum client** (same number)

Rewritten, as built:

1. **What it is:** the forum's web client, served by the gateway at `/` (unchanged mechanism). Code `src/Clients/ForumWeb/`. Pages are addressed with a hash (`/#/threads/<id>`), so no page address can collide with an API path and the gateway needs no fallback route.
2. **Signing in:** Register (username, display name, password) and Sign in pages. The signed-in user (id, username, display name, role, token) is kept in the tab's session storage: a reload keeps it, closing the tab ends it. A 401 from any call signs out and goes to Sign in. The header shows the forum's name, *New thread* and *My reports* when signed in, *Support* for support only, and the user's display name with Sign out.
3. **Threads:** `#/` lists `GET /posts`, latest activity first: title, author, `replyCount`, and the time of the latest activity. `#/threads/new` starts one. `#/threads/<id>` shows the post (`GET /posts/{id}`) and its replies (`GET /posts/{id}/replies`), with a reply form at the bottom. Own posts and replies have Edit and Delete; support has Delete on all.
4. **Reporting:** a Report link on every post and reply by someone else opens a reason field; Send makes `POST /reports`. `#/my-reports` lists `GET /reports/mine` (the content reported, status in words: *being checked*, *accepted*, *rejected: <reason>*, *withdrawn*, *resolved*), read again every 2 seconds while one is `Pending`, with Withdraw for a `Pending` or `Accepted` one (`DELETE /reports/{id}`).
5. **A blocked account:** a 403 `account-blocked` on sign-in or on a write shows *Your account is blocked*, and signs the user out.
6. **Support** (`#/support`, role `support` only; anyone else sees *For support only*): *Reports* (`GET /reports`, filter by status; for each: reporter and reported user names from `GET /users`, the content from `GET /posts/{id}` or `GET /replies/{id}`, the reason, the status, and the verdict and assessor from `GET /assessments/{id}`); *Reported users* (`GET /reported-users`: accepted reports out of the threshold, the account's status and reason from `GET /users/{id}`, Unblock); *Rules* (`GET /rules`, add, edit, switch on or off, delete).
7. **Errors:** every refusal is shown next to the action as a sentence, with the code; known codes have their own sentence (for example 409 `duplicate-report`: *You have already reported this user*); a call that got no answer says *The forum can't be reached*.

### Other docs

- `spec/references/00-architecture.md` §1: path table gains `/replies` → posts-service; the client row names the forum client. §5, the *Client* row: `src/Clients/ForumWeb`.
- `spec/README.md`, `spec/features/README.md`: 02 and 06 retitled.
- Gateway `appsettings.json` route `/replies` (mentioned in 00 §1).

### Decisions

- **D-24 · Replies live in posts-service, and a reply is reported through `postId`** (*Provisional*). A reply is its own entity and table in posts-service, with a foreign key to its post. `ValidatePost` looks for the id among posts, then replies. Why: the report flow, its unique indexes, the messages and moderation stay as they are; R2 ("a post by the reported user") reads naturally for a reply; replies and their blocked-author rule belong with posts. Rejected: *a reply as a row of `posts` with a parent id* (a reply has no title, so the title's check constraint and every list query would need a branch); *a `replyId` field on reports* (a change to reports-service, the contracts, the saga and moderation for no gain in behaviour); *replies in a new service* (a fifth service and database for one table that needs the posts' foreign key).
- **D-25 · The web client is a forum UI, with Vue Router in hash mode; supersedes D-23** (*Provisional*; replacing the demo page is the engineer's decision). Keeps D-23's build and serving: Vite + Vue 3 + TypeScript, built into the gateway's `wwwroot` in the gateway image. Changes: Vue Router with hash history; the session in `sessionStorage`; no store library still. Why: a forum has pages; hash addresses keep page paths away from the API's paths (`/posts/…` would be both) and need no fallback in the gateway. Rejected: *HTML5 history* (a gateway fallback route for every page path and a clash with `/posts/{id}`); *Pinia* (one session object); *a component library* (styling a few forms and lists by hand is shorter than learning one in review); *keeping the demo page at `/demo`* (the engineer chose to replace it). D-23 gets status *Superseded by D-25*.

## Tasks

- [x] **T1 · Spec:** the spec change above; `D-24.md`, `D-25.md`, their lines in `20-decisions.md`; D-23's status line. Done when `python3 tool/validate.py` passes.
- [x] **T2 · Reply domain:** `Posts.Domain/Reply.cs` (`Create`, `IsWrittenBy`), `ReplyText.cs` (content rules shared with `PostText` through one internal helper). Done when `ReplyDomainTests` pass.
- [x] **T3 · Persistence:** `ReplyConfiguration` (table, FK cascade, check, index); `PostsDbContext.Replies`; migration `AddReplies`, read to check it creates the table, the FK with cascade, the check and the index, and nothing else; `IReplyRepository` + `ReplyRepository` (find, find with author-blocked, list for a post without blocked authors, add, update and delete with the author in the condition); `replyCount` in the posts list query and in `FindWithAuthorBlockedAsync` (a subquery, blocked authors left out). `Post.LastActivityAt` (set to `CreatedAt` by `Post.Create`), `ix_posts_activity`, the list ordered by it; the same migration adds the column, fills it from `created_at`, and swaps the index; `IPostRepository.MoveActivityForwardAsync(postId, time)`: one `ExecuteUpdate` with `last_activity_at < time` in its condition (C-05). `BuildingBlocks/Persistence/EfUnitOfWork.cs`: 23503 → new `ForeignKeyException` in `Common.Domain/IUnitOfWork.cs` (plumbing, no rule: C-06). Done when the service starts and migrates on an empty database.
- [x] **T4 · Reply use cases and API:** `Posts.Application/ReplyService.cs` (create, in one transaction: insert the reply, map `ForeignKeyException` to `PostNotFound` (no read of the post first, C-05), then `MoveActivityForwardAsync`), DTOs; `Posts.API/Controllers/RepliesController.cs` (`/replies/{id}`) and `GET/POST /posts/{id}/replies` on `PostsController`; `Models/ReplyRequest.cs`. Gateway `appsettings.json`: route `replies`. Done when `RepliesApiTests` and `BlockedAuthorsTests` pass.
- [x] **T5 · ValidatePost for replies:** `PostHandlers.HandleAsync(ValidatePost)` looks in posts, then replies (with the post's title); still read-only (C-04). Done when `ValidatePostTests` pass, the existing ones unchanged.
- [x] **T6 · Client: rename and reset:** `git mv src/Clients/DemoWeb src/Clients/ForumWeb`; update `vite.config.ts` (proxy gains `/replies`), `gateway.Dockerfile`, `tool/checks.py`, `.gitignore` comment, README, CLAUDE.md. Delete `actions.ts`, `demoUsers.ts` and its test, `UserBar`, `CallLog`, `ReportsPanel`, `ReportedUserCard`, `ActionResult`. Keep `api.ts` (the log becomes optional) and `polling.ts`. Add `vue-router` (exact version). Done when `npm test` and `npm run build` pass on a placeholder page.
- [x] **T7 · Client: session, router, header, errors:** `src/session.ts` (sign in, sign out, sessionStorage, 401 → sign out); `src/router.ts` (hash history, routes of 06, support guard); `src/errors.ts` (code → sentence); `App.vue` header; `LoginPage`, `RegisterPage`. Done when `session.test.ts`, `router.test.ts`, `errors.test.ts` pass.
- [x] **T8 · Client: threads:** `ThreadListPage`, `ThreadPage` (post, replies, reply form, edit, delete), `NewThreadPage`, `src/components/ReportForm.vue`. Done when AC-1, AC-3, AC-4 hold by hand.
- [x] **T9 · Client: My reports and the blocked notice:** `MyReportsPage` (poll while pending, Withdraw), `src/reportText.ts` (status and rejection reason in words); the blocked notice. Done when AC-5, AC-6, AC-8 hold by hand.
- [x] **T10 · Client: support area:** `SupportPage` with *Reports*, *Reported users*, *Rules* tabs. Done when AC-9, AC-10 hold by hand.
- [x] **T11 · End to end:** `tests/EndToEndTests/ReportingFlowTests.cs`: a case where four reports on posts and one on a reply block the user, and the reply is gone from `GET /posts/{id}/replies`; `ForumClient.cs` gains the reply calls. Done when it passes with `--e2e`.
- [x] **T12 · Self-check:** `python3 tool/checks.py --e2e` with the stack rebuilt; every criterion by hand in two browser windows (a user and support), from empty databases; `/forum-dev-verify S-006`.

## Tests

- **Posts.Tests**
  - `ReplyDomainTests`: content trimmed, 1–5000 code points, NUL refused; `IsWrittenBy`.
  - `RepliesApiTests`: a reply is created, listed oldest first, read, edited by its author only (support refused), deleted by its author or support; each code of the table; `Location`; **a reply to a deleted post is 404 `post-not-found` from the foreign key**: the test deletes the post and then posts the reply with the service's own path (no read of the post exists to skip, so removing the `ForeignKeyException` mapping makes it a 500); **deleting a post deletes its replies**; `replyCount` on `GET /posts` and `GET /posts/{id}`; **a reply moves its thread to the top of `GET /posts`**, and an edit of the post doesn't; **two replies to one thread at the same moment** (eight in parallel, as the other concurrency tests) **leave `lastActivityAt` at the latest reply's time**, which would fail if the update weren't conditional (an earlier one landing last would move it back).
  - `BlockedAuthorsTests`: a blocked author's reply is left out of the list and of `replyCount`, still readable by id with `authorBlocked: true`, and comes back on `UserUnblocked`; reply writes refused with 403 `account-blocked`.
  - `ValidatePostTests`: a reply by the reported user → `PostValidated` with `Re: <title>` and the reply's content; a reply by someone else → `post-not-by-reported-user`; a deleted reply → `post-not-found`; delivered twice → the same reply twice and no change (C-04).
- **Architecture tests:** unchanged; they cover the new types' layers.
- **Gateway tests:** `Api_paths_still_go_to_the_services` gains `/replies/x`.
- **Client (Vitest):** `session.test.ts` (stored and restored from a fake storage, cleared on sign out and on a 401), `router.test.ts` (support guard: a user and an anonymous visitor are refused, support passes), `errors.test.ts` (known codes, unknown code, status 0), `reportText.test.ts` (each status and each rejection reason); `api.test.ts` and `polling.test.ts` kept.
- **End to end:** the reply case of T11.
- **By hand:** AC-1 to AC-12 in two browser windows.

## Risks and open questions

1. **The client folder is renamed** (`DemoWeb` → `ForumWeb`). *Assumption:* yes; the name would mislead. It touches the Dockerfile, `checks.py`, README, CLAUDE.md.
2. **Demoing the case now takes six accounts.** In the UI that means signing in and out five times, or five private windows. *Assumption:* acceptable; `scripts/demo.sh` remains the quick path. Say if you want a support-only "seed demo data" button (it would bring back part of the demo page).
3. **`GET /users` for names in the support area** returns every account. Fine at prototype scale.
4. **Thread order** is latest activity first (the engineer's choice). Each reply is a second write, on its post's row; the conditional update keeps it monotonic without a lock. A deleted or hidden reply doesn't move the thread back: recomputing on delete, block and unblock would mean three more writes for a cosmetic order.
5. **A reply to a blocked author's thread** is allowed by the API (story Q3).
6. **`replyCount` costs a subquery** per listed post (at most 100, on an index). Fine here; the target design would keep a counter.
7. **D-23 is superseded**, and spec 06 changes meaning under the same number, as the doc-number rule allows.
8. **Deleting a thread deletes its replies, including reported ones.** The same is already true of a reported post (the saga then answers `post-not-found`); the target design's snapshot (design 30, posts row) is the fix, not in scope.

## Out of scope

As the story; also the target design's post snapshots, a counter column for replies, and any change to reports-service, moderation-service or users-service.

## Implementation notes

- 2026-11-25: written by the agent after the engineer asked for "a classic forum UI, not a showcase of infrastructure", chose replies as a new posts-service feature, and chose to replace the demo page. The story S-006 was drafted with it; both are `draft`.
- 2026-11-25: the engineer asked for the threads to be ordered by latest activity; added `last_activity_at` (spec 02 §1, §3; T3, T4; the tests).
- 2026-11-25: `status` set to `approved` on the engineer's word ("Approve as revised"); the story set to `ready` with it.
- 2026-11-25, implementation (`/forum-dev-implement S-006`). Deviations from the plan:
  - **`last_reply_at`, nullable, instead of `last_activity_at` filled from `created_at`.** Filling a new column from another needs `migrationBuilder.Sql`, which C-09 and `validate.py` forbid. The list orders by `coalesce(last_reply_at, created_at)`; the response still has `lastActivityAt`. No index serves that expression (one would need SQL in a migration), so `ix_posts_newest` was dropped rather than kept unused; at most 100 rows of a prototype's table are sorted (spec 02 §1, the comment in `PostConfiguration`).
  - **Spec 06 keeps its file name** `06-demo-page.md`, retitled *The forum client*: D-23 and the S-005 records link to it, and a decision page isn't edited.
  - **The router guard is `src/guard.ts`, tested in `guard.test.ts`;** the router itself is in `src/forum.ts` with the session and the call function, not a separate `router.ts`. `src/users.ts` loads account names for *My reports* and the support area.
  - **`ForeignKeyException`** in `Common.Domain`, mapped from 23503 in `EfUnitOfWork`, as planned. `TextRules` holds the trimming and length rules `PostText` and `ReplyText` share.
  - **Found in the browser:** after Unblock, the support area read the count before reports-service had reset it (UserUnblocked arrives a moment later). It now reads again every half second, for at most five seconds, until it has (spec 06 §6). The header colour in dark mode was also fixed (white on light blue).
  - **`vue-router` 5.5.0,** not 5.5.1: 5.5.1 was 12 days old.
- T12: `checks.py --e2e` passed with the stack rebuilt (7 end-to-end tests, including a reported reply). By hand in a browser: register, new thread, reply, edit and delete buttons only on one's own posts, report (rejected `no-violation` in *My reports*, updating by itself), a duplicate (409, shown as a sentence), the block (four reports through the API, the fifth too; the blocked user's sign-in shows the notice; the threads leave the list), the support area (reports with verdict and assessor, reported users, Unblock back to 0 of 5 and the threads back, a rule added, switched off and deleted), a normal user sent to *For support only*, and the thread page at phone width. The databases were not emptied first, and the five reports for the block were filed through the API, not five browser windows.

