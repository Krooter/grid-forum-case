# Brief, second round: posts-service

Read `plan/briefs/layers-README.md` first; it applies in full.

**Move:** `src/Services/Posts/_old/` to `Posts.Domain`, `Posts.Application`, `Posts.Infrastructure`, `Posts.API`, `Posts.Tests` under `src/Services/Posts/`. Spec: `spec/features/02-posts.md`. Queue name `posts-service`; context `PostsDbContext`. Old test count: 62.

**Points to get right:**

- The post is the entity; the title and content rules (trimmed, 1 to 200 and 1 to 5000 code points, no NUL character) are domain rules.
- The author rule stays inside the statement: an edit is `ExecuteUpdateAsync` and a delete is `ExecuteDeleteAsync` with the author in the `Where`, then "why not" as now. Keep the test with many deletes at the same moment.
- `GET /posts` still leaves out blocked authors in the query, before the limit of 100; `authorBlocked` on `GET /posts/{id}` is still computed in the query.
- `blocked_authors`: `UserBlocked` adds a row unless it exists, `UserUnblocked` removes it; both run inside the dispatcher's transaction and must stay safe to repeat. See the common rules for "insert unless it exists" and say what you chose.
- `ValidatePost`: the three rows of 02 §4, the reply through `IEventBus.Publish` with the report id as the correlation id.
- The two indexes of the old schema (`ix_posts_newest`, `ix_posts_author`) keep their names and their descending order (`IsDescending`).
