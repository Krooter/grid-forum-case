# Review rules

The rules a change is checked against, by the `forum-dev-verify` skill and by a person reviewing an agent's work. Change the rules here, not in a prompt.

## Inputs

- **The change:** the diff, plus uncommitted changes.
- **The story:** `plan/stories/S-<n>-*.md`: the acceptance criteria.
- **The plan:** `plan/S-<n>/plan.md`, with its implementation notes.
- **The spec:** the `spec/` docs the change or the story touches, and the decision log. `spec/` describes the prototype as built ([D-01](../spec/decisions/D-01.md)).
- **The constitution:** [`spec/references/12-constitution.md`](../spec/references/12-constitution.md).

## Rules

### Story vs code (W)

| ID | Rule | Severity |
|---|---|---|
| W-01 | Every acceptance criterion is implemented. | major |
| W-02 | Nothing is built beyond the story's scope, unless the plan's implementation notes record it and why. | minor |
| W-03 | Every acceptance criterion that code can test has an automated test, named after the behaviour. | major |

### Spec vs code (S)

| ID | Rule | Severity |
|---|---|---|
| S-01 | Behaviour that changed is described in `spec/` in the same change, and spec text that changed matches the code: routes, status codes, error codes, field names, messages, tables. | major |
| S-02 | A new decision has its own page, `spec/decisions/D-<n>.md`, and its line in the index with the same title. Old decisions are superseded, never edited. A decision an agent made is *Provisional* until the engineer confirms it. | major |
| S-03 | Something built that `design/31-gaps.md` lists as missing is removed from the gaps, or narrowed, with a pointer to the spec section. | minor |
| S-04 | Spec text follows the as-built rule: no "not built" notes, plans, status or links into `design/` (`python3 tool/validate.py lint <file>`). | minor |
| S-05 | Doc numbers don't change and are unique across `spec/` and `design/`; a new doc is added to its folder's README and to `spec/README.md`. | minor |

### Constitution (C)

Each rule of the constitution keeps its own ID (C-01 to C-10). Breaking one is a **blocker**.

### Code health (H)

| ID | Rule | Severity |
|---|---|---|
| H-01 | The solution builds with no warnings (`TreatWarningsAsErrors`). | blocker |
| H-02 | Every unit, service and architecture test passes. | blocker |
| H-03 | `python3 tool/validate.py` passes. | blocker |
| H-04 | A test asserts behaviour, not implementation, and would fail if the rule it names were removed. For a rule about concurrency or redelivery, the test provokes the race or the redelivery. | major |
| H-05 | No secret, token or key outside configuration; nothing sensitive in logs or responses. | blocker |
| H-06 | A handler does its work in the transaction it was given, publishes only through `IEventBus`, and doesn't commit. | blocker |
| H-07 | A change to an entity or its configuration comes with its migration, and the migration does what the change says: read it. | major |
| H-08 | Code is in its layer: a rule with no I/O in the Domain, a use case in the Application, EF Core and external calls in the Infrastructure, status codes in a controller. | major |

## Severity

| Severity | Meaning |
|---|---|
| **blocker** | Must be fixed before the change is accepted. |
| **major** | Should be fixed, or the engineer agrees why not. |
| **minor** | Fix now or record a follow-up. |
| **question** | Not sure; the author answers. |

## Findings

- Report only high-confidence findings. Anything uncertain is a **question**.
- Each finding has: severity, rule ID, location (`file:line`, spec section or acceptance criterion), what's wrong, the evidence, and a suggested fix.
- End with one line per acceptance criterion (met · partly met · missing) and the number of findings per severity.
- A review reports; it doesn't fix, merge or approve. The engineer decides.
