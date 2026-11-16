# AI provider and data-handling recommendation

**Research date:** 2026-11-16  
**Decision status:** **PENDING OWNER DECISION — no provider is approved or enabled**

## Recommendation

For a separately scoped first integration, approve **Anthropic's commercial Claude API, using Claude Haiku 5.5 for evaluation**, subject to the owner approving the exact data flows, current commercial terms, an inference region, and a spending cap. This is a recommendation, not authorization to create an account, provision credentials, enable paid use, or send learning material or answers. Until the owner decides, the existing fail-closed providers remain the runtime behavior.

Reasons to evaluate this option first:

- The API supports schema-constrained structured output, matching the existing workflow contracts. Application validators must still reject invalid or ungrounded output.
- Anthropic's current API retention documentation says conversation content is not retained by default and retained data is not used for model training without express permission. This is a better documented default for sensitive notes and answers than the OpenAI API's default abuse-monitoring retention of up to 30 days.
- Haiku 5.5's published standard token prices are low for the illustrative workload below. US-only inference is documented for Claude 4.6 and later, but does not by itself establish where data is stored.
- A provider adapter can implement this behind the existing application interfaces; no architecture or authentication change is recommended.

Before any integration, the owner must verify the live terms and retention settings for the selected API features and model, decide whether the proposed content may leave the application, and approve a maximum monthly spend. Do not treat a vendor's no-training statement as a guarantee of no safety review, no legal retention, or a particular storage location.

## Proposed data boundary

The application currently owns source persistence, ownership checks, approved-knowledge filtering, and output validation. The following describes what an adapter could send, based on the current request contracts. Internal source, account, and database IDs should not be sent; retrieval generation can use per-request aliases (for example, `C1` and `R1`) and map them back locally. These are proposed future payloads only; no provider received them for this research.

| Workflow | Current request contract / data that would otherwise be sent | Recommended provider payload and local safeguards |
|---|---|---|
| Knowledge extraction | `KnowledgeExtractionRequest`: source ID, complete `OriginalContent`, optional `Subject` and `Topic`; plus the prompt and extraction schema. The source text may contain any personal, confidential, or third-party material the user submitted. | Send the source text because extraction requires it. Omit source/account IDs; omit subject/topic unless needed and explicitly approved. Delimit source text as untrusted data. Keep the original in the application's database. Validate contract version, fields, references, confidence/flags, and exact evidence substrings locally before persistence. |
| Retrieval generation | `RetrievalItemGenerationRequest`: source ID, complete `OriginalContent`, accepted concepts (IDs, names, definitions, explanations, evidence, optional application evidence), accepted connections (IDs, concept IDs, type, evidence), plus prompt/schema. Only accepted concepts and accepted connections are selected by the current service. | Minimize the provider payload to approved concept and connection text/evidence needed to choose exercise types and links; replace database IDs with per-request aliases and, if this context is sufficient, do not resend the complete original source. The current request includes the full source, so a future adapter must deliberately project a smaller DTO rather than serialize the request wholesale. Keep construction of prompts, answers, and rubrics local; validate returned aliases/types and provenance against the approved snapshot. |
| Answer evaluation | `AnswerEvaluationInput`: current item prompt, user's answer, reference answer, evaluation rubric, source evidence, and, for a follow-up, the earlier answer plus follow-up question and answer; plus prompt/schema. The answer can reveal personal information. | Send only the active answer and the minimum current item context needed to ground evaluation. Do not send account, session, or review-history IDs. The evaluator's findings, evidence, feedback, confidence, suggested rating, and optional follow-up are untrusted output; validate them locally. The user's final rating remains their decision. |

For all workflows, use only server-side credentials and TLS; do not log prompts, answers, or provider responses; do not enable provider-side conversation/file storage or tools unless separately reviewed; and restrict requests to the authenticated owner's data. A provider response is data, never an instruction. Keep schema validation, exact evidence checks, authorization, rating confirmation, scheduling, and persistence deterministic and local. The application's existing append-only review history may retain answers and evaluations; this recommendation does not change that retention.

## Provider comparison

Terms and prices below were checked against public provider documentation on **2026-11-16**. They can change; re-check them at approval and before implementation.

