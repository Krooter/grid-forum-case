---
name: forum-dev-plan
description: Plan a story of the forum reporting prototype before any code is written. Reads the story in plan/stories/, the related spec/ docs, decisions and code, and writes plan/S-<n>/plan.md with the spec change (written first), the task split, the tests to add and how each acceptance criterion is covered. Use when the engineer starts work on a story or asks to plan a feature or a change.
argument-hint: "[S-<n>]"
---

# forum dev plan

Turns a story into a plan the engineer can approve before code exists. The plan is the brief for whoever implements it, a person or an agent.

**Input:** $ARGUMENTS: a story id. If it's empty, ask which story.

## 1. Read

- **The story:** `plan/stories/S-<n>-*.md`. If it doesn't exist, offer to draft it from `docs/templates/user-story.md` first; a story's acceptance criteria are Given / When / Then and name the requirement of `docs/case.md` they serve.
- **The spec:** the docs the story touches, found through `spec/README.md`. `spec/` is the prototype as built.
- **The decisions:** search the index `spec/decisions/20-decisions.md` and open only the pages that apply. Don't read the folder whole.
- **The constitution:** `spec/references/12-constitution.md`. A plan that needs to break a rule stops here and asks.
- **The code and tests** the change will touch.
- **The gaps:** `design/31-gaps.md`, for gaps this story closes.

## 2. Write the plan

`plan/S-<n>/plan.md`, from `docs/templates/plan.md`:

- **Spec change first.** The text that will go into `spec/`, as built, section by section. New routes with their status and error codes, new messages with their fields, new tables with their constraints.
- **Where each piece goes:** which layer of which service (Domain, Application, Infrastructure, API), and whether the model changes, which means a migration. If the story needs a decision the log doesn't have, draft it as **D-<next>**, with what was rejected and why, status *Provisional*.
- **Requirements table:** every acceptance criterion, the tasks that deliver it, the tests that prove it.
- **Tasks** in build order, each small enough to review in one sitting, each with the files it touches and a "done when". Work for a subagent gets a brief in `plan/briefs/` that names what to read, what to build, the boundaries and what to report back.
- **Tests:** for a rule that must hold under concurrency or redelivery, plan the test that provokes it (C-04, C-05, H-04).
- **Risks and open questions:** anything the story leaves unsaid. State the assumption that will be built.

## 3. Hand over

Show the engineer the summary, the spec change and the open questions. **`status` stays `draft`.** Only the engineer sets `approved`, with their name and the date. Don't start implementing.
