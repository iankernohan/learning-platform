# AI provider and data-handling recommendation

**Research date:** 2026-11-16
**Decision status:** **PENDING OWNER DECISION — no provider is approved or enabled**

## Recommendation

For a separately scoped first integration, evaluate **Anthropic's commercial Claude API with Claude Haiku 5.5** and **OpenAI's API with GPT-6 Luna** as equal-price finalists. If the owner wants a privacy-first default before quality testing, prefer Claude Haiku 5.5 because Anthropic says conversation content is not retained by default (subject to feature-specific exceptions), while OpenAI documents up-to-30-day default abuse-monitoring retention. Anthropic's explicit no-at-rest-after-response commitment applies to its separately approved ZDR arrangement and eligible features, not automatically to every default request. This does not establish a quality winner: published price is identical, and no matched learning-workflow benchmark has been verified. Make the final provider/model selection only after a synthetic, same-task quality/latency/cost evaluation and owner approval of data flows, terms, region, and spend cap.

This is a recommendation, not authorization to create an account, provision credentials, enable paid use, or send learning material or answers. Until the owner decides, the existing fail-closed providers remain the runtime behavior.

Rationale and other candidates:

- The API supports schema-constrained structured output, matching the existing workflow contracts. Application validators must still reject invalid or ungrounded output.
- Anthropic's current API retention documentation says conversation content is not retained by default and retained data is not used for model training without express permission. This is a better documented default for sensitive notes and answers than the OpenAI API's default abuse-monitoring retention of up to 30 days.
- Haiku 5.5 and GPT-6 Luna have identical published standard input/output prices for the rates checked below. US-only inference is documented for Claude 4.6 and later, but does not by itself establish where data is stored.
- A provider adapter can implement this behind the existing application interfaces; no architecture or authentication change is recommended.
- Google's Gemini 3.1 Flash-Lite and 3.5 Flash-Lite are additional lower-cost-class models worth synthetic evaluation, although their published input/output rates are higher than the two finalists in this comparison. For sensitive application content, use only a paid Gemini API project; Google's terms say unpaid service content may be reviewed by people and used to improve products.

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

| Option | Structured output and privacy/retention | Published price per 1M tokens; region and operational considerations |
|---|---|---|
| **Anthropic Claude API — privacy-first finalist** | Structured outputs constrain responses to a supplied schema. The current API retention page says retained data is not used for training without express permission and conversation content is not retained by default; it describes feature exceptions and models/features that require retention. ZDR is not a default and must be requested/enabled for an organization and eligible features. | Haiku 5.5: **$0.10 input / $0.50 output** for prompts up to 100,000 tokens. `inference_geo: "us"` is supported for Claude 4.6+; global is default. The page treats inference geography and data storage as separate controls, so do not promise storage residency from inference pinning. US inference adds a documented 1.1x price multiplier for Claude 4.6+; standard global rates have no multiplier. Verify organization-specific rate limits and model availability. |
| **OpenAI API — equal-price finalist** | Structured Outputs supports JSON Schema, but refusals, incomplete responses, API errors, and business rules still need local handling. OpenAI says API content is not used to train/improve models unless the customer opts in. Default abuse-monitoring logs may include prompts/responses and are retained up to 30 days; ZDR/Modified Abuse Monitoring require approval and have feature/application-state exceptions. | GPT-6 Luna: **$0.10 input / $0.50 output** standard pricing. The public price page provides cached-token prices and separate rate cards; caching discounts do not apply in the estimate below. OpenAI documents data-residency controls, but verify whether the selected model, endpoint, and account can use the required region before promising residency. Confirm account-specific rate limits. |
| **Google Gemini API — adjacent low-cost alternative** | Gemini supports JSON Schema-constrained structured output. Use only a **paid** API project for user content: Google's current terms say paid-service prompts/responses are not used to improve products but are logged for a limited period for safety/legal purposes and may be stored transiently or cached in any country where Google or agents have facilities. Unpaid services may use content to improve products and may expose it to human reviewers; terms prohibit submitting sensitive/confidential/personal information to unpaid services. | Gemini 3.1 Flash-Lite: **$0.25 input / $1.50 output**; Gemini 3.5 Flash-Lite: **$0.30 / $2.50**. Thinking tokens are included in output billing. The cited Gemini API terms do not promise a fixed processing/storage country; confirm available region and applicable contract before any use. Do not select free quota/AI Studio for these data. |

All three providers can be called behind the provider-neutral workflow interfaces; schema support does not remove local semantic validation. Public pages do not establish this application's per-account quotas or end-to-end cancellation behavior. For all candidates, a locally cancelled/timed-out request may already have been processed remotely. A future adapter should propagate cancellation, enforce a bounded request deadline, cap input/output tokens and request volume, retry only safe transient failures with bounded attempts, and record sanitized errors only.

### Quality and reasoning benchmark evidence

