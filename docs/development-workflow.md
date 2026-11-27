# Development workflow

How a change gets from a requirement to verified code in this project, with AI agents doing most of the typing and a person deciding and reviewing. The record of how it went for this prototype is in [`ai-workflow.md`](ai-workflow.md).

## The idea

An agent is fast and wrong in ways that look right. Three things keep its work checkable:

1. **A written specification that is the source of truth.** The agent is briefed with it and its work is reviewed against it, line by line: routes, status codes, error codes, messages, tables. Without it there is nothing to review against but the agent's own description of what it did.
2. **A decision log.** Every choice that isn't obvious gets a page: what was decided, why, and what was rejected. A decision an agent made is *Provisional* until the engineer confirms it, so it is always visible which choices a person has actually made.
3. **Rules that don't depend on the prompt.** The constitution and the review rules are files in the repo. Every agent reads the same ones, and so does the reviewer.

## The steps

```mermaid
flowchart LR
    story["Story<br/>plan/stories/"] --> plan["Plan<br/>/forum-dev-plan"]
    plan --> approve{"Engineer<br/>approves"}
    approve -- "changes" --> plan
    approve -- "yes" --> spec["Spec first<br/>spec/"]
    spec --> code["Code and tests<br/>/forum-dev-implement"]
    code --> verify["Verify<br/>/forum-dev-verify"]
    verify -- "findings" --> code
    verify -- "clean" --> review["Engineer reviews,<br/>confirms decisions"]
```

| Step | Who | Input | Output | Skill |
|---|---|---|---|---|
| **Story** | Engineer, with an agent | A requirement of [`case.md`](case.md) | `plan/stories/S-<n>-*.md`: Given / When / Then criteria, open questions with the assumption that will be built | |
| **Plan** | Agent | The story, the spec, the decisions, the code | `plan/S-<n>/plan.md`: the spec change, tasks, a test for every criterion | `forum-dev-plan` |
| **Approve** | Engineer | The plan | `status: approved`, or changes | |
| **Spec first** | Agent | The plan's spec change | `spec/` updated, as built; new decisions as *Provisional* pages | `forum-dev-implement` |
| **Code and tests** | Agent, or subagents with a brief each | The spec | Code, tests, ticked tasks, implementation notes | `forum-dev-implement` |
| **Verify** | Agent, read-only | The change, the story, the spec, [`review-rules.md`](review-rules.md) | Findings by severity; one line per criterion | `forum-dev-verify` |
| **Review** | Engineer | The findings, the code, the provisional decisions | Decisions moved to *Accepted* or superseded | |

## Delegating to subagents

Work that splits cleanly, here one service each, goes to subagents that run at the same time. Each gets a **brief**, a file in `plan/briefs/`, not a chat message:

- what to read first, in order: the rules, the spec sections, the reference implementation;
- what to build, and the points that are easy to get wrong;
- the boundaries: which folders are theirs, and that a change needed elsewhere is reported, not made;
- that the spec is the source of truth, and an unclear point is built to the closest reading and **listed**, not decided silently;
- what to report back: files, the test result, every interpretation, anything unfinished.

The last two are what make the result reviewable: the agent's list of interpretations is where the review starts.

## Reviewing an agent's work

For each piece of work, the reviewer:

1. reads the code, not only the report;
2. runs the tests, and doesn't take "passed" from the report;
3. goes through the agent's list of interpretations: each is accepted into the spec, changed, or rejected;
4. checks the tests for the rules that matter: would the test fail if the rule were removed? For a unique index or a lock, remove it and run the test (a mutation check);
5. runs the whole flow in the real stack, because service tests can't see wiring mistakes;
6. writes down what the review changed.

## Checks

| Command | What it runs |
|---|---|
| `python3 tool/validate.py` | The as-built rule on `spec/`, the decision index against the pages, every relative link, and the parts of the constitution a script can see: no SQL API, the broker only in its building block, four projects and a `Controllers/` folder per service. |
| `dotnet test src/Services/<Service>/<Service>.Tests` | One service's tests: its domain rules, and the service on a PostgreSQL that Testcontainers starts. |
| `dotnet test tests/ArchitectureTests` | The dependency rules between the layers and between the services. |
| `python3 tool/checks.py` | `validate`, the build, every unit, service and architecture test. |
| `python3 tool/checks.py --e2e` | The same, plus the end-to-end tests, through the gateway, against the Compose stack. |
