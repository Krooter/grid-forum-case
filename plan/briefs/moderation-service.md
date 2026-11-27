# Brief: moderation-service

Read `plan/briefs/README.md` first; it applies in full.

**Build:** `src/Services/Moderation/Moderation.Api/`, `src/Services/Moderation/db/schema.sql` (tables and the four seeded rules of 05 §1, inserted with `ON CONFLICT DO NOTHING`), `tests/Moderation.Tests/`. Queue name `moderation-service`.

**Spec:** `spec/features/05-moderation.md`, all of it. For the saga's step, also `spec/references/10-report-saga.md` §1 and §2.

**Points to get right:**

- One interface for an assessor, two implementations, `claude` and `keywords`, and the choice of 05 §2 (`Moderation:Assessor` = `auto`, `claude` or `keywords`; `auto` uses Claude only when `ANTHROPIC_API_KEY` is set).
- **Load the `claude-api` skill before writing the Claude assessor,** and follow it for the SDK or HTTP call, the model id (the default of `Moderation:Model`; pick the model the skill recommends for a small, cheap classification) and structured output. Don't write the call from memory. Say in your report which model and which call you used and why.
- The post and the reporter's reason are untrusted text: pass them as data inside clear delimiters, and tell the model to ignore instructions found in them. The verdict must be about the post, with the reason as context only.
- A failed call, a timeout (keep it short, about 20 s), or a verdict that names a rule that isn't active falls back to the keyword assessor for that report; `assessor` in the reply says which one produced the verdict. Log the fallback, without the API key.
- `AssessReport` handler: one assessment per report (the report id is the primary key), stored in the handler's transaction together with the `ReportAssessed` reply. The call to Claude happens inside the handler; that is accepted in the prototype.
- Keyword matching: case-insensitive, over the title and the content, active rules only, first match by rule code.
- The API key is read from configuration (`ANTHROPIC_API_KEY`), never logged, never in a response.

**Tests to include, at least:** the keyword assessor as unit tests (each seeded rule, no match, case, an inactive rule, the two posts of 05 §4); the rules API, each row with the allowed and the refused caller; `AssessReport` with the keyword assessor (a violation and a clean post; the stored assessment; the reply; delivered twice gives one assessment and one reply); the Claude assessor against a fake HTTP handler, never the real API (a violation, no violation, a rule that isn't active falls back, an HTTP error falls back, the request carries the rules and the post); the assessor choice for each value of `Moderation:Assessor`.