The official pricing, structured-output, and data-control sources linked below do not provide a matched head-to-head reasoning or learning-task benchmark for Claude Haiku 5.5 versus GPT-6 Luna. I therefore do not infer quality from model marketing, price, or unmatched vendor-reported scores. The independent Artificial Analysis Intelligence Index v5.0.1 describes a nine-evaluation suite spanning coding, agent tasks, broad knowledge/science and other tests; that suite is useful context but is not a benchmark of source-grounded concept extraction, retrieval-item usefulness, or answer-evaluation fidelity. I did not verify comparable scores for this pair in that index, so no score is claimed here.

Before selecting the runtime model, compare candidates using the same synthetic, non-user corpus and versioned cases for extraction evidence fidelity/flags, retrieval usefulness/redundancy, and answer-evaluation correctness/grounding. Blind-score each output with fixed rubrics, run repeat trials, record prompt plus billable input/output (including reasoning tokens), latency, failures, and total cost, and test the same maximum-note size. The owner should approve the quality threshold and spend/latency trade-off before integration.

## Illustrative cost (not a quote)

Use published standard prices, no caching or discounts, and the same **billable** input/output token counts for each provider. Assume each Claude request remains below 100,000 input tokens and each generated-token total includes any billed reasoning/thinking tokens:

- Per new source: extraction **2,000 input / 1,000 output tokens**; retrieval generation **2,000 / 500**.
- Per answer evaluation: **1,200 input / 300 output tokens**.
- Example month: **100 new sources plus 2,000 evaluated answers**.
- Total: **2.8 million input** and **0.75 million output** tokens.
- Claude Haiku 5.5: `2.8 × $0.10 + 0.75 × $0.50 = $0.655`, or about **$0.66/month**. With the documented 1.1x US inference multiplier, about **$0.72/month**.
- OpenAI GPT-6 Luna: `2.8 × $0.10 + 0.75 × $0.50 = $0.655`, or about **$0.66/month**.
- Google Gemini 3.1 Flash-Lite: `2.8 × $0.25 + 0.75 × $1.50 = $1.825`, or about **$1.83/month**. Gemini 3.5 Flash-Lite: `2.8 × $0.30 + 0.75 × $2.50 = $2.715`, or about **$2.72/month**.

These equal-token calculations are a controlled price comparison, not a forecast of equal real-world usage or a quote. Different tokenizers, prompts, model reasoning, retries, and output lengths change token consumption; usage has not been measured on the application. Before implementation, measure each candidate with the same synthetic fixtures, count all billed tokens, set a hard input/output and daily request cap, and approve a monthly budget. There is no assumed free tier, credit, or spend in this decision.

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
- Google, [Gemini API pricing](https://ai.google.dev/gemini-api/docs/pricing)
- Google, [Gemini API Additional Terms of Service](https://ai.google.dev/gemini-api/terms)
- Google, [Structured outputs](https://ai.google.dev/gemini-api/docs/structured-output)
- Artificial Analysis, [Model comparison and Intelligence Index](https://artificialanalysis.ai/models)

### Dated source excerpts for independent verification

These short excerpts are captured from the linked official pages accessed on **2026-11-16**. They are included so the core claims can be checked even if direct access to vendor pages is unavailable to a reviewer. Prices are vendor-listed USD per million tokens unless the excerpt says otherwise.

- **Anthropic pricing:** the official pricing table labels rates by input/output tokens and lists “Claude Haiku 5.5” at **$0.10 / MTok** input for prompts up to 100,000 tokens and **$0.50 / MTok** output.
- **OpenAI pricing:** the standard pricing table lists `gpt-6-luna` at **$0.10 input, $0.50 output, $0.01 cached input** per million tokens. Its header labels the columns `Model | Input | Output | Cached input`.
- **Google pricing:** the Gemini API pricing table lists `gemini-3.1-flash-lite` at **$0.25 input / $1.50 output** and `gemini-3.5-flash-lite` at **$0.30 / $2.50** per million tokens; output pricing includes thinking tokens.
- **Anthropic retention:** “Conversation content (your prompts and Claude’s outputs) is not retained by default”; “Retained data is never used for model training without your express permission.” Its separately requested ZDR description says prompts/responses are not stored at rest after the API response for covered/eligible features.
- **OpenAI data controls:** “data sent to the OpenAI API is not used to train or improve OpenAI models” unless the customer opts in; default abuse-monitoring logs may contain prompts/responses and are retained “for up to 30 days.” ZDR/Modified Abuse Monitoring are subject to approval and feature limitations.
- **Google paid/unpaid terms:** for paid services, prompts/responses are not used to improve products, but are logged for a limited period for safety/legal purposes and “may be stored transiently or cached in any country” where Google or agents maintain facilities. For unpaid services, Google says content may be used to improve products and human reviewers may process input/output.
- **Google structured output:** “You can configure Gemini models to generate responses that adhere to a provided JSON Schema.” The documentation still requires application checks for correctness and supported schema constraints.
- **Artificial Analysis benchmark scope:** v5.0.1 “incorporates 9 evaluations,” including coding, agent, broad knowledge and science tasks. It is not a learning-workflow benchmark; this record makes no numeric model ranking claim.

For interpretation, refer to each linked source's full page and current terms, not only this short capture. Provider pages and prices can change after the research date.
