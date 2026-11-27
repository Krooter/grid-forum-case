---
name: forum-dev-implement
description: Implement an approved plan of the forum reporting prototype from plan/S-<n>/plan.md. Applies the spec change first, works through the tasks, adds the tests, updates spec/ and the decision log to describe what was built, narrows design/31-gaps.md, and ends with a self-check. Warns first if the plan isn't approved. Use when the engineer asks to implement, build or start coding a planned story.
argument-hint: "[S-<n>]"
---

# forum dev implement

Keeps the code, the tests and `spec/` moving together, following the plan the engineer approved.

**Input:** $ARGUMENTS: a story id. If it's empty, ask.

## 1. Check the plan

- **No plan, or `status` isn't `approved`:** stop and say so. Offer `/forum-dev-plan S-<n>` first, or going ahead without approval. Continue only if the engineer explicitly chooses to, and record that choice under *Implementation notes*.
- **Uncommitted changes** that aren't part of this work: point them out before starting.

## 2. Spec first

Apply the plan's *Spec change* (task T1) before writing code, following `CLAUDE.md`:

- spec text describes the behaviour as built; `python3 tool/validate.py lint <file>` checks a doc;
- doc numbers never change;
- a decision gets its own page and its line in the index, with the same title; old ones are superseded, never edited; a decision made while building is *Provisional*.

## 3. Work through the tasks

For each task, in order:

1. Make the change, following `CLAUDE.md`, the constitution and the code around it. Put each piece in its layer: a rule with no I/O in the Domain, the use case in the Application, EF Core and anything external in the Infrastructure, the status codes in a controller.
2. Add the tests the plan lists, in the service's test project, named as sentences about behaviour.
3. Run the tests of the service you changed: `dotnet test src/Services/<Service>/<Service>.Tests`. After a change to an entity or its configuration, add a migration (the command is in `CLAUDE.md`) and read what it generated.
4. Tick the task in `plan.md`.

**Delegating a task to a subagent:** write its brief in `plan/briefs/` (what to read, what to build, the boundaries, what to report back), and give the agent the brief, not a summary of it. When it reports, review its work against `docs/review-rules.md` before ticking the task: read the code, run its tests yourself, and check every place it says it interpreted the spec. Record what the review changed in `docs/ai-workflow.md`.

When the plan turns out wrong:

- **A small deviation** (another file, a different helper): do it, and record it with the reason under *Implementation notes*.
- **A change of behaviour or scope:** stop and tell the engineer.

## 4. Update the spec to match what was built

- The feature and reference docs the change affects, as built. Something the plan didn't finish goes to `design/31-gaps.md`, not into the spec.
- A page and an index line for each new decision.
- Each gap the work closes is removed from `design/31-gaps.md` or narrowed, pointing to the spec section.

## 5. Self-check

- `python3 tool/checks.py` passes: `tool/validate.py`, the build, every unit, service and architecture test. For a change to the wiring between services, also `python3 tool/checks.py --e2e` with the Compose stack rebuilt.
- Every acceptance criterion is implemented and tested.
- `spec/` matches the code.

Report the results, and what the engineer should look at by hand. Then suggest `/forum-dev-verify S-<n>`.

**Don't commit or push unless the engineer asks. Don't set a plan to `approved` or a decision to *Accepted*.**
