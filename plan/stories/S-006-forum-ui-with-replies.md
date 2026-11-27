---
id: S-006
title: A classic forum UI, with replies
requirements: [R1, R2, R3, R4]
status: ready
---

## Story

As a forum user, I want a normal forum: threads I can read, open, reply to and report, so that the reporting feature is used the way it would be in a real forum. As support, I want a place to see the reports, the reported users and the rules, and to lift a block.

## Context

The page of S-005 ([spec 06](../../spec/features/06-demo-page.md)) shows the infrastructure: a user switcher, the saga's steps, a call log. It proved the flow works; it doesn't look or behave like a forum. A post today is a title and a content with no replies ([spec 02](../../spec/features/02-posts.md)). The engineer decided: posts become threads with replies (a posts-service change), and the forum UI replaces the demo page at `/`. The scripted demo stays in `scripts/demo.sh` and the end-to-end tests.

## Acceptance criteria

- **AC-1:** Given the running stack, when anyone opens `http://localhost:5100/`, then they see the thread list: title, author, the number of replies and the time of the latest activity, the thread with the latest reply first; without signing in.
- **AC-2:** Given the forum, when I register and sign in, then I am signed in as that user until I sign out or close the tab, and the header shows who I am and a Sign out link.
- **AC-3:** Given I am signed in, when I start a thread, then it opens and appears at the top of the list; I can edit and delete my own thread, and support can delete anyone's.
- **AC-4:** Given a thread, when I open it, then I see the opening post and its replies, oldest first; signed in, I can reply, and edit or delete my own replies; support can delete any reply.
- **AC-5 (R2):** Given a post or a reply by someone else, when I press Report and give a reason, then the page says the report was sent, and *My reports* lists it with its status, which changes by itself from "being checked" to "accepted" or "rejected", with the reason for a rejection in plain words.
- **AC-6 (R1):** Given a user I have a pending or accepted report on, when I report another of their posts or replies, then the page says I have already reported this user, and nothing is counted.
- **AC-7 (R2, R3):** Given a reply, when it is reported, then the report is checked and counted exactly as a report on a thread's opening post.
- **AC-8 (R3):** Given five accepted reports on a user, then their threads and replies disappear from the forum, and when they try to sign in or to write, the page tells them their account is blocked.
- **AC-9 (R3, R4):** Given I am support, when I open the support area, then I see every report with its status, the reported content, the verdict and the assessor; and the reported users with their accepted reports out of the threshold and their status; Unblock makes the user active again and their threads and replies come back.
- **AC-10 (R4):** Given I am support, when I open the rules, then I can read them, add one, edit one, and switch one on or off.
- **AC-11:** Given I am not support, then I see no link to the support area, and opening its address shows that it is for support only.
- **AC-12:** Given any refused action, then the page shows a readable message next to it; it never fails silently. There is no user switcher, saga view or call log.

## Out of scope

- Categories or sub-forums, nested replies, quoting, pagination, search, profiles, avatars, notifications, rich text or markdown.
- Withdrawing a report from the UI is in (the API has it); editing a report is not (the API doesn't have it).
- Production concerns: the token is kept in the tab's session storage; no refresh tokens.

## Open questions

1. Can a reply be reported? *Decided:* yes (AC-7), through the same `postId` field of `POST /reports`, so reports-service, moderation-service and the messages don't change (D-24).
2. Thread order: newest thread first, or latest activity first? *Decided by the engineer:* latest activity first: a new reply moves its thread to the top.
3. Can someone reply to a thread whose author is blocked? *Assumption:* the API allows it; the forum doesn't show the thread, so nobody gets there from the UI.
