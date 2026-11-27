---
name: forum-dev-verify
description: Check the code of the forum reporting prototype against a story, its plan and spec/, using docs/review-rules.md. Reports missing acceptance criteria, scope beyond the story, mismatches between spec and code, broken constitution rules and weak tests. Read-only. Use when the engineer asks to verify, gap-check or review a change or an agent's work.
argument-hint: "[S-<n>]"
disallowed-tools: Edit, Write, NotebookEdit
---

# forum dev verify

The review, run the same way every time. **Read-only.** It reports; it doesn't fix. Offer to fix afterwards.

**Input:** $ARGUMENTS: a story id. If it's empty, verify every story in `plan/stories/`.

## 1. Gather the inputs

- **Rules:** read [docs/review-rules.md](../../../docs/review-rules.md). Apply every rule in it and nothing else.
- **The story and its plan:** `plan/stories/S-<n>-*.md`, `plan/S-<n>/plan.md`. The plan's *Implementation notes* explain intended deviations.
- **The change:** `git status` and `git diff` when the project is under git; otherwise the files the plan's tasks name.
- **The spec:** the docs the story touches, the decisions they cite, and the constitution.

## 2. Check

- **Each acceptance criterion:** met (cite the `file:line` and the test), partly met, or missing.
- **Scope:** changes the story doesn't ask for.
- **Spec vs code:** for each route, status code, error code, field, message and table the spec names, find it in the code; for each one in the code, find it in the spec. Missing decision page or index line; a decision marked *Accepted* that the engineer didn't make.
- **Constitution:** every rule, C-01 to C-10. Read the handlers for C-03, C-04 and H-06; read the repositories and the entity configurations for C-05 and C-09; check where each new type was put for C-10 (`tests/ArchitectureTests` catches a wrong reference, not a rule in the wrong layer).
- **Tests:** for each rule about concurrency or redelivery, is there a test that provokes it? Would the test fail if the rule were removed? When in doubt, say so as a *question* and propose the mutation to try (for example: remove the `RowLock.LockAsync` call, run the test).
- **Code health:** `python3 tool/checks.py`. Report each check as passed or failed, with its time.

## 3. Report

1. **Acceptance criteria:** one line each: `AC-n · status · evidence`.
2. **Findings,** most severe first: `severity · rule ID · location · what's wrong · evidence · suggested fix`.
3. **Totals** per severity, and whether the change is ready for the engineer's review (no blockers or majors left).

Report only high-confidence findings. Anything uncertain is a *question*.
