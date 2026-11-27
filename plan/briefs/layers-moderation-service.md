# Brief, second round: moderation-service

Read `plan/briefs/layers-README.md` first; it applies in full.

**Move:** `src/Services/Moderation/_old/` to `Moderation.Domain`, `Moderation.Application`, `Moderation.Infrastructure`, `Moderation.API`, `Moderation.Tests` under `src/Services/Moderation/`. Spec: `spec/features/05-moderation.md`. Queue name `moderation-service`; context `ModerationDbContext`. Old test count: 134.

**Points to get right:**

- The rule and the assessment are the entities. What a valid rule is (05 §1) is a domain rule. The keyword match is pure logic with no I/O: it belongs in the Domain or the Application, not in Infrastructure.
- `IAssessor` is an Application interface. The Claude assessor is the outside world: it, the Anthropic SDK reference, the `HttpClient`, the choice between assessors from `Moderation:Assessor` and `ANTHROPIC_API_KEY`, and its logging all live in Infrastructure. **Don't change the Claude call itself:** the same model default, request, schema, instructions, timeout and fallbacks; move the code, don't rewrite it. Its tests against the fake HTTP handler move with it unchanged.
- `rules.keywords` is a PostgreSQL `text[]`; map it as a primitive collection. The four seeded rules of 05 §1 go into the model with `HasData`, so they are in the migration; check that the generated migration inserts all four with their keywords. If `HasData` can't carry the arrays, insert them in the migration through the migration builder's API, not as SQL.
- One assessment per report: the report id is the primary key. The handler checks, assesses, adds, and publishes `ReportAssessed`; see the common rules for "insert unless it exists" inside a handler and say what you chose. A second copy of `AssessReport` under a new message id still neither assesses nor replies again.
- The rules API keeps its validation and its answers exactly (05 §1), including 204 for deleting a rule that doesn't exist.
- `tool/validate.py` allows an `HttpClient` only in `Moderation.Infrastructure`.
