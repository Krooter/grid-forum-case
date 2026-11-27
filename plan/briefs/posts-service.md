# Brief: posts-service

Read `plan/briefs/README.md` first; it applies in full.

**Build:** `src/Services/Posts/Posts.Api/`, `src/Services/Posts/db/schema.sql`, `tests/Posts.Tests/`. Queue name `posts-service`.

**Spec:** `spec/features/02-posts.md`, all of it. For the saga's first step, also `spec/references/10-report-saga.md` §1 and §2.

**Points to get right:**

- The author's id and name come from the token (`user.UserId()`, `user.Username()`), never from the request body.
- `blocked_authors` is this service's own copy, fed by `UserBlocked` and `UserUnblocked`; both handlers are safe to run twice and in either order of arrival for different users.
- `GET /posts` leaves out blocked authors' posts in SQL, not in memory; `GET /posts/{id}` still answers, with `authorBlocked`.
- `ValidatePost` handler: the three rows of the table in 02 §4; the reply's correlation id is the report id (it is the envelope's already).
- A deleted post that is validated afterwards is `post-not-found`.

**Tests to include, at least:** each API row with the allowed and the refused caller, and each validation error; the list order, the 100 limit and `?authorId=`; a blocked author (can't create, edit or delete; posts leave the list and come back after `UserUnblocked`; the post is still readable by id with `authorBlocked: true`); `ValidatePost` for each of the three cases, and delivered twice (one reply).
