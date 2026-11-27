# Forum reporting: system design

The case's Part 1: how the reporting feature would be designed in a microservice, event-driven system, taken further than the prototype on purpose.

| # | Doc | What it is |
|---|---|---|
| 30 | [System design](30-system-design.md) | The target architecture: services and their responsibilities, the diagram, the main flows, how duplicates and the threshold hold at scale, failure modes, trade-offs and alternatives. |
| 31 | [Gaps](31-gaps.md) | What the target design has and the prototype doesn't, and what it would take to get there. |

What the prototype does today is in [`spec/`](../spec/README.md), which is the source of truth for the code. This folder links into the spec; the spec never links here ([D-01](../spec/decisions/D-01.md)).
