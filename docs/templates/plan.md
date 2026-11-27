---
story: S-<n>
title: <story title>
status: draft            # draft → approved (set by the engineer, never by an agent)
approved-by:
approved-date:
spec: []                 # spec docs this plan changes
gaps: []                 # gap IDs in design/31-gaps.md this plan closes or narrows
---

## Summary

What will be built, in three or four sentences, and the approach.

## Requirements

| Criterion | What it needs | Tasks | Tests |
|---|---|---|---|
| AC-1 | | T2 | `tests/...` |

## Current state

What exists today: the relevant code, tests, spec sections and decisions.

## Spec change

Written first, so the intended behaviour can be reviewed before any code. For each doc: the section, and the text or a precise description of the change, as built.

- `spec/features/NN-...md` §n: …
- New decision **D-<next>** · <title> (only if one is needed)

## Tasks

- [ ] **T1 · Spec:** apply the spec change above.
- [ ] **T2 · <title>:** files: `src/...`. Change: …. Done when: ….
- [ ] **Tn · Self-check:** `python3 tool/checks.py`, every criterion covered, spec matches the code.

Keep tasks small and in build order. A task for a subagent names its brief in `plan/briefs/`.

## Tests

- **Automated:** test files and the cases to add.
- **By hand:** what to check in the running stack.

## Risks and open questions

## Out of scope

## Implementation notes

Filled in while implementing: deviations from the plan, and why.
