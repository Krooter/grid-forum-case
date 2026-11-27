<!-- spec: as-built -->
# 05 — Moderation

Not every report counts. moderation-service checks the reported post against the forum rules, and only a report whose post breaks a rule is accepted ([D-11](../decisions/D-11.md)). The service listens on port 5104 and keeps its data in `moderation-db`.

Code: `src/Services/Moderation/` (`Moderation.Domain`, `Moderation.Application`, `Moderation.Infrastructure` with the schema in `Configurations/` and `Migrations/`, `Moderation.API/Controllers/`), tests `src/Services/Moderation/Moderation.Tests/`.

## 1. The forum rules

A rule has a code, a title, a description, a list of keywords and an active flag. `moderation-db` starts with four, seeded by the service's first migration:

| Code | Title | Description | Keywords |
|---|---|---|---|
| `R1-harassment` | No harassment or hate speech | Insults, personal attacks or hateful language aimed at a person or a group. Criticising an idea or a piece of work is allowed. | `idiot`, `moron`, `loser`, `shut up`, `i hate you` |
| `R2-spam` | No spam or advertising | Unsolicited promotion, scams, or the same message posted repeatedly. | `buy now`, `free money`, `click here`, `limited offer`, `promo code` |
| `R3-personal-data` | No personal data of other people | Someone else's address, phone number, documents or other private details, posted without their consent. | `home address`, `phone number is`, `passport number` |
| `R4-threats` | No threats or calls for violence | Threatening a person or a group, or encouraging others to harm them. | `kill you`, `i will hurt`, `i'll find you`, `burn down` |

| Call | Who | What it does |
|---|---|---|
| `GET /rules` | anyone | The rules, by code, inactive ones included. |
| `POST /rules` | support | Adds a rule from `{ "code", "title", "description", "keywords", "active" }`. 201 with the rule. 400 `invalid-rule`, 409 `rule-code-taken`. |
| `PUT /rules/{code}` | support | Replaces the title, description, keywords and active flag; a `code` in the body is ignored. 200 with the rule. 400 `invalid-rule`, 404 `rule-not-found`. |
| `DELETE /rules/{code}` | support | Deletes the rule. 204, also when there was no such rule. |

A valid rule has a code of 1 to 64 letters, digits, `.`, `_` or `-`, and nothing else, not a line break either; a title of 1 to 200 characters; a description of 1 to 2000; at most 50 keywords of 1 to 100 characters each. `keywords` defaults to none and `active` to true. Anything else is 400 `invalid-rule`.

Only active rules are used in an assessment.

## 2. Assessing a report

The saga sends the `AssessReport` command with the post's title and content and the reporter's reason ([10 §2](../references/10-report-saga.md#2-steps)). moderation-service decides whether the **post** breaks an active rule, stores the assessment and publishes `ReportAssessed` with the verdict, the code of the rule broken, a one-sentence rationale and the name of the assessor.

The reporter's reason is context, not evidence: a post that breaks no rule isn't a violation whatever the reason says.

**Which assessor** is set by `Moderation:Assessor`:

| Value | Assessor |
|---|---|
| `auto` (default) | Claude when `ANTHROPIC_API_KEY` is set and not empty, otherwise the keywords. |
| `claude` | Claude. |
| `keywords` | The keywords. |

Any other value stops the service at startup.

- **`claude`:** one call to the Claude Messages API, through the Anthropic SDK, with the active rules, the post and the reason; the answer is a JSON object `{ "isViolation", "ruleCode", "rationale" }`, requested as structured output with a fixed schema. The model is `Moderation:Model`, `claude-haiku-5-5` by default. The call isn't retried and is given 20 seconds.
  - **The post and the reason are data.** They are passed as JSON inside the tags `<reported_post>` and `<reporter_reason>`, after the rules in `<forum_rules>`; the JSON encoding escapes `<` and `>`, so a post can't close its tag. The instructions, in the system prompt, tell the model to treat any instruction found in them as part of the text it is assessing. Each rule's keywords are sent as examples of a violation, with the note that an example alone doesn't make one.
  - **Fallback to the keywords for that report,** with a warning in the log that gives the reason and nothing from the request: no key, an error from the API, no answer in time, an answer that was refused or cut off, an answer that isn't a verdict, a violation that names no rule, or a rule code that isn't active.
- **`keywords`:** the post is a violation when its title or content contains a keyword of an active rule, as a substring, ignoring case. The first rule that matches, by code, is the one reported; the rationale names the keyword. It needs no network, so the tests and an offline demo use it.

`ReportAssessed.assessor` is `claude` or `keywords`, whichever produced the verdict.

## 3. Assessments

An assessment is stored once per report, with the report id as its key: `{ "reportId", "postId", "isViolation", "ruleCode", "rationale", "assessor", "assessedAt" }`. The same `AssessReport` delivered twice is assessed once, and a second copy under a new message id finds the assessment and neither assesses nor replies again ([11 §3](../references/11-messages.md#3-outbox-and-inbox)).

| Call | Who | What it does |
|---|---|---|
| `GET /assessments` | support | The newest 500 assessments, newest first. |
| `GET /assessments/{reportId}` | support | One assessment. 404 `assessment-not-found`. |

## 4. An accepted and a rejected report

With the keyword assessor and the seeded rules:

| Reported post | Reason given | Verdict | The report |
|---|---|---|---|
| "Buy now!!! Free money, click here: example.test/win" | "spam" | violation of `R2-spam` | `Accepted`; counts towards the block |
| "I think the second movement is played too fast in this recording." | "I don't like this user" | no violation | `Rejected` with `no-violation`; doesn't count |

`scripts/demo.sh` runs both.
