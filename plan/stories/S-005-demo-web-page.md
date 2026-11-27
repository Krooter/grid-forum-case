---
id: S-005
title: A web page to demonstrate the case
requirements: [R1, R2, R3, R4]
status: ready
---

## Story

As the engineer presenting the prototype, I want one web page where I can act as different forum users, report a post, and watch the reported user's count reach five and the account become blocked, so that the audience follows the case on a screen instead of reading terminal output.

## Context

The prototype has no user interface: it is used through `scripts/demo.sh` and `curl` against the API gateway (Specification 00 §1 "Services"). Everything the page needs already exists as API calls (Specification 01 to 05). This story adds a page and changes no service.

## Acceptance criteria

- **AC-1:** Given the running stack, when I open `http://localhost:5100/`, then the page loads from the gateway, with no other server to start; the client is built when the gateway's image is built.
- **AC-2:** Given the page, when I press "Create demo users", then one author and six reporters are registered and signed in, and I can switch between them, and the support account, with one click.
- **AC-3:** Given a signed-in user, when I write a post, then it appears in the post list with its author.
- **AC-4:** Given a post by another user, when I press Report and give a reason, then the report is filed, and its status and the steps of its saga appear and update by themselves until it is decided.
- **AC-5:** Given a user I have already reported, when I report them again, then the page shows the refusal (`duplicate-report`) and the count does not change.
- **AC-6:** Given a reported user, then a panel shows their accepted reports out of the threshold, and it changes to "Blocked", with the reason, when the fifth report is accepted.
- **AC-7:** Given a blocked user, when I act as them, then the page shows that signing in again and posting are refused, and their posts are gone from the list.
- **AC-8:** Given support, when I press Unblock, then the user is active again, the count is zero and the posts are back.
- **AC-9:** Given a report on a harmless post, then the page shows it rejected with `no-violation`, with the verdict and the assessor that gave it.
- **AC-10:** Given any error from the API, then the page shows its status and `code`; it never fails silently.

## Out of scope

- A real forum UI: threads, profiles, pagination, styling beyond what a demo needs.
- Any change to the services or their APIs.
- Production concerns: the page keeps tokens in memory and holds the demo passwords in its script.

## Open questions

1. Which technology? *Decided by the engineer:* a Vue client. *Assumption:* Vite, Vue 3 and TypeScript, built into the gateway's web root and served by the gateway (D-23, to be confirmed).
2. Should the page update by polling or by a push channel? *Assumption:* polling every second while something is pending; the services have no push channel.
