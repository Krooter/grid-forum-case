---
story: S-005
title: A web page to demonstrate the case
status: approved
approved-by: Cristian Voroneanu
approved-date: 2026-11-27
spec: [spec/features/06-demo-page.md, spec/references/00-architecture.md, spec/README.md, spec/features/README.md]
gaps: []
---

## Summary

Add a Vue client, `src/Clients/DemoWeb`, that drives the whole case through the existing API: create demo users, switch between them, post, report, watch the saga and the count, see the block, unblock. It is a Vite + Vue 3 + TypeScript single-page app with no router and no component library. Its production build goes into the API gateway's web root, so the gateway serves it at `/` and the page and the API share an origin: no CORS setup, and the demo still starts with one `docker compose up`. While developing, `npm run dev` serves it on port 5173 and Vite proxies the API paths to the gateway. No service changes.

The engineer chose Vue (this revision replaces a plain HTML/JS version of the plan). How it is built and served is the agent's proposal, D-23.

## Requirements

| Criterion | What it needs | Tasks | Tests |
|---|---|---|---|
| AC-1 | The client built into the gateway's web root, in the image; `/` answers `index.html`, API paths still proxied | T2, T3, T9 | `GatewayPageTests` (2 cases); by hand |
| AC-2 | `POST /users`, `POST /auth/login`; tokens in memory per user; a user switcher | T4 | `demoUsers.test.ts`; by hand |
| AC-3 | `POST /posts`, `GET /posts` | T5 | by hand |
| AC-4 | `POST /reports`, then `GET /reports/{id}` polled until the status isn't `Pending`; the saga's steps rendered | T6 | `polling.test.ts`; by hand |
| AC-5 | The 409's `code` shown; the count unchanged | T6 | `api.test.ts` (problem details); by hand |
| AC-6 | `GET /reported-users/{userId}` and `GET /users/{id}` as support, polled; 404 `user-not-reported` read as zero | T7 | `reportedUser.test.ts`; by hand |
| AC-7 | `POST /auth/login` and `POST /posts` as the blocked user, results shown; `GET /posts` | T7 | by hand |
| AC-8 | `POST /users/{id}/unblock` as support | T7 | by hand |
| AC-9 | `GET /assessments/{reportId}` as support | T6 | by hand |
| AC-10 | One `api()` function every call goes through, which logs the status and `code` | T4 | `api.test.ts`; by hand |

