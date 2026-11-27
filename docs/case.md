# The case

The interview case this prototype answers, restated. The requirement numbers are used across the stories, the plans and the tests.

A forum application lets logged-in users post messages. Customer support needs a reporting feature to help identify inappropriate content.

## Functional requirements

| # | Requirement |
|---|---|
| R1 | A logged-in user can report another user only once, regardless of how many posts that user has made. Duplicate reports must not increase the count. |
| R2 | Each report must identify a post by the reported user and include a reason. |
| R3 | When five different users report a user, the system must block the reported user's account. |
| R4 (optional) | Define a small set of forum rules and use AI to assess whether the reported post violates them. Count only reports assessed as valid towards the five-report threshold. Document the rules and demonstrate an accepted and a rejected report. |

Assumptions about anything not specified, including what blocking an account means, must be documented.

## Deliverables and where they are

| Asked for | Where |
|---|---|
| Part 1: a system design for a microservice, event-driven architecture, with a diagram of the services and their responsibilities, free to over-engineer | [`design/30-system-design.md`](../design/30-system-design.md) |
| Part 2: a working prototype meeting R1 to R3 | `src/`, run with Docker Compose ([README](../README.md#run-it)) |
| Tests of the core behaviour, including duplicate reports and blocking at five distinct reporters | `tests/` ([README](../README.md#tests)) |
| Examples of the AI-agent workflow: the instructions given, how the work was reviewed and validated, the decisions the agents proposed and what became of them, limitations and mistakes | [`docs/ai-workflow.md`](ai-workflow.md), [`plan/`](../plan/README.md), [`spec/decisions/`](../spec/decisions/20-decisions.md) |
| A short README: architecture, assumptions, how to run and test | [`README.md`](../README.md) |
| A diagram of the implemented solution | [`spec/references/00-architecture.md`](../spec/references/00-architecture.md#2-diagram), [`spec/references/10-report-saga.md`](../spec/references/10-report-saga.md#1-sequence) |
| Design considerations: implementation choices and trade-offs, particularly duplicate prevention and the blocking threshold | [D-06](../spec/decisions/D-06.md), [D-07](../spec/decisions/D-07.md), [D-08](../spec/decisions/D-08.md); [`design/30` §5](../design/30-system-design.md#5-the-two-rules-that-must-hold) |
