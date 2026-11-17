# AI provider and data-handling decision

**Research date:** 2026-11-16
**Decision status:** **OWNER DECISIONS RECORDED** — GPT-6 Luna selected; data
boundaries, required disclosure, monthly budget, and benchmark approved for the
separately scoped integration.

## Decision

Select **OpenAI's commercial API with GPT-6 Luna (`gpt-6-luna`)** as the initial provider/model for the first separately scoped AI integration in this application.

This is a pragmatic starting choice, not a claim that Luna is demonstrably more capable than Claude Haiku 5.5. The published standard input/output rates are equal, and no matched benchmark for this application's extraction, retrieval, and answer-evaluation workflows has been verified. Token count alone is not a measure of reasoning quality: a model that uses fewer tokens may simply be more efficient, while additional reasoning tokens may help on some tasks but also add latency and cost. We have not measured that trade-off for these two models. Luna's lower cached-input rate and its higher long-context price threshold (272,000 input tokens versus Haiku's 100,000-token standard tier) are useful economic advantages, but actual savings must be measured rather than assumed.

The privacy difference is real: Anthropic's default conversation-content retention position is stronger. However, OpenAI says API data is not used to train models by default, and its up-to-30-day abuse-monitoring retention is an acceptable trade-off for this application's initial, deliberately minimized payloads, provided the safeguards below are implemented. Do not send unnecessary personal or confidential information; keep credentials server-side; do not log prompts, answers, or responses; set `store: false` where supported; and verify the selected endpoint's current data controls before production use. If the application later handles highly sensitive records, serves a population requiring stricter retention guarantees, or obtains a contractual zero-retention requirement, revisit the provider decision before transmitting that data.

This decision selects a provider/model for the next implementation step only.
It does not itself authorize credential provisioning, paid activation,
deployment, or sending user content. The owner has approved the minimized
workflow payloads, required user disclosure, a $5 maximum-target monthly API
budget, and the synthetic benchmark gates recorded below. Before activation,
implement and verify the disclosure and fail-closed behavior; verify current
terms and provider controls/region; configure and verify the provider-side
spending limit; and pass the approved benchmark. Until then, the existing
fail-closed providers remain the runtime behavior.



Rationale and alternatives:

- Luna supports schema-constrained structured output, matching the existing workflow contracts. Application validators must still reject invalid or ungrounded output.
- Haiku 5.5 and GPT-6 Luna have identical published standard input/output prices. Luna's cached-input price is lower, and its standard pricing tier extends to 272,000 input tokens before long-context surcharges; Haiku's standard tier applies up to 100,000 input tokens. These are pricing advantages, not evidence that Luna necessarily consumes fewer tokens on a given task.
- Anthropic retains a stronger default conversation-content retention position. That advantage is acknowledged, but is not considered decisive for the initial minimized-data use case with the controls specified above.
- A provider adapter can implement Luna behind the existing application interfaces; no architecture or authentication change is recommended.
- Google's Gemini 3.1 Flash-Lite and 3.5 Flash-Lite remain alternatives for a future benchmark, but are not selected for the initial integration.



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

### Approved synthetic benchmark and release gates

The official pricing, structured-output, and data-control sources linked below do not provide a matched head-to-head reasoning or learning-task benchmark for Claude Haiku 5.5 versus GPT-6 Luna. I therefore do not infer quality from model marketing, price, or unmatched vendor-reported scores. The independent Artificial Analysis Intelligence Index v5.0.1 describes a nine-evaluation suite spanning coding, agent tasks, broad knowledge/science and other tests; that suite is useful context but is not a benchmark of source-grounded concept extraction, retrieval-item usefulness, or answer-evaluation fidelity. I did not verify comparable scores for this pair in that index, so no score is claimed here.

The owner approved a small synthetic benchmark on 2026-11-17. Use synthetic material only; personal or real user learning content is prohibited. Establish expected results before examining model outputs and blind-score outputs against fixed rubrics:

- **Extraction:** at least 10 cases; target at least 9/10 passing.
- **Retrieval generation:** at least 10 cases; target at least 8/10 passing.
- **Answer evaluation:** at least 20 cases; target at least 18/20 passing. Include
  correct, partially correct, incorrect, plausible misconception, and
  correct-but-poorly-explained answers.

The following are zero-tolerance failures, regardless of aggregate score:
fabricated source references; unsupported evidence presented as fact;
materially incorrect answers classified as fully correct; and any output that
fails application validation. These thresholds are minimum release gates and a
practical sanity check, not statistical proof of reliability. The benchmark has
not yet been run; record results before enabling live processing of user content.
Synthetic benchmark calls are separate from live user processing and require the
same verified spending and application safeguards; this decision does not
authorize provisioning credentials or activating production.

## Illustrative cost (not a quote)

Use published standard prices, no caching or discounts, and the same **billable** input/output token counts for each provider. Assume each Claude request remains below 100,000 input tokens and each generated-token total includes any billed reasoning/thinking tokens:

- Per new source: extraction **2,000 input / 1,000 output tokens**; retrieval generation **2,000 / 500**.
- Per answer evaluation: **1,200 input / 300 output tokens**.
- Example month: **100 new sources plus 2,000 evaluated answers**.
- Total: **2.8 million input** and **0.75 million output** tokens.
- Claude Haiku 5.5: `2.8 × $0.10 + 0.75 × $0.50 = $0.655`, or about **$0.66/month**. With the documented 1.1x US inference multiplier, about **$0.72/month**.
- OpenAI GPT-6 Luna: `2.8 × $0.10 + 0.75 × $0.50 = $0.655`, or about **$0.66/month**.
- Google Gemini 3.1 Flash-Lite: `2.8 × $0.25 + 0.75 × $1.50 = $1.825`, or about **$1.83/month**. Gemini 3.5 Flash-Lite: `2.8 × $0.30 + 0.75 × $2.50 = $2.715`, or about **$2.72/month**.

These equal-token calculations are a controlled price comparison, not a forecast of equal real-world usage or a quote. Different tokenizers, prompts, model reasoning, retries, and output lengths change token consumption; usage has not been measured on the application. The owner approved a **$5 maximum-target monthly API budget** on 2026-11-17. Before activation, configure and verify a provider-side hard spending limit consistent with that budget and alert at **$1** and **$4**. Application-level request counters, including counters that reset on process restart, are operational safeguards only; they do not enforce or verify provider billing spend and are not a substitute for the provider-side limit.

The owner confirmed on 2026-11-17 that synthetic benchmark API usage is
included in the existing $5 monthly budget, not a separate one-time allowance.
Use the same verified provider-side spending limit and application-level
safeguards as normal API usage, and prioritize completing the benchmark within
the remaining monthly budget. Do not increase spending limits to accommodate
it. If it cannot be completed within the budget, stop and report the estimated
additional cost; do not exceed the approved budget. There is no assumed free
tier, credit, or spend beyond that budget.

## Decisions recorded and remaining pre-integration safeguards

1. **Data transmission — approved:** Knowledge extraction may send only the
   original submitted source text. Retrieval generation may send approved
   concepts, connections, and necessary evidence, and should avoid resending
   the full source when unnecessary. Answer evaluation may send the active
   answer and minimum necessary evaluation context. Omit unnecessary account,
   source, session, and database identifiers. These boundaries and the
   workflow-specific local safeguards in this record are conditions of the
   approval.
2. **User disclosure — required:** Inform users when their content is processed
   by an external AI provider. Prefer clear onboarding/first-use disclosure
   and a contextual indication when content is transmitted. Do not transmit
   content if required approval or provider configuration is absent. The
   disclosure and fail-closed behavior must be implemented before live use.
3. **Provider terms and data location:** Provider defaults and exceptions
   differ by model, feature, account, and geography. Verify current commercial
   and data-processing terms, retention, deletion, supported model/endpoint,
   and region settings; do not infer storage location from inference geography.
   The existing `ProviderControlsVerified` flag is an operator assertion, not
   an automatic verification.
4. **Budget and spend enforcement:** The approved monthly budget is $5 maximum
   target. Configure and verify a provider-side hard spending limit, with
   alerts at $1 and $4, before activation. Application-level request counters
   are not provider billing enforcement. Benchmark usage shares this budget
   and these safeguards; stop and report estimated additional cost if it
   cannot be completed within the budget. Do not increase spending limits.
5. **Benchmark:** Run the approved synthetic benchmark and meet all per-workflow
   minimum thresholds and zero-tolerance requirements above before live
   processing of user content. No personal or real user learning material may
   be used in the benchmark.
6. **Output and prompt safety:** Treat source text and model output as
   untrusted. Keep schema, ownership, approved-knowledge, exact-evidence, and
   answer-evaluation checks; a schema-valid answer can still be wrong.
7. **Credentials, logging, timeouts, and retries:** Keep API credentials
   server-side, least-privileged, and out of logs. Do not record raw requests
   or answers in application telemetry. Cancellation cannot prove a request
   was not processed remotely; apply deadlines and bounded retries, avoid
   duplicate retry charges, and alert on sanitized usage/cost totals.
8. **Activation remains blocked:** Keep providers fail-closed. Credential
   provisioning, provider activation, deployment, and transmission of actual
   user content remain blocked until their respective implementation and
   verification requirements are satisfied.

## Owner decisions — recorded 2026-11-17

- **Provider/model:** OpenAI API with GPT-6 Luna (`gpt-6-luna`) is selected as
  the initial provider/model for a separately scoped integration. This
  selection accepts OpenAI's documented default abuse-monitoring retention of
  up to 30 days in exchange for Luna's fit and pricing characteristics.
- **Data transmission:** Approved only within the minimized workflow payload
  boundaries and safeguards in this record.
- **User disclosure:** Required, with onboarding/first-use disclosure
  preferred and contextual indication when content is transmitted.
- **Monthly API budget:** The approved application and benchmark budget is a
  $5 monthly maximum-target; this is not an absolute guaranteed ceiling. The
  owner reports only an organization-level $5 budget with no reset is
  configured; there is no separate $5 monthly hard limit on the dedicated
  project. OpenAI's documented organization limit spans projects, while actual
  organization spend and available headroom are unverified. The owner reports
  $1/$4 alerts configured and accepts the risk of slight overspending due to
  enforcement lag. Account settings are owner-attested, not independently
  inspected.
- **Synthetic benchmark:** Approved with the per-workflow minimum gates,
  blind-scoring method, synthetic-only restriction, and zero-tolerance
  failures stated above. Benchmark usage is included in the approved $5
  monthly maximum-target from merged PR #68, with no separate allowance or
  limit increase. The reported organization-level budget with no reset is not
  evidence of that monthly project cap or available headroom. Verify applicable
  limit scope, shared organization usage, and available budget, and obtain
  separate explicit owner authorization before a benchmark run.

These decisions do not authorize credential provisioning, paid activation,
deployment, or transmission of user content. Provider configuration and
current terms/controls must be verified, the disclosure must be implemented,
the benchmark must pass before live processing of user content. Do not run
the benchmark until the applicable spend limit, shared usage, and available
budget are verified. The existing fail-closed
runtime behavior remains in place until then.



## Verification status — 2026-11-17

The owner supplied current official OpenAI documentation links and findings on
2026-11-17. This session could not independently retrieve those pages because
DNS resolution failed, so the public findings below are attributed to the
owner's research, not presented as independently re-verified here. No
credentials, account UI, paid request, or user content were used. See also
documentation PR #72 for the updated decision record and outstanding owner
blockers.

| Question | Current public documentation finding and source | Account-specific status on 2026-11-17 |
|---|---|---|
| Spend limits | Project limits apply to traffic billed to the project; organization limits apply across projects. Requests fail with HTTP 429 after tracked spending reaches the threshold, but enforcement can lag and allow slight overspending. Alerts are notifications, not enforcement; project owners receive project alerts. [Spend limits](https://developers.openai.com/api/docs/guides/spend-limits) | The owner corrected the limit scope: only an organization-level $5 budget with no reset is configured; there is no separate $5 monthly project limit. Other organization projects can share that budget, but current organization spend/headroom is unverified. The owner accepts the residual overspend risk. Alert-specific delivery remains unverified. The $5 target is not a guaranteed ceiling. |
| Selected model, endpoint, and Structured Outputs | GPT-6 Luna documents support for Responses and Structured Outputs. [Model](https://developers.openai.com/api/docs/models/gpt-6-luna), [Responses API create](https://developers.openai.com/api/reference/resources/responses/methods/create), [Structured Outputs](https://developers.openai.com/api/docs/guides/structured-outputs) | The owner reports all models, including GPT-6 Luna, enabled in Model Usage. Public support and fake-HTTP tests do not independently establish account availability. |
| Terms and data controls | API data is not used for training by default unless opted in; default abuse-monitoring retention is up to 30 days. Stored Responses application state is normally retained for 30 days; `store: false` avoids normal application-state retention but not abuse-monitoring retention. [Data controls](https://developers.openai.com/api/docs/guides/your-data), [Responses API create](https://developers.openai.com/api/reference/resources/responses/methods/create) | These public defaults do not verify account-specific eligibility or settings. |
| Region | Data residency is configured at the project level. [Data residency](https://developers.openai.com/api/docs/guides/data-residency) | The owner confirms the project geography is Global. This is owner-reported; do not infer project geography from location. |
| Credits and alerts | Public spend-limit behavior does not establish prepaid credit balance or alert delivery for this account. [Spend limits](https://developers.openai.com/api/docs/guides/spend-limits) | The owner reports $5 in remaining prepaid credits and both alerts configured for the expected owner email. Alert-specific delivery is unverified, although that address has received other OpenAI account email. |

For independent review, consult the linked official pages and obtain dated,
sanitized account evidence from the owner. No API key was requested, retrieved,
or used. Credential provisioning and paid benchmark execution are not
authorized. Benchmark usage shares the existing $5 monthly budget, with no
additional allowance or limit increase (merged PR #68), and requires separate
explicit owner authorization.

The reported organization-level budget is not evidence of the approved $5
monthly project cap. Do not run the benchmark until the owner verifies the
applicable limit scope, period, shared organization usage, and available
budget. The $5 prepaid credit balance does not establish spend-limit headroom.

Do not enable a provider or transmit user content based on the historical
public snapshot, model selection, configuration flags, or request counters.
`ProviderControlsVerified` remains an operator assertion, not evidence that
provider controls are available or enforced.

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