The page's behaviour against the running stack is checked by hand; the client's logic that has no DOM (the `api()` helper, polling, the count panel's reading of the responses) has Vitest tests, and the gateway has a test that it serves the page without shadowing the API.

## Current state

- **Gateway:** `src/Gateways/ApiGateway/Program.cs` maps `/health` and the reverse proxy; routes are in `appsettings.json`: `/users`, `/auth`, `/posts`, `/reports`, `/reported-users`, `/rules`, `/assessments` ([spec 00 §1](../../spec/references/00-architecture.md#1-services), [D-21](../../spec/decisions/D-21.md)). It serves no files. `tests/ArchitectureTests` checks it has no business code and no database.
- **Image:** the gateway is built by `deploy/docker/service.Dockerfile`, shared with the four services, which copies only `src/BuildingBlocks` and `src/Gateways` ([spec 00 §4](../../spec/references/00-architecture.md#4-deployment)). There is no Node anywhere in the build today.
- **Checks:** `tool/checks.py` runs `validate.py`, `dotnet build`, `dotnet test`. Node 24 and npm 11 are on the engineer's machine.
- **The API the client uses,** all through `http://localhost:5100`:

| Call | Auth | Spec |
|---|---|---|
| `POST /users` `{ username, password }` | none | [01 §3](../../spec/features/01-accounts.md#3-api) |
| `POST /auth/login` `{ username, password }` → `{ accessToken, user }` | none | [01 §2](../../spec/features/01-accounts.md#2-signing-in) |
| `GET /users/{id}` → `status`, `blockedReason` | any token | 01 §3 |
| `POST /users/{id}/unblock` | support | 01 §3 |
| `GET /posts`, `GET /posts?authorId=` | none | [02 §2](../../spec/features/02-posts.md#3-api) |
| `POST /posts` `{ title, content }` | token | 02 §2 |
| `POST /reports` `{ reportedUserId, postId, reason }` → 202 | token | [03 §2](../../spec/features/03-reporting.md#2-filing-a-report) |
| `GET /reports/{id}` → `status`, `rejectionReason`, `saga { state, history }` | the reporter or support | [03 §4](../../spec/features/03-reporting.md#4-reading-and-withdrawing) |
| `GET /reported-users/{userId}` → `acceptedReports`, `threshold`, `blockedAt` (404 until the first accepted report) | support | [04 §2](../../spec/features/04-blocking.md#2-the-block) |
| `GET /rules` | none | [05 §1](../../spec/features/05-moderation.md#1-the-forum-rules) |
| `GET /assessments/{reportId}` → `isViolation`, `ruleCode`, `rationale`, `assessor` | support | [05 §3](../../spec/features/05-moderation.md#3-assessments) |

- **Errors** are problem details with a `code` ([spec features README](../../spec/features/README.md)).
- **Support account** in Compose: `support` / `support-local-only`. **Demo content:** the two posts of [05 §4](../../spec/features/05-moderation.md#4-an-accepted-and-a-rejected-report); `scripts/demo.sh` is the same flow in shell and the reference for the order of calls.
- **Rules that apply:** the gateway holds no business rules and no database (D-21). The client calls only the gateway, so it adds no service-to-service call (C-02). Usernames are 3 to 32 characters of `a-z0-9_-`; passwords at least 8.

## Spec change

Written first.

- **New `spec/features/06-demo-page.md`** (starts with `<!-- spec: as-built -->`), sections:
  1. *What it is:* a Vue single-page app for demonstrating the case, served by the gateway at `/`; not a forum UI. Code: `src/Clients/DemoWeb/` (Vite, Vue 3, TypeScript); its build is written to the gateway's `wwwroot`. Run on its own with `npm run dev` on port 5173, which proxies the API paths to `http://localhost:5100`.
  2. *Acting as a user:* "Create demo users" registers `author-<n>` and `reporter1-<n>` to `reporter6-<n>` with the demo password and signs each in; `<n>` is a short random suffix so the button can be pressed again. Tokens are kept in the app's memory only and are gone on reload. A switcher selects who the next action is made as; support is always in it. The demo password and the support account's password are constants in the client, for the local stack only.
  3. *Posts:* the list from `GET /posts`, refreshed after each action and while a block is being applied; a form to post; two buttons that fill the form with the advertisement and the harmless opinion of 05 §4.
  4. *Reporting:* a Report button on every post that isn't the current user's, with a reason field; the list of the session's reports with status, rejection reason, the saga's steps and, read as support, the verdict and the assessor. A `Pending` report is read again once a second, as its reporter, until it is decided.
  5. *The reported user:* accepted reports out of the threshold as a row of marks, the account's status and the block's reason, read as support; a 404 `user-not-reported` shows as zero. Read once a second while a report on that user is pending and for five seconds after. Unblock, as support.
  6. *What a blocked user sees:* "Try to sign in" and "Try to post" as the blocked user, with the refusals shown.
  7. *Errors:* every call and its outcome is in a log at the bottom of the page; a refused call shows its HTTP status and `code` there and next to the action that caused it.
- **`spec/references/00-architecture.md`:**
  - §1: the gateway also serves the demo client's files; the path table gains `/` (and `/assets/`) → the demo client (link to 06).
  - §2: the diagram's client node becomes "Client: the demo page, curl, demo.sh, tests".
  - §4: the `api-gateway` row is built from `deploy/docker/gateway.Dockerfile`: a Node stage builds the client, the .NET stage publishes the gateway with the build in `wwwroot`.
  - §5: a fifth kind of test, *Client*: `src/Clients/DemoWeb/src/**/*.test.ts`, Vitest, needs Node; `checks.py` runs it.
- **`spec/README.md` and `spec/features/README.md`:** the row for doc 06 (service column: "the gateway serves it; it calls all four").
- **New decision D-23 · The demo client is a Vue app built into the gateway's web root** (*Provisional*; the choice of Vue is the engineer's, the rest the agent's). Decision: Vite + Vue 3 + TypeScript in `src/Clients/DemoWeb`, Composition API, no router, no store library (one `reactive` store module), no component library; built into `src/Gateways/ApiGateway/wwwroot` (git-ignored), which the gateway serves with the static-file middleware ahead of the proxy; the gateway image builds it in a Node stage. Why: same origin as the API, so no CORS and no second address; still one `docker compose up`; the dev server proxies to the gateway, so the same code works in both. Rejected: *plain HTML and JavaScript* (the first version of this plan; the engineer chose Vue); *a separate nginx container for the client* (a second address and either CORS in every service or a second set of proxy routes); *Nuxt* (a server-rendering runtime for one client-side page); *Pinia and Vue Router* (one page and one store don't need them); *committing the build output* (generated files in review).

## Tasks

- [x] **T1 · Spec:** `spec/features/06-demo-page.md`, the README and architecture edits, `spec/decisions/D-23.md` and its line in `20-decisions.md`. Done when `python3 tool/validate.py` passes.
- [x] **T2 · Gateway serves files:** `src/Gateways/ApiGateway/Program.cs`: `app.UseDefaultFiles(); app.UseStaticFiles();` after the request logging, before `MapForumHealth` and `MapReverseProxy`, with a comment pointing at 06 §1 and D-23. `.gitignore`: `src/Gateways/ApiGateway/wwwroot/`, `node_modules/`. New `src/Gateways/ApiGateway.Tests` (xUnit, `Microsoft.AspNetCore.Mvc.Testing`, added to `Forum.slnx`): `GatewayPageTests` with a `WebApplicationFactory<Program>` whose web root is a temp folder holding a stub `index.html`. Done when the tests below pass.
- [x] **T3 · Client scaffold and build:** `src/Clients/DemoWeb/`: `package.json` (exact versions, `package-lock.json` committed; scripts `dev`, `build` = `vue-tsc --noEmit && vite build`, `test` = `vitest run`), `vite.config.ts` (`build.outDir: ../../Gateways/ApiGateway/wwwroot`, `emptyOutDir: true`; dev `server.proxy` for `/users`, `/auth`, `/posts`, `/reports`, `/reported-users`, `/rules`, `/assessments`, `/health` → `http://localhost:5100`), `tsconfig.json`, `index.html`, `src/main.ts`, `src/App.vue` placeholder. New `deploy/docker/gateway.Dockerfile`: stage `node:24-alpine` runs `npm ci && npm run build`, then the .NET stages of `service.Dockerfile` with the built `wwwroot` copied in before `dotnet publish`; `docker-compose.yml` points `api-gateway` at it. Done when `npm run build` fills `wwwroot`, `dotnet run` of the gateway serves it at `/`, and `docker compose -f deploy/docker-compose.yml up --build -d` serves it at `http://localhost:5100/`.
- [x] **T4 · `api()`, the store, demo users:** `src/api.ts`: `api(method, path, { as, body })` adds the bearer token of the user named by `as`, sends JSON, parses problem details, appends `{ time, as, method, path, status, code }` to the log, returns `{ ok, status, body, code }`; never throws on an HTTP error. `src/store.ts`: one `reactive` object: users with tokens, the current user, the session's reports, the watched reported user, the log. `src/demoUsers.ts`: register and sign in the seven users and support. Components `UserBar.vue` (button, switcher) and `CallLog.vue`. Done when the Vitest cases pass and the switcher works against the stack.
- [x] **T5 · Posts:** `PostsPanel.vue`: the list with author names, the post form, the two "fill" buttons, refresh after each action. Done when AC-3 holds by hand.
- [x] **T6 · Reporting:** a Report button and reason on each post by someone else; `ReportsPanel.vue`: the session's reports with status, rejection reason, saga steps, verdict and assessor; `src/polling.ts`: a `pollUntil(read, done, { everyMs, timeoutMs })` used for reports, stopped when the component unmounts. Done when AC-4, AC-5 and AC-9 hold by hand.
- [x] **T7 · The reported user:** `ReportedUserPanel.vue`: the marks out of the threshold, status, reason, polled while a report on the user is pending and for five seconds after; `src/reportedUser.ts` turns the two responses into the panel's state (404 `user-not-reported` → zero); "Try to sign in", "Try to post" as the blocked user; Unblock as support. Done when AC-6 to AC-8 hold by hand.
- [x] **T8 · "Run the whole case":** plays the steps of `scripts/demo.sh` through the same functions the buttons use, with a short pause between them. Optional; do it last.
- [x] **T9 · Checks and docs:** `tool/checks.py`: a `client` step before `build` that runs `npm ci` (when `node_modules` is missing or older than `package-lock.json`), `npm test` and `npm run build` in `src/Clients/DemoWeb`, so the gateway build and its test see the real `wwwroot`. README: the page in *Run it*, the address table, Node 24 in the prerequisites, the client in *Layout*. `CLAUDE.md` *Code*: a line for `src/Clients/`. `docs/ai-workflow.md`: a line for this round. Done when `python3 tool/checks.py` passes.
- [x] **T10 · Self-check:** `python3 tool/checks.py --e2e` with the stack rebuilt; then each acceptance criterion by hand in a browser, in order, twice (from empty databases, and after pressing "Create demo users" again).

## Tests

- **Automated, .NET:** `src/Gateways/ApiGateway.Tests/GatewayPageTests.cs`:
  - `The_gateway_serves_the_demo_page_at_the_root`: `GET /` is 200 `text/html` with the stub's content.
  - `Api_paths_still_go_to_the_services`: `GET /posts` with no service behind it is 502 from the proxy, not 404 from the static files; `GET /health` is 200.
- **Automated, client (Vitest):**
  - `api.test.ts`: sends the chosen user's bearer token; a problem details body yields its `code`; a 409 doesn't throw; every call is logged with its status and code.
  - `polling.test.ts`: stops when the report is no longer `Pending`; stops at the timeout; stops when cancelled (fake timers).
  - `reportedUser.test.ts`: 404 `user-not-reported` reads as zero of five; `Blocked` with a reason; five accepted with the account still `Active` shows "blocking…".
  - `demoUsers.test.ts`: usernames carry the run suffix and fit `a-z0-9_-`, 3 to 32 characters.
- **Existing end-to-end tests:** still pass through the gateway, which shows the static-file middleware didn't shadow an API route.
- **By hand, in a browser:** AC-1 to AC-10 in order, twice as T10 says.

## Risks and open questions

1. **TypeScript or JavaScript?** *Assumption:* TypeScript, with `vue-tsc` in the build, so the API's shapes are written down once in `src/types.ts`.
2. **Node becomes a prerequisite** for `tool/checks.py` and for building the gateway image (the image gets it from `node:24-alpine`; the host needs it only for the checks and `npm run dev`). *Assumption:* acceptable. The alternative is a check that skips the client step when `npm` is missing, which lets a broken client pass.
3. **Browser end-to-end tests** (Playwright) are not planned; the page is checked by hand. Say if you want them, as a separate story.
4. **Route shadowing:** static files are matched before the proxy. Vite emits `index.html` and `/assets/*`, which clash with no API path. The gateway test guards it.
5. **A local `dotnet run` of the gateway without `npm run build`** serves no page (404 at `/`); the README says to build the client first, or to use `npm run dev`.
6. **Timing:** a report is decided about a second after it is filed, and posts-service learns of a block a moment after users-service. The client polls; it never assumes an immediate answer (D-17, D-09). With Claude as the assessor a verdict takes longer; the poll's timeout is 30 seconds.
7. **`GET /reports/{id}` is visible to its reporter and to support only:** each report is read as its reporter.
8. **The demo passwords and the support password are in the client's bundle.** Acceptable for the local stack and stated in the spec; not for anything else (C-07 allows the Compose values for local use).
9. **Story AC-1 said "no build step".** With Vue there is one, run inside the image build; the story's AC-1 and its open question 1 are updated to match. Confirm when you approve.

## Out of scope

As the story; also Playwright tests, a router, i18n, styling beyond what a demo needs, and any change to a service.

## Implementation notes

- This plan was written by the agent at the engineer's request, to be implemented in a new session with `/forum-dev-implement S-005`; `status` above is `approved`, set on the engineer's word ("Approve as written").
- 2026-11-25: the engineer approved the first version (plain HTML/JS), then asked for a Vue client before any code was written. This is the revised plan; `status` is back to `draft` for a new approval. No file outside `plan/` had been changed.
- 2026-11-25, implementation (`/forum-dev-implement S-005`, after the engineer approved the revised plan). Deviations from the plan, all small:
  - **TypeScript 5.9.3, not 7.** TypeScript 7 is the native compiler, and `vue-tsc` builds on the JavaScript compiler API that 5.x has.
  - **A report is read until its saga ends,** not just until its status leaves `Pending`: the report that crosses the threshold is `Accepted` while its saga waits in `BlockingUser`, and reading on shows the block being applied (spec 06 §4).
  - **One card per reported user** (`ReportedUserCard.vue`) instead of one `ReportedUserPanel.vue` watching a single user, so a demo that reports two users shows both. The button logic is in `src/actions.ts`, shared with "Run the whole case"; `ActionResult.vue` shows a refusal next to its button.
  - **The gateway test has seven cases,** not two: the page, an asset, four API paths (one per service) and `/health`. Removing `UseStaticFiles` fails the two page cases.
  - `deploy/docker/service.Dockerfile` no longer builds the gateway (only its comment changed); `.dockerignore` leaves out `node_modules` and `wwwroot`.
  - The saga's chain on the page first left out the starting state (the first step's `from`); seen in the browser and fixed.
- T10: `checks.py --e2e` passed with the stack rebuilt. The page was checked in a browser against the stack, twice, with users created on top of data left by earlier runs: "Run the whole case", then by hand: posting, an empty reason (400 `invalid-report`), a report, the same reporter again (409 `duplicate-report`, the count unchanged), Unblock (0 of 5, the posts back). The databases were **not** emptied first (no `down -v`), so the run "from empty databases" is for the engineer.
