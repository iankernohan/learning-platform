# Controlled Provider Activation Readiness Checklist — OpenAI GPT-6 Luna

**Document status:** **NOT ACTIVATED (NO-GO UNTIL EXPLICIT OWNER SIGN-OFF)**  
**Target model/provider:** OpenAI Commercial API — `gpt-6-luna` via `POST https://api.openai.com/v1/responses` (configurable per workflow via environment variables, defaulting to `OpenAI` / `gpt-6-luna`)  
**Related issue:** [#67](https://github.com/iankernohan/learning-platform/issues/67)  
**Baseline commit reviewed:** `main` at `2a696d4` (after merged PRs [#114](https://github.com/iankernohan/learning-platform/pull/114), [#115](https://github.com/iankernohan/learning-platform/pull/115), and [#116](https://github.com/iankernohan/learning-platform/pull/116); CI run [46282674283](https://github.com/iankernohan/learning-platform/actions/runs/46282674283) passed)

> **Scope & Authorization Boundary:**  
> This document is an evidence-backed operational readiness checklist and go/no-go record. It does **not** activate any AI provider, provision API credentials, deploy the application, apply database migrations to production, or authorize processing real user learning content. Secure credential provisioning, real-content processing, deployment, and production activation each require separate, explicit owner decisions.

---

## 1. Executive Summary & Current Status

- **Runtime activation state:** **Disabled and fail-closed by default.** All three AI-backed workflows (`KnowledgeProcessing`, `RetrievalItemGeneration`, `ReviewEvaluation`) resolve to `UnavailableKnowledgeProcessor`, `UnavailableRetrievalItemGenerator`, and `UnavailableAnswerEvaluator` in `src/PersonalLearning.Api/Program.cs`, returning HTTP `503` without outbound network calls.
- **Application & safeguard engineering:** Implemented and verified against merged code and deterministic fake-backed unit/integration tests (#62 / PR #69, #63 / PR #70, #65 / PR #71, #110 / PR #115, #111 / PR #116).
- **Synthetic benchmarking & owner waiver:** The immutable v1 release gate failed (`PR #73`), and three v2 synthetic screens (`PR #86`, `PR #90`, `PR #109`) did not establish release-gate passage. On **2026-11-28**, the owner explicitly waived further live Luna release-gate benchmarking (`#66` and `#112` closed as `not planned`; recorded in `PR #113` and `PR #114`) and directed moving forward with `gpt-6-luna` while preserving switchability.
- **External / operational blockers remaining before go-live:**
  1. **Owner OpenAI verification & risk sign-off (`O1`–`O3`, `O4` policy/bounds, `O6`) — Completed by owner on `2026-11-29`:** The owner confirmed verification of current OpenAI API terms, retention/residency controls, `gpt-6-luna` Responses API + Structured Outputs availability, target OpenAI project settings, user disclosure accuracy (`CurrentDisclosureVersion = "1"`), baseline per-workflow operational bounds, and acceptance of Section 4 residual risks. (Owner-attested; agents do not inspect external accounts or enforce budgets.)
  2. **Hosting, Supabase setup & credential provisioning (`O4` secret entry, `O5`) — Pending:** On `2026-11-29`, the owner selected the baseline hosting topology (**Render** containerized API + **GitHub Pages** static frontend + **Supabase** PostgreSQL & Auth). Remaining prerequisites: completing Milestone 11 (`#119`–`#121`, including CORS/API base URL and the Render API `Dockerfile`), creating the Supabase project and Render service, provisioning secrets in Render, reviewing/applying EF Core migrations and Supabase RLS lockdown, and verifying reverse-proxy log hygiene.
  3. **Separate go-live authorizations — Pending:** Production deployment/migrations, server-side secret provisioning, Stage 2 controlled AI activation (`Enabled=true`), and real user-content processing remain `NOT AUTHORIZED` until the hosting and Milestone 11 prerequisites are ready.

---

## 2. Safeguard and Control Inventory

The table below inventories every technical, security, privacy, and configuration gate required before controlled activation, distinguishing **Verified in Merged Code/CI** from **Owner-Attested / Verified by Owner** and **Blocked / Pending Execution**.

| # | Gate / Control | Current Implementation & Evidence | Verifier | Acceptance Evidence Required for Go-Live | Status |
| --- | --- | --- | --- | --- | --- |
| **G1** | **Consent, disclosure, and withdrawal (#62)** | `ProviderConsentService` (`CurrentDisclosureVersion = "1"`), `ProviderConsentEndpoints` (`GET`/`POST`/`DELETE /api/v1/provider-consent`), `AddProviderConsent` migration (`provider_consents` table), HTTP `428` when consent missing/withdrawn before any AI call (`KnowledgeProcessingService`, `RetrievalItemGenerationService`, `ReviewSessionService`), frontend `ProviderConsentSettings` and `ProviderTransmissionNotice` on all 3 workflow views. Verified by `ProviderConsentServiceTests`, `KnowledgeApiTests`, `ReviewSessionsApiTests`, `ProviderConsentSettings.test.tsx`. | Engineering / CI (implemented); Owner (disclosure accuracy confirmed `2026-11-29`) | Passing CI consent tests; owner confirmed on `2026-11-29` that disclosure text in `ProviderConsentSettings.tsx` and `ProviderTransmissionNotice.tsx` matches current OpenAI model, payload boundaries, and retention terms (`CurrentDisclosureVersion` remains `"1"`). | **Verified in Code/CI & Owner-Confirmed (`2026-11-29`)** |
| **G2** | **Authentication & owner-scoped backend checks** | All `/api/v1/*` endpoints require authenticated bearer JWT (`FallbackPolicy` in `Program.cs`); asymmetric JWKS/OIDC discovery when `Authentication:SigningKey` is unset; strict single non-empty `sub` claim validation; all queries/mutations filter by `ICurrentUser.Subject` and return `404` on cross-user resource IDs. Verified by `AuthenticationTests`, `LearningSourcesApiTests`, `KnowledgeApiTests`, `ReviewSessionsApiTests`, `DashboardApiTests`. | Engineering / CI | Passing `AuthenticationTests` (including asymmetric JWKS discovery) and cross-user `404` integration tests; production Supabase Auth configured for asymmetric signing keys (`Authentication__SigningKey` unset). | **Verified in Code/CI** (prod auth config pending deployment) |
| **G3** | **Minimized workflow payloads** | **Extraction** (`KnowledgeExtractionWorkflowSpec.CreateUserContent`): sends only `untrusted_source_text` (`OriginalContent`); omits `sourceId`, `Subject`, `Topic`, `userId`. **Retrieval** (`RetrievalGenerationWorkflowSpec.CreateProjection`): projects only accepted concepts/connections with ephemeral per-request `c-<guid>` / `r-<guid>` aliases; omits `OriginalContent` and DB/account IDs. **Evaluation** (`AnswerEvaluationWorkflowSpec.ProjectInput`): sends current question, reference answer, rubric, approved evidence, active answer, `allow_follow_up`, and optional `follow_up_context`; omits account/session/history IDs. Verified by `OpenAi*Tests`. | Engineering / CI | Passing unit tests asserting payload field counts and absence of IDs/metadata/full source (where omitted). | **Verified in Code/CI** |
| **G4** | **Strict local validation & grounding** | Model output is treated as untrusted data. `KnowledgeExtractionValidator` (v1.0) requires exact verbatim `OriginalContent` substring evidence and valid concept/relationship endpoints. `RetrievalItemGenerationValidator` (v1.4) validates alias mapping, exercise type vs `applicationEvidence`/relationship provenance, and constructs prompts/answers/rubrics locally. `AnswerEvaluationValidator` (v1.2) enforces exact grounding of `evidenceUsed`, `feedback`, finding descriptions/evidence, `learnerAnswerQuote`, and `followUpEvidence` (`FollowUpPurposeful` consistency). Deterministic formatters (`AnswerEvaluationFeedbackFormatter`, `AnswerEvaluationFollowUpFormatter`) render user-visible prose/follow-ups. | Engineering / CI | Passing validator and formatter unit tests; zero bypass paths in `KnowledgeProcessingService`, `RetrievalItemGenerationService`, `ReviewSessionService`. | **Verified in Code/CI** |
| **G5** | **Source preservation & append-only history** | `LearningSource.OriginalContent` is never modified by AI processing or reprocessing (`KnowledgeRepository.SaveExtractionAsync` updates status/lease fields only). `KnowledgeReviewEvent` and `ReviewLog` are append-only (`ReviewSessionService.ConfirmRatingAsync` requires explicit user rating confirmation). `AddProviderConsent` migration is additive. | Engineering / CI | Passing persistence/lifecycle integration tests (`LearningDbContextTests`, `KnowledgeApiTests`, `ReviewSessionsApiTests`); reviewed migration SQL against target DB before deployment. | **Verified in Code/CI** (prod migration unapplied) |
| **G6** | **Fail-closed defaults & startup guardrails** | All 3 workflows default to `Enabled=false` and register `Unavailable*` implementations (HTTP `503`). Startup (`Program.cs` + `OpenAi*Options.Validate`) throws `InvalidOperationException` if enabled with missing `ApiKey`, `DataTransmissionApproved != true`, `ProviderControlsVerified != true`, unsupported `Provider`, invalid `Model`, or out-of-range limits. Verified by `AiProviderConfigurationTests` and `OpenAi*Tests`. | Engineering / CI | Passing `AiProviderConfigurationTests` confirming `Unavailable*` default wiring and `InvalidOperationException` on incomplete/invalid activation settings. | **Verified in Code/CI** |
| **G7** | **Sanitized logs & telemetry** | Application code contains no logging of raw source notes, user answers, prompts, provider responses, or API keys (`rg` over `src/` confirms no `ILogger` calls leaking payloads; exception classes throw fixed sanitized messages/codes; `OpenAiKnowledgeProcessor` converts `IOException` and non-success HTTP status codes without reading error bodies). `OpenAiResponseMetadataReader` bounds-checks model snapshot string format and token counts. `BenchmarkValidationDiagnostics` uses closed-enum subcodes. | Engineering / CI | Passing `OpenAi*Tests` asserting `ApiKey`, source text, answers, and raw response strings are absent from exception messages; production host/HTTP access logging reviewed not to capture request/response bodies. | **Verified in Code/CI** (prod reverse-proxy log hygiene pending deployment) |
| **G8** | **Secure server-side credential handling** | `ApiKey` is read exclusively server-side from `<Workflow>__OpenAI__ApiKey` configuration; `web/.env.example` contains only `VITE_SUPABASE_URL`, `VITE_SUPABASE_ANON_KEY`, `API_PROXY_TARGET`; `.env` is gitignored; `.env.example` contains variable names only. | Owner / Operator (provisioning); Engineering (code boundary) | Owner provisions OpenAI API key exclusively in Render secret environment variables (or protected server environment); never committed to Git, frontend env, logs, or shell history. | **Blocked / Pending Render Provisioning** (code boundary verified) |
| **G9** | **Configurable provider/model settings (#110)** | `<Workflow>__Provider` (defaults to `OpenAI`, case-insensitive; non-`OpenAI` fails closed when enabled) and `<Workflow>__OpenAI__Model` / `<Workflow>__Model` (defaults to `gpt-6-luna`; validated by `AiModelIdentifier`: 1–100 chars, ASCII alphanumeric + `.`, `_`, `-`). Documented in `.env.example` and `README.md`. Verified by `AiProviderConfigurationTests` (PR #115). | Engineering / CI | Passing `AiProviderConfigurationTests` and startup check against configured values. | **Verified in Code/CI** |
| **G10** | **Hardened Luna prompts & follow-up contract (#111)** | Fixed `allow_follow_up` contradiction (`AnswerEvaluationWorkflowSpec.ProjectInput` & `OpenAiAnswerEvaluator.EvaluateAsync` align `allow_follow_up: false` when `allowFollowUp == false` or `follow_up_context != null`); promoted versioned prompts `knowledge-extraction-v2`, `retrieval-generation-v2`, `answer-evaluation-v4`; added `BenchmarkValidationDiagnostics` closed-enum subcodes without altering embedded validators or pinned hashes. Verified on fake HTTP tests (PR #116). | Engineering / CI | Passing `OpenAi*Tests`, `ReviewSessionServiceTests`, `BenchmarkValidationDiagnosticsTests`. **Note:** Hardened prompts were verified on fake fixtures only and have **not** been re-benchmarked live due to the 2026-11-28 waiver. | **Verified in Code/CI** (live efficacy unmeasured; benchmark waived) |
| **G11** | **Bounded retries, timeouts, and request/token limits** | Enforced per-workflow in `OpenAi*Options.Validate`: `MaxInputBytes` `1..131,072`, `MaxOutputTokens` `1..8,192`, `MaxRequestBytes` `1..262,144`, `MaxResponseBytes` `1..262,144`, `MaxRequestsPerProcess` `1..10,000`, `MaxRetries` `0..2` (transient only: `HttpRequestException`, HTTP `408`, `429`, `>= 500`; `200 ms` delay), `RequestTimeoutSeconds` `1..60`. `HttpClient.Timeout = InfiniteTimeSpan` with linked `CancellationTokenSource` deadline per call. | Engineering / CI (code bounds); Owner (baseline limits confirmed `2026-11-29`) | Passing `OpenAi*Tests` for input/request/response/budget/retry/timeout limits; owner confirmed `README.md` baseline values (`MaxInputBytes=32768`, `MaxOutputTokens=4096`, `MaxRequestBytes=131072`, `MaxResponseBytes=131072`, `MaxRequestsPerProcess=100`, `MaxRetries=1`, `RequestTimeoutSeconds=30`) on `2026-11-29` for entry on Render at activation. Note: `MaxRequestsPerProcess` resets on process restart and is **not** a spend cap. | **Verified in Code/CI; Baseline Bounds Confirmed (`2026-11-29`)** (Render env entry pending) |
| **G12** | **Model, endpoint, terms, retention & region verification** | Code targets fixed `https://api.openai.com/v1/responses`, `store: false`, `strict: true` JSON Schema, no tools/file storage. Prior `2026-11-16`/`17` findings are recorded in `spec/ai-provider-data-handling-decision.md`. On `2026-11-29`, the owner confirmed re-verification of current OpenAI API terms, data-retention/residency controls, `gpt-6-luna` Responses API + Structured Outputs support, and target OpenAI project enablement. | Owner / Operator | Owner confirmed `O1` and `O2` on `2026-11-29` (owner-attested; not independently inspected by agents). | **Owner-Verified (`2026-11-29`)** |
| **G13** | **Owner-managed spend safeguards & alerts** | **Owner-managed** (`AGENTS.md`, `ROADMAP.md`; not an agent prerequisite). Historical `2026-11-17` account notes remain preserved in `spec/ai-provider-data-handling-decision.md`. On `2026-11-29`, the owner confirmed target OpenAI project controls and alerts (`O2`) are verified to their satisfaction. | Owner (sole responsibility; not an agent prerequisite) | Owner confirmed `O2` on `2026-11-29`. | **Owner-Managed & Confirmed (`2026-11-29`)** |
| **G14** | **Live synthetic benchmark release gate** | Immutable v1 release gate failed (`PR #73`). Three v2 screens (`PR #86`, `PR #90`, `PR #109`) did not replace the failed gate. **Waived on 2026-11-28 by owner** (`#66` and `#112` closed `not planned`; `PR #113`, `PR #114`); residual risks explicitly accepted on `2026-11-29` (`O6`). | Owner (waiver & risk acceptance recorded) | Owner benchmark waiver (`2026-11-28`) and residual-risk acceptance (`2026-11-29`, `O6`) recorded. | **Waived & Residual Risks Accepted (`2026-11-29`)** |

---

## 3. Immutable Historical Benchmark Record & Owner Waiver

This checklist preserves the full historical synthetic benchmark record without retroactive re-scoring or overstating readiness:

1. **Immutable v1 Release Gate — FAILED ([PR #73](https://github.com/iankernohan/learning-platform/pull/73), 2026-11-18 UTC):**
   - **Scores:** Extraction **`0/10`** (required `9/10`), Retrieval **`0/10`** (required `8/10`), Answer Evaluation **`8/20`** (required `18/20`).
   - **Zero-tolerance failures:** All 10 extraction cases failed with `UnsupportedEvidenceAsFact`; 10 answer-evaluation cases had `ApplicationValidationFailure` (8 also with `UnsupportedEvidenceAsFact`); all 10 retrieval cases missed the fixed rubric.
   - **Audit status:** Immutable baseline; not revised by subsequent v2 runs (`spec/provider-benchmark.md`).

2. **First v2 Synthetic Screen — Non-Gate ([PR #86](https://github.com/iankernohan/learning-platform/pull/86), 2026-11-18 UTC):**
   - **Scores:** Extraction **`0/5`**, Retrieval **`1/6`** (`case-v2-retrieval-06` hit `ApplicationContractFailure`), Answer Evaluation **`4/6`**, across `17/17` single-attempt calls (`0` provider failures, `0` retries).
   - **Owner-confirmed aggregate usage across both 2026-11-18 runs:** `46,710` tokens (`22,601` input, `24,109` output) and `$0.016` spend.

3. **Three-Arm Luna v2 Synthetic Screen — Non-Gate ([PR #90](https://github.com/iankernohan/learning-platform/pull/90), 2026-11-22 UTC):**
   - **Scores (`baseline` / `luna-instructions-v1` / `luna-minimal-context-v1`):** Extraction `0/5`, `1/5`, `0/5`; Retrieval `2/6`, `3/6`, `3/6`; Answer Evaluation `3/6`, `4/6`, `5/6` (`17/17` attempts per arm, `0` retries/provider failures; returned alias-only `gpt-6-luna`, no dated snapshot).

4. **Matched Luna–Haiku v2 Comparison — INCONCLUSIVE ([PR #109](https://github.com/iankernohan/learning-platform/pull/109), 2026-11-28 UTC):**
   - **Schedule:** `18/18` runs, `306/306` logical calls (`153` per provider across `R=3` repeats × `3` arms), `0` retries, `0` provider/timeout/refusal/decode failures, verified LF-normalized v2 hashes (`spec/luna-haiku-comparison-v1-results-2026-11-28.md`).
   - **Luna (`gpt-6-luna`) aggregate passes across `baseline` / `luna-instructions-v1` / `luna-minimal-context-v1`:** Extraction `0/15`, `0/15`, `0/15`; Retrieval `7/18`, `10/18`, `10/18`; Answer Evaluation `11/18`, `10/18`, `11/18`.
   - **Key Luna contract/grounding failure modes observed:**
     - `0/45` `UnsupportedFactualContent` (hallucinations) across extraction calls, but **`5/45` `InvalidEvidence`** (all in instruction arms due to non-verbatim quotes).
     - **`2/54` `ApplicationContractFailure`** in baseline retrieval (`0/36` in instruction arms).
     - **`7/54` (`13.0%`) `ContractValidationFailure`** in answer evaluation (`AnswerEvaluationValidator` rejections; specific violated sub-rules were not decomposed prior to PR #116).
   - **Result:** Inconclusive across all 3 arms (`Haiku − Luna`); Haiku also hit `8/54` (`14.8%`) evaluation `ContractValidationFailure` and ~`1.91×` higher estimated token cost, yielding no justified switch away from `gpt-6-luna`.

5. **Owner Benchmark Waiver (2026-11-28, [PR #113](https://github.com/iankernohan/learning-platform/pull/113) & [PR #114](https://github.com/iankernohan/learning-platform/pull/114)):**
   - Issues [#66](https://github.com/iankernohan/learning-platform/issues/66) and [#112](https://github.com/iankernohan/learning-platform/issues/112) were closed as `not planned`.
   - The owner explicitly waived further live Luna release-gate benchmark runs and selected `gpt-6-luna` as the default configurable model while retaining the ability to switch models/providers later (`#110` / PR #115) and hardening runtime prompts/contracts on fake fixtures (`#111` / PR #116).

---

## 4. Residual Operational Risks & Mitigations

Because the v1 release gate failed and further live Luna benchmarking was waived, activating `gpt-6-luna` carries explicit residual operational risks that the owner must accept or mitigate:

| Risk | Severity | Mechanism & Evidence | Mitigation & Monitoring |
| --- | --- | --- | --- |
| **R1. Strict local validator rejections causing user-visible `422` / `502` failures** | **High** | Strict validators (`KnowledgeExtractionValidator`, `RetrievalItemGenerationValidator`, `AnswerEvaluationValidator`) fail closed before persistence. In PR #109, Luna exhibited `13.0%` (`7/54`) answer-evaluation contract rejections, `5/45` extraction `InvalidEvidence` failures in instruction arms, and `2/54` baseline retrieval rejections. While #111 (PR #116) fixed the `allow_follow_up` mismatch and hardened prompts (`knowledge-extraction-v2`, `retrieval-generation-v2`, `answer-evaluation-v4`), those changes were tested only against fake HTTP responses (`OpenAi*Tests`), not live `gpt-6-luna`. | Keep validators fail-closed (never weaken grounding checks). Preserve original sources and review sessions cleanly on failure (`502`/`422` leaves `LearningSource` and `ReviewSession` intact for safe retry; extraction processing leases expire after 5 minutes). Monitor HTTP `422`/`502` rates and sanitized `ProcessingErrorCode` counts (`invalid_extraction`, etc.); if rejection rates are unacceptable in owner-only use, switch `<Workflow>__OpenAI__Model` or disable the affected workflow. |
| **R2. Undated model alias drift (`gpt-6-luna`)** | **Medium** | In PR #90 and PR #109, OpenAI returned undated `gpt-6-luna` (`undated_identifier_only`) rather than a pinned dated snapshot. Provider-side updates behind the alias can alter schema adherence or latency without repository changes. | `OpenAiResponseMetadataReader` captures returned snapshot strings when present. Pin a dated snapshot via `<Workflow>__OpenAI__Model` if OpenAI publishes one and if desired, or monitor `422`/`502` failure spikes after provider updates. |
| **R3. Up-to-30-day abuse-monitoring retention & Global data residency** | **Medium** | Adapters pass `store: false`, which avoids normal 30-day Responses API application-state storage per `2026-11-16` docs, but OpenAI default abuse-monitoring retention of up to 30 days still applies and project residency was owner-attested as `Global`. | Enforce `ProviderConsentService` disclosure explaining the up-to-30-day retention and warning users not to submit sensitive/confidential/third-party content; keep `ProviderTransmissionNotice` visible on all 3 workflows; allow instant consent withdrawal (`DELETE /api/v1/provider-consent`). Re-verify retention/ZDR terms before onboarding additional users or sensitive notes. |
| **R4. Unverified current OpenAI account controls, alert delivery & org-limit headroom** | **Medium** | Prior `2026-11-17` account details were owner-attested only, `$1`/`$4` alert email delivery was unverified, and the only configured limit was an organization-level `$5` limit with no reset (not a project monthly cap), subject to enforcement lag. Subsequent benchmark runs consumed part of that balance. | Owner verifies project limits, remaining balance/headroom, alert delivery, Model Usage enablement, and data residency directly in the OpenAI console before setting `ProviderControlsVerified=true`. |
| **R5. In-memory process request counter (`MaxRequestsPerProcess`) is not a billing cap** | **Low–Medium** | `_requestsStarted` in each `OpenAi*` singleton resets on process restart or redeployment, and timed-out/cancelled requests may still be processed and billed by OpenAI (`CancellationToken` cannot cancel remote execution after transmission). | Rely on OpenAI-side project/organization hard limits and billing alerts for spend control; set conservative `MaxRetries` (`0` or `1`), `RequestTimeoutSeconds` (`20`–`30`), and `MaxOutputTokens` (`2048`–`4096`) per workflow. |
| **R6. Model-quality / rubric-disagreement risk without live benchmark passage** | **Medium** | Even when schema-valid, Luna can miss concepts, produce suboptimal exercise selections, or disagree with strict rubric nuances (e.g., `RubricDisagreement` in `15/54` v2 evaluation calls in PR #109). | Keep AI outputs advisory: concepts with low confidence, flags, or non-verbatim definitions enter `NeedsReview`; retrieval items can be edited or deactivated (`PATCH`/`POST /deactivate`); and the user explicitly confirms or overrides every FSRS rating (`Again`/`Hard`/`Good`/`Easy`). |

---

## 5. Rollback & Immediate Disable Procedure

Any single workflow or all three workflows can be disabled immediately without database migrations or data loss:

1. **Immediate server-side disable (recommended first action):**
   - Set on the API server environment and restart the API process:
     ```text
     KnowledgeProcessing__OpenAI__Enabled=false
     KnowledgeProcessing__OpenAI__DataTransmissionApproved=false
     KnowledgeProcessing__OpenAI__ProviderControlsVerified=false
     RetrievalItemGeneration__OpenAI__Enabled=false
     RetrievalItemGeneration__OpenAI__DataTransmissionApproved=false
     RetrievalItemGeneration__OpenAI__ProviderControlsVerified=false
     ReviewEvaluation__OpenAI__Enabled=false
     ReviewEvaluation__OpenAI__DataTransmissionApproved=false
     ReviewEvaluation__OpenAI__ProviderControlsVerified=false
     ```
   - Alternatively, remove or unset `<Workflow>__OpenAI__ApiKey` while setting `Enabled=false` (leaving `Enabled=true` without an API key intentionally fails startup with `InvalidOperationException` rather than silently succeeding).
   - **Verified runtime effect:** `Program.cs` registers `UnavailableKnowledgeProcessor`, `UnavailableRetrievalItemGenerator`, and `UnavailableAnswerEvaluator`; endpoints return HTTP `503` without making external calls; all captured sources, approved knowledge, retrieval items, FSRS states, and review history remain intact and readable.

2. **Credential revocation (if compromise or unintended traffic is suspected):**
   - Revoke/delete the server API key in the OpenAI project dashboard and remove it from the hosting platform secret manager.

3. **User-level immediate stop (no server restart required):**
   - Call `DELETE /api/v1/provider-consent` (or click **Withdraw AI consent** in `ProviderConsentSettings`). All subsequent workflow requests for that user fail closed with HTTP `428` before reaching any provider adapter.

4. **Application / database rollback guidance:**
   - Per `README.md` (`## Migration safety`), roll back application binaries/config while leaving additive migrations (including `AddProviderConsent`) intact. Do **not** run `AddProviderConsent` down migration without first exporting `provider_consents`, as dropping the table deletes user consent and withdrawal timestamps.

---

## 6. Owner Go/No-Go Decision Gate

**Current Gate Result:** **NO-GO (NOT ACTIVATED)** — OpenAI checklist items (`O1`–`O3`, `O4` policy/bounds, `O6`) and target hosting direction were confirmed by the owner on `2026-11-29`; awaiting hosting/Supabase setup, Milestone 11 completion (`#119`–`#121`), Render secret entry (`O4`), deployment/migration execution (`O5`), and the separate explicit owner go-live authorizations below.

### Pre-Activation Owner Verification Checklist

Before authorizing activation in any non-test environment:

- [x] **O1. Terms, retention & endpoint re-check:** Owner has re-checked current OpenAI API terms, data controls (`store: false` + up-to-30-day abuse-monitoring retention), and `POST /v1/responses` + Structured Outputs support for `gpt-6-luna`. *(Confirmed by owner on `2026-11-29`.)*
- [x] **O2. Target OpenAI project controls:** Owner has inspected the target OpenAI project dashboard and verified: (a) `gpt-6-luna` is enabled in Model Usage, (b) project data residency matches disclosure expectations, (c) spending limits/alerts and remaining headroom are acceptable for intended usage, and (d) alert email delivery is verified. *(Confirmed by owner on `2026-11-29`.)*
- [x] **O3. Disclosure currency & versioning:** Owner has confirmed `web/src/ProviderConsentSettings.tsx` and `web/src/ProviderTransmissionNotice.tsx` accurately describe the active model/provider, payload boundaries, and retention terms (`ProviderConsentService.CurrentDisclosureVersion` stays `"1"`). *(Confirmed by owner on `2026-11-29`.)*
- [ ] **O4. Operational bounds & secret provisioning (separate authorization):** Owner has approved the baseline per-workflow operational bounds (`MaxInputBytes=32768`, `MaxOutputTokens=4096`, `MaxRequestBytes=131072`, `MaxResponseBytes=131072`, `MaxRequestsPerProcess=100`, `MaxRetries=1`, `RequestTimeoutSeconds=30`) on `2026-11-29`; provisioning `<Workflow>__OpenAI__ApiKey` in Render's server-side secret environment variables remains pending Render service creation.
- [ ] **O5. Hosting, production migrations & TLS/log hygiene (separate authorization):** Owner confirmed the baseline hosting direction (**Render** containerized Docker API + **GitHub Pages** static frontend + **Supabase** PostgreSQL & Auth) on `2026-11-29`. Pending execution: creating the Supabase project and Render service (after `#119` and `#120` merge), applying EF Core migrations after SQL review against production backup/rollback plan, applying Supabase PostgREST/RLS lockdown, configuring Supabase asymmetric JWT issuer/audience (without `Authentication__SigningKey`), and verifying reverse-proxy/host logs do not record request/response bodies.
- [x] **O6. Residual risk acceptance:** Owner explicitly accepts the residual risks documented in Section 4 (including waived live release-gate benchmarking, validator fail-closed `422`/`502` rejection rates on unbenchmarked `#111` prompts, undated `gpt-6-luna` alias behavior, and up-to-30-day OpenAI abuse-monitoring retention). *(Accepted by owner on `2026-11-29`.)*

### Owner Update — 2026-11-29

- **Hosting direction selected:** Proceed with the proposed baseline hosting topology from `spec/architecture.md` §3 — **Render** (Docker web service for `PersonalLearning.Api`), **GitHub Pages** (static React/Vite frontend), and **Supabase** (PostgreSQL + Auth). Supabase project and Render web service are not yet provisioned; Render deployment awaits `#119` (CORS / `VITE_API_BASE_URL`) and `#120` (API `Dockerfile` & idempotent migration verification).
- **OpenAI pre-activation checks confirmed:** Owner confirmed `O1`, `O2`, `O3`, `O4` (baseline operational bounds policy), and `O6` (residual risk acceptance). No credentials were shared or provisioned, and all AI workflows remain disabled and fail-closed (`Enabled=false`).

### Explicit Decision Record (To Be Completed by Owner Only)

- **Separate Owner Decisions Required (each initially `NOT AUTHORIZED`):**
  1. **Deployment & production migration application:** `NOT AUTHORIZED`
  2. **Secure server-side credential provisioning:** `NOT AUTHORIZED`
  3. **Controlled activation (`Enabled=true`) for owner-only smoke testing:** `NOT AUTHORIZED`
  4. **Real user-content processing:** `NOT AUTHORIZED`

---

## 7. Verification Evidence Snapshot

Verified on branch `docs/issue-67-provider-activation-readiness` (derived from `main` at `2a696d4`) with **zero live LLM calls and zero real user content**:

- **CI baseline on `main` (`2a696d4`):** GitHub Actions CI run [46282674283](https://github.com/iankernohan/learning-platform/actions/runs/46282674283) passed both `backend` (restore, format, build, unit tests, and PostgreSQL 16 integration tests) and `frontend` (`npm ci`, lint, `vitest`, build).
- **Local backend verification executed on this branch (`dotnet format --verify-no-changes --no-restore && dotnet build --no-restore && dotnet test --no-build --no-restore`):**
  - Formatting & build: passed (`0` errors).
  - `PersonalLearning.UnitTests`: **333 passed, 0 failed, 0 skipped** (including `ProviderConsentServiceTests`, `OpenAiKnowledgeProcessorTests`, `OpenAiRetrievalItemGeneratorTests`, `OpenAiAnswerEvaluatorTests`, `KnowledgeExtractionValidatorTests`, `RetrievalItemGenerationValidatorTests`, `AnswerEvaluationValidatorTests`, and `BenchmarkValidationDiagnosticsTests`).
  - `PersonalLearning.IntegrationTests`: **39 passed, 0 failed, 39 skipped** (all non-PostgreSQL tests including `AuthenticationTests` and `AiProviderConfigurationTests` passed; the 39 `[PostgresFact]` database tests skipped because `ConnectionStrings__PersonalLearning` is unset locally and run in CI against PostgreSQL 16).
  - Targeted safeguard/provider filter (`AiProviderConfigurationTests`, `ProviderConsent`, `OpenAi`, validators, diagnostics): `20/20` integration and `133/133` unit tests passed.
- **Frontend verification:** No files under `web/` were modified in this documentation task; `web/node_modules` is not installed locally (`ProviderConsentSettings.test.tsx` and the frontend suite are covered by CI run [46282674283](https://github.com/iankernohan/learning-platform/actions/runs/46282674283) and the PR CI run).