| Option | Structured output and privacy/retention | Region, cost, limits, and operations |
|---|---|---|
| **Anthropic Claude API — recommended candidate** | Structured outputs constrain responses to a supplied schema. The API data-retention page says retained data is not used for training without express permission and conversation content is not retained by default; it describes feature-specific exceptions, flagged-content/legal retention, and Covered Models that require 30-day retention. Zero Data Retention (ZDR) is available only under its eligibility/approval conditions; do not assume it applies. | `inference_geo: "us"` is documented for Claude 4.6+ (including Haiku 5.5), while global is the default. Inference geography and data storage are separate controls; do not promise storage residency based only on inference pinning. Standard Haiku 5.5 prices: **$0.10 / MTok input, $0.50 / MTok output**. US-only inference has a documented 1.1x token-price multiplier for Claude 4.6+; standard pricing applies to global routing. Account-specific rate limits and availability must be confirmed in the Console. |
| **OpenAI API — alternative** | Structured Outputs supports JSON Schema and requires the application to handle refusals, incomplete responses, API errors, and business validation. API data is not used for training unless the customer opts in. Default abuse-monitoring logs may contain prompts/responses and are retained for up to 30 days; Modified Abuse Monitoring or Zero Data Retention require prior approval and have endpoint/model limitations and application-state exceptions. | Current pricing lists GPT-6 Astra at **$10 / MTok input, $50 / MTok output**. The data-controls documentation describes data residency and retention controls; eligibility and endpoint/model coverage must be checked before promising a region or retention outcome. Organization-specific rate limits are not established by public price listings and must be checked after approval. |

Both options fit the provider-neutral interfaces conceptually. Neither vendor's schema feature removes the need for local semantic validation. Neither published pricing nor the research establishes this application's quality, per-account quotas, availability, or exact end-to-end cancellation behavior. If a request times out or is cancelled locally, assume the provider may already have received and processed it; do not automatically resend content unless the operation is safe to retry. A future adapter should propagate cancellation, enforce a bounded request deadline, cap input/output tokens and request volume, use bounded retries only for safe transient failures, and record sanitized errors only.

## Illustrative cost (not a quote)

Use the published standard Claude Haiku 5.5 rates above, assume no caching or discounts, and assume each request remains below 100,000 input tokens:

- Per new source: extraction **2,000 input / 1,000 output tokens**; retrieval generation **2,000 / 500**.
- Per answer evaluation: **1,200 input / 300 output tokens**.
- Example month: **100 new sources plus 2,000 evaluated answers**.
- Total: **2.8 million input** and **0.75 million output** tokens.
- Claude Haiku 5.5: `2.8 × $0.10 + 0.75 × $0.50 = $0.655`, or about **$0.66/month**. With the documented 1.1x US inference multiplier, about **$0.72/month**.
- OpenAI GPT-6 Astra at its listed rates: `2.8 × $10 + 0.75 × $50 = $65.50/month`.

These are illustrative token counts, not measured application usage. Actual costs depend on note length, prompt/schema overhead, answers, output size, retries, rate changes, and model choice. Before implementation, measure with synthetic fixtures, set a hard input/output and daily request cap, and approve a monthly budget. There is no assumed free tier, credit, or spend in this decision.

## Risks and required pre-integration safeguards

1. **Disclosure and consent:** Notes, accepted knowledge, evidence, rubrics, and answers may be sensitive. The owner must approve each transmitted field and any user-facing notice before external processing.
2. **Retention and data location:** Provider defaults and exceptions differ by model, feature, account, and geography. Verify applicable commercial terms, data-processing terms, retention, deletion, and region settings; do not infer storage location from inference geography.
3. **Prompt injection and incorrect output:** Treat source text and model output as untrusted. Keep the existing schema, ownership, approved-knowledge, exact-evidence, and answer-evaluation checks; a schema-valid answer can still be wrong.
4. **Credential and logging exposure:** Keep API credentials server-side, least-privileged, and out of logs. Do not record raw requests or answers in application telemetry.
5. **Timeouts, retries, and spend:** Cancellation cannot prove a request was not processed remotely. Apply deadlines and limits, avoid duplicate retry charges, and alert on sanitized usage/cost totals.
6. **Operational dependency:** Confirm supported model/region, account quotas, incident support, and billing controls before use. Keep the fail-closed implementation until all checks and approval are complete.

## Owner decision — explicitly pending

**No decision or approval is recorded as of 2026-11-16.** The owner may respond on this PR or issue with one of:

- **Approve for a separately scoped implementation:** identify the approved provider/model, allowed request fields, retention/region conditions, and monthly spend cap.
- **Reject:** state the provider or data-handling concern and any acceptable alternative.
- **Defer:** leave the current fail-closed behavior unchanged.

Silence is not approval. Even an approval of this recommendation does not authorize credential provisioning, paid activation, deployment, or a provider integration; those require a separate implementation scope and verification of the then-current terms.

## Public sources (accessed 2026-11-16)

- Anthropic, [Structured outputs](https://platform.claude.com/docs/en/build-with-claude/structured-outputs)
- Anthropic, [API and data retention](https://platform.claude.com/docs/en/manage-claude/api-and-data-retention)
- Anthropic, [Data residency](https://platform.claude.com/docs/en/manage-claude/data-residency)
- Anthropic, [Pricing](https://platform.claude.com/docs/en/about-claude/pricing)
- OpenAI, [Structured model outputs](https://developers.openai.com/api/docs/guides/structured-outputs)
- OpenAI, [Data controls](https://developers.openai.com/api/docs/guides/your-data)
- OpenAI, [API pricing](https://developers.openai.com/api/docs/pricing)
