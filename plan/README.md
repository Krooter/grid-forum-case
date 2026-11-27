# Plans

The working records of how the prototype was built: the stories, the plan for each, and the briefs given to subagents. They show the workflow of [`docs/development-workflow.md`](../docs/development-workflow.md) as it was used; what the prototype does is in [`spec/`](../spec/README.md).

| Folder | What's in it |
|---|---|
| [`stories/`](stories/) | One story per requirement of the case, with acceptance criteria. |
| `S-<n>/plan.md` | The plan for a story: the spec change, the tasks, the tests for each criterion, and the notes written while implementing. |
| [`briefs/`](briefs/README.md) | The instructions given to the subagents, as sent: the first round built three of the services ([`README.md`](briefs/README.md)); the second moved them to the layered structure ([`layers-README.md`](briefs/layers-README.md)). |

| Story | Requirement | Plan |
|---|---|---|
| [S-001 · Report a user, once](stories/S-001-report-a-user.md) | R1, R2 | [plan](S-001/plan.md) |
| [S-002 · Block at five reports](stories/S-002-block-at-five-reports.md) | R3 | [plan](S-002/plan.md) |
| [S-003 · Only valid reports count](stories/S-003-only-valid-reports-count.md) | R4 | [plan](S-003/plan.md) |
| [S-004 · Layered services on EF Core, with controllers and a gateway](stories/S-004-layers-ef-core-controllers.md) | the engineer's review of the first version | [plan](S-004/plan.md) |
| [S-005 · A web page to demonstrate the case](stories/S-005-demo-web-page.md) | R1 to R4, shown on a screen | [plan](S-005/plan.md) |
| [S-006 · A classic forum UI, with replies](stories/S-006-forum-ui-with-replies.md) | R1 to R4, in a forum; replaces the page of S-005 | [plan](S-006/plan.md) |

**About the status fields.** Every plan is approved by the engineer. S-005 and S-006 were approved before their code was written. S-001 to S-004 were built in one go on the engineer's instruction to complete the case: the agent wrote the spec before the code and the plans alongside it, and the engineer approved the plans after reviewing them against the built code. Each plan's implementation notes say which ([`docs/ai-workflow.md` §2](../docs/ai-workflow.md#2-the-method)).

**About paths.** The plans and briefs of S-001 to S-003 name the files of the first version (`src/Services/<Service>/<Service>.Api`, `tests/<Service>.Tests`, `schema.sql`). They are kept as written; S-004 moved that code to the structure of [`spec/references/00-architecture.md` §3](../spec/references/00-architecture.md#3-inside-a-service).
