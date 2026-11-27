<!-- spec: as-built -->
# 02 — Posts and replies

posts-service owns the posts and their replies. A post opens a thread; a reply answers a post. It listens on port 5102 and keeps its data in `posts-db`.

Code: `src/Services/Posts/` (`Posts.Domain`, `Posts.Application`, `Posts.Infrastructure` with the schema in `Configurations/` and `Migrations/`, `Posts.API/Controllers/`), tests `src/Services/Posts/Posts.Tests/`.

## 1. Posts

A post has an id, an author (the account id and the username, both taken from the token when the post is created), a title of 1 to 200 characters, a content of 1 to 5000 characters, the times it was created and last changed, and a last-activity time. The white space around the title and the content is removed before they are checked and stored; a character is a Unicode code point.

**Last activity** is the time of the post's latest reply, or the time it was created while it has none. An edit of the post doesn't move it, and deleting or hiding a reply doesn't move it back. Column `last_reply_at`, null until the first reply; the list orders by `coalesce(last_reply_at, created_at)`.

A post's replies are deleted with it.

## 2. Replies

A reply has an id, the post it answers, an author (id and username from the token), a content of 1 to 5000 characters, checked as a post's content (§1), and the times it was created and last changed. A reply answers a post, never another reply.

Table `replies`: a foreign key `post_id` → `posts(id)` with `ON DELETE CASCADE`; a check that `char_length(content)` is 1 to 5000; an index on `(post_id, created_at, id)`.

**Writing a reply moves its post's last activity forward,** in the same transaction as the insert: one update of the post whose condition includes `last_reply_at IS NULL OR last_reply_at < <the reply's time>`, so two replies written at the same moment leave the later time, whichever commits last. The reply is inserted without reading the post first: when the post doesn't exist, or is deleted while the reply is written, the foreign key refuses the row and the answer is 404 `post-not-found`.

## 3. API

| Call | Who | What it does |
|---|---|---|
| `POST /posts` | logged in | Creates a post from `{ "title", "content" }`. 201 with the post and a `Location` header. 400 `invalid-post` when the title or the content is empty or too long. |
| `GET /posts` | anyone | The 100 posts with the latest activity, latest first, without the posts of blocked authors (§4). `?authorId=` narrows the list to one author. |
| `GET /posts/{id}` | anyone | One post, also when its author is blocked. 404 `post-not-found`. |
| `PUT /posts/{id}` | the author | Replaces the title and the content. 200 with the post. 400 `invalid-post`; 404 `post-not-found`; 403 `not-allowed` for someone else's post, support included: support can delete a post, not rewrite it. |
| `DELETE /posts/{id}` | the author, or support | Deletes the post and its replies. 204. 404 `post-not-found`; 403 `not-allowed` for anyone else. |
| `GET /posts/{id}/replies` | anyone | The post's replies, oldest first, without the replies of blocked authors; at most 500. 404 `post-not-found`. |
| `POST /posts/{id}/replies` | logged in | Adds a reply from `{ "content" }` (§2). 201 with the reply and a `Location` header `/replies/{replyId}`. 400 `invalid-reply`; 404 `post-not-found`. |
| `GET /replies/{id}` | anyone | One reply, also when its author is blocked. 404 `reply-not-found`. |
| `PUT /replies/{id}` | the author | Replaces the content. 200 with the reply. 400 `invalid-reply`; 404 `reply-not-found`; 403 `not-allowed` for anyone else, support included. |
| `DELETE /replies/{id}` | the author, or support | Deletes the reply. 204. 404 `reply-not-found`; 403 `not-allowed` for anyone else. |

A post in a response is `{ "id", "authorId", "authorName", "title", "content", "createdAt", "updatedAt", "lastActivityAt", "replyCount", "authorBlocked" }`; `replyCount` counts the replies of authors who aren't blocked. A reply in a response is `{ "id", "postId", "authorId", "authorName", "content", "createdAt", "updatedAt", "authorBlocked" }`.

A write is checked in this order: `invalid-post` or `invalid-reply`, `account-blocked` (§4), `post-not-found` or `reply-not-found`, `not-allowed`. The author rule is part of the `UPDATE` and `DELETE` statements, not a check before them.

## 4. Blocked authors

posts-service keeps the ids of the blocked accounts in its own table, `blocked_authors`. It adds an id on `UserBlocked` and removes it on `UserUnblocked` ([11 §1](../references/11-messages.md#1-contracts)); it never asks users-service.

- Every write of a post or a reply from a blocked account answers 403 `account-blocked`.
- `GET /posts` leaves out the posts of blocked authors, in the query and before the limit of 100; `GET /posts/{id}/replies` and `replyCount` leave out their replies. They come back when the block is lifted.
- `GET /posts/{id}` and `GET /replies/{id}` still answer, with `authorBlocked: true`, so support can read reported content.

## 5. Validating a reported post

posts-service answers the saga's first question ([10 §2](../references/10-report-saga.md#2-steps)). The id in the `ValidatePost` command names a post or a reply: posts-service looks among the posts, then among the replies. It publishes:

| The post or reply | Reply |
|---|---|
| exists and its author is the reported user | `PostValidated`, with the post's title and content; for a reply, the title `Re: <the post's title>` and the reply's content |
| doesn't exist | `PostValidationFailed`, reason `post-not-found` |
| has another author | `PostValidationFailed`, reason `post-not-by-reported-user` |

A deleted post or reply doesn't exist. A blocked author's post or reply is still validated. The reply is written in the same transaction as the inbox row of the command ([11 §3](../references/11-messages.md#3-outbox-and-inbox)).
