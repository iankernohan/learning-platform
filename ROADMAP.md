# Product and Engineering Roadmap

This roadmap sequences the approved MVP in `spec/product-specification.md` and
`spec/architecture.md`. It is a delivery plan, not a change to product scope or
architecture. Status is based on merged implementation and observed evidence,
not solely on GitHub milestone or issue state.

## Current state

As of 2026-11-29, `main` (commit `88987c9`, CI run
[46284077628](https://github.com/iankernohan/learning-platform/actions/runs/46284077628)
passed both `backend` and `frontend`) contains the .NET modular monolith, React
frontend, PostgreSQL migrations, and CI. Authentication, source capture,
source-linked knowledge review and retrieval generation, retrieval-item
editing/activation, review sessions, review settings, and a read-only progress
dashboard are available in the browser. The backend preserves sources, validates
extracted knowledge and generated items, persists FSRS state and review history,
selects or resumes owner-scoped daily sessions, and applies per-user workload
and desired-retention preferences.

PRs #42–#45 added the knowledge and retrieval browser flows and gated OpenAI
adapters for extraction, generation, and answer evaluation; PR #47 added
retrieval-item editing and activation; PR #51 added owner-configurable review
preferences; PR #55 added the progress dashboard; and PR #56 added a
deterministic PostgreSQL-backed test of the complete capture-to-review API
path. PR #59 added the constrained A2UI v1.0 review presentation, including
server and client validation, allowlisted rendering/actions, and the ordinary
React fallback. Both CI jobs passed for PR #59 and for `main`
at commit `15bc3b4` in run
[44116004568](https://github.com/iankernohan/learning-platform/actions/runs/44116004568).
The provider decision record was merged in PR #61; its backend and frontend
checks passed. Both CI jobs also passed on the later merge commit `b3d87c7`
in run [44124865442](https://github.com/iankernohan/learning-platform/actions/runs/44124865442).

PRs #69–#72 added and verified consent enforcement, the fake-testable
benchmark runner, provider workflow hardening, and the owner-supplied provider
controls record. PR #73 recorded the first owner-authorized live synthetic
benchmark. Its immutable v1 result failed the release gate: extraction 0/10,
retrieval 0/10, and answer evaluation 8/20. PRs #78–#81 completed the v2 scoring
and diagnostic follow-ups for #74–#77. PR #84 wired the separate v2 scorers
into the runner. An owner-authorized v2 synthetic screening run completed on
2026-11-18: extraction 0/5, retrieval 1/6, and answer evaluation 4/6, in 17
attempts with no retries or provider failures. PR #86 merged on 2026-11-28
(`91e990b`, CI run
[46166647672](https://github.com/iankernohan/learning-platform/actions/runs/46166647672)
passed), adding LF/CRLF/lone-CR line-ending normalization and a portability
regression test for v1 scorer fingerprints (`BenchmarkRunManifestFactory`) and
merging the detailed historical 2026-11-18 v2 screening record (including
owner-confirmed aggregate usage of 46,710 tokens and $0.016 spend across both
2026-11-18 runs).

PR #88 merged the opt-in v2 Luna instruction and reduced-context arms (`79417ef`,
CI run [45082417377](https://github.com/iankernohan/learning-platform/actions/runs/45082417377)
passed), PR #89 recorded owner authorization for a three-arm Luna v2 synthetic
screen and cost-gate removal, and PR #90 (`f791698`, CI run
[45283633989](https://github.com/iankernohan/learning-platform/actions/runs/45283633989)
passed) removed the runner's cost gates and recorded the completed 2026-11-22
three-arm Luna v2 screen: 17/17 cases and 17 attempts per arm with no retries or
provider failures; passes in baseline / instructions / minimal-context order
were extraction 0/5, 1/5, 0/5; retrieval 2/6, 3/6, 3/6; and answer evaluation
3/6, 4/6, 5/6 (returned model alias `gpt-6-luna` only, not a dated snapshot).
Draft PR #85 was closed without merging. Neither v2 screen is a release gate,
and neither revises the failed v1 result or establishes provider readiness.

PR #96 (`dfc9220`, closed #91) froze the Luna–Haiku matched synthetic comparison
protocol in `spec/luna-haiku-comparison-v1.md`. PR #97 (`17a981f`, CI run
[45472935120](https://github.com/iankernohan/learning-platform/actions/runs/45472935120)
passed, closed #92) added the separately versioned synthetic holdout v1
(`spec/provider-benchmark-holdout-v1.md`, `SyntheticProviderBenchmarkHoldoutV1`,
with line-ending-normalized validator/scorer hashing; pending owner review
before any live use). PR #100 (`0946e04`, CI run
[45509064235](https://github.com/iankernohan/learning-platform/actions/runs/45509064235)
passed) added Antigravity custom agent definitions and skills discovery.
PR #102 (`b6b92b4`, CI run
[46168684795](https://github.com/iankernohan/learning-platform/actions/runs/46168684795)
passed) reconciled roadmap and benchmark docs after PR #86 merged. PR #103
(`deabbbe`, CI run
[46171400863](https://github.com/iankernohan/learning-platform/actions/runs/46171400863)
passed) recorded the owner's Option A Anthropic schema-envelope decision
unblocking #93. PR #104 (`5b1779e`, CI run
[46173940228](https://github.com/iankernohan/learning-platform/actions/runs/46173940228)
passed, closed #101) normalized `\r\n` and lone `\r` line endings to `\n` in
`BenchmarkV2RunManifestFactory.ScorerMaterial` while preserving the pinned LF
v2 scorer hashes. PR #105 (`ca62db3`, CI run
[46174818332](https://github.com/iankernohan/learning-platform/actions/runs/46174818332)
passed) reconciled `ROADMAP.md` after PR #104. PR #106 (`7c64792`, CI run
[46177867792](https://github.com/iankernohan/learning-platform/actions/runs/46177867792)
passed, closed #93) added benchmark-only `--provider anthropic`
(`claude-haiku-5-5`) under Option A with fail-closed schema adaptation. PR #107
(`b11dd86`, CI run
[46194792000](https://github.com/iankernohan/learning-platform/actions/runs/46194792000)
passed, closed #94) added additive `telemetry_v2_1=`, `comparison_v1=`, and
optional `estimated_cost_v1=` reporting. PR #108 (`f95066e`, CI run
[46199032808](https://github.com/iankernohan/learning-platform/actions/runs/46199032808)
passed) added `--repeat-index`, fail-closed offline `--mode compare`,
deterministic v2 runner clock tests, and the owner's 2026-11-28 pre-registration.
PR #109 (`6acdc2b`, CI run
[46207154527](https://github.com/iankernohan/learning-platform/actions/runs/46207154527)
passed) merged the completed 2026-11-28 matched Luna–Haiku synthetic comparison
results for #95.

Current Milestone 10 status:

- **Matched Luna–Haiku synthetic comparison (#95 — completed and merged in PR #109):**
  Executed on 2026-11-28 against frozen `main` commit `f95066e` (`23:06:21Z`–
  `23:23:44Z` UTC): 18/18 runs and 306/306 logical v2 calls completed with
  `0` retries, `0` provider/timeout/refusal/decode failures, `0` parity
  mismatches, and verified pinned v2 hashes. Outcome is **inconclusive across
  all three arms** (`Haiku − Luna` extraction passes: `0/15` vs `0/15`
  baseline, `3/15` vs `0/15` instructions, `2/15` vs `0/15` minimal; retrieval:
  `7/18` vs `7/18`, `7/18` vs `10/18`, `9/18` vs `10/18`; evaluation: `10/18`
  vs `11/18`, `11/18` vs `10/18`, `9/18` vs `11/18`; informational estimated
  costs `$0.068201` Haiku vs `$0.035656` Luna). Neither provider cleared
  pre-registered margins, and both exhibited ~13–15% answer-evaluation contract
  validation failures (`8/54` Haiku, `7/54` Luna) alongside `0/90` hallucination
  detections and heavy closed-key penalties (`UnadjudicatedClaim`,
  `ValidButNotKeyedSelection`). See
  `spec/luna-haiku-comparison-v1-results-2026-11-28.md`.
- **Owner post-comparison direction & benchmark waiver (2026-11-28):** Move
  forward with **OpenAI GPT-6 Luna (`gpt-6-luna`)** while **maintaining the
  ability to switch to a different model (or provider) in the future**, and
  **skip further live Luna release-gate benchmark runs** regardless of prior
  synthetic benchmark scores (`#66` and `#112` closed as `not planned`).
  Historical failed v1 (`PR #73`) and inconclusive v2 (`PR #109`) records remain
  preserved intact; strict local application validators remain authoritative and
  fail closed. See `spec/ai-provider-data-handling-decision.md`.
- **Configurable provider/model (#110 — completed and merged in PR #115):**
  `Program.cs`, the three OpenAI workflow adapters, `.env.example`, and
  `README.md` support per-workflow `<Workflow>__Provider` (default `OpenAI`)
  and `<Workflow>__OpenAI__Model` / `<Workflow>__Model` (default `gpt-6-luna`)
  with fail-closed startup validation and `AiProviderConfigurationTests`.
- **Fake-only Luna contract/prompt hardening (#111 — completed and merged in PR #116):**
  Resolved the `allow_follow_up` contradiction in `AnswerEvaluationWorkflowSpec`
  and `OpenAiAnswerEvaluator`, promoted versioned prompts
  (`knowledge-extraction-v2`, `retrieval-generation-v2`,
  `answer-evaluation-v4`), and added closed-enum `BenchmarkValidationDiagnostics`
  without changing embedded validators or pinned hashes.
- **Controlled activation readiness (#67 — completed and merged in PR #117):**
  The evidence-backed go/no-go checklist, safeguard inventory, immutable
  benchmark/waiver history, residual risks, and rollback steps are recorded in
  `spec/provider-activation-readiness.md` (`88987c9`, CI run
  [46284077628](https://github.com/iankernohan/learning-platform/actions/runs/46284077628)
  passed), keeping all providers **not activated** pending separate owner checks
  and approvals.

The full learning lifecycle is **not yet available with the default
configuration**: all three model-backed workflows remain unavailable and
fail closed. The owner manages costs, budgets, billing, and spending limits;
these are not agent prerequisites. Before live user-content processing, complete
the owner verification and explicit approval gates in
`spec/provider-activation-readiness.md` (including current terms and provider
controls, model/endpoint and region, secure credential provisioning, and
deployment). Neither historical screens, the benchmark waiver, nor the
readiness checklist authorizes provider activation, credential provisioning,
deployment, or real user content without separate explicit owner approval. See
`spec/provider-activation-readiness.md`,
`spec/ai-provider-data-handling-decision.md`,
`spec/provider-benchmark.md`, `spec/luna-haiku-comparison-v1.md`,
`spec/luna-haiku-comparison-v1-results-2026-11-28.md`, and
`spec/provider-benchmark-holdout-v1.md`.

The progress dashboard, full-lifecycle integration coverage, and A2UI
presentation are implemented and verified in merged PRs #55, #56, and #59.
GitHub milestones 1–10 are closed after verifying their implementation and
documentation deliverables and passing CI (Milestone 10 completed `#110` in
PR #115, `#111` in PR #116, and `#67` in PR #117; `#66` and `#112` were closed
as `not planned` per the owner's 2026-11-28 waiver). Live provider activation
and production deployment remain blocked pending separate owner approvals.
GitHub Milestone 11 (`Deployment & Operations Hardening`) is open with sequenced
pre-deployment hardening issues `#118`–`#121`; `#118` is marked `factory:ready`.

## Delivery sequence

Numbered rows match existing GitHub milestones; the other rows describe
capabilities or planned work outside those milestones.

| Milestone | Evidence and remaining work | Status |
| --- | --- | --- |
| 1. Repository & Solution Foundation | Solution, frontend, CI, migration workflow, and FSRS evaluation merged. | Implemented |
| 2. Identity & Protected API | Supabase JWT boundary and ownership checks merged. | Implemented |
| 3. Source Capture & Persistence | Owner-scoped original source persistence merged. | Implemented |
| 4. Authenticated Capture Experience | Sign-in, capture, and source listing UI merged. | Implemented |
| 5. Knowledge Extraction & Approval | Validated extraction and review APIs, source-linked browser review, and gated extraction adapter merged (#34, #38, #42, #43). Live provider use remains approval-gated. | Implemented with activation gate |
| 6. Retrieval Item Generation | Validated source-linked generation API/UI, gated adapter, and user editing/activation controls merged (#39, #44, #46/#47). Live provider use remains approval-gated. | Implemented; GitHub milestone closed |
| 7. FSRS Scheduling & Review Selection | FSRS adapter, persisted state, deterministic owner-scoped selection, and per-user workload/desired-retention preferences merged (#29, #32, #49/#51). | Implemented; GitHub milestone closed |
| 8. Review Sessions & Answer Evaluation | Session selection/resumption, fake-backed evaluation, confirmed ratings, review history, and review UI merged (#31, #36). Gated answer-evaluation adapter merged in #45; live use remains approval-gated. | Implemented; GitHub milestone closed |
| Progress & Review History | Owner-scoped summary, weekly evaluation accuracy, missed concepts, and progress view merged in #52/#55; complete API lifecycle coverage merged in #53/#56. | Implemented |
| 9. A2UI v1.0 Presentation | Constrained, versioned review presentation with allowlisted components/actions and ordinary React fallback merged in #59. | Implemented; GitHub milestone closed |
| 10. Benchmarked, Controlled AI Provider Readiness | Consent, adapter safeguards, v1/v2 benchmark tooling and records (#73, #86, #90, #109), holdout v1 (#97), Haiku comparison (#93–#95), configurable provider/model (#110 / PR #115), fake-only Luna contract/prompt hardening (#111 / PR #116), and controlled activation readiness checklist (#67 / PR #117, `spec/provider-activation-readiness.md`) completed and verified. Owner chose on 2026-11-28 to proceed with `gpt-6-luna` while preserving switchability and to waive further live Luna release-gate benchmarking (#66 and #112 closed as `not planned`; historical failed v1 / inconclusive v2 records preserved). Remaining: owner external verification and explicit go/no-go sign-off. | Deliverables verified; GitHub milestone closed; provider not activated |
| 11. Deployment & Operations Hardening | Pre-deployment engineering and operational runbooks without deploying or provisioning secrets: `#118` (API dev/prod config, `ProblemDetails`, `ForwardedHeaders`/HSTS, production `SigningKey` guardrail, `/health/ready`, sanitized logging), `#119` (OpenAPI, fail-closed CORS, optional `VITE_API_BASE_URL`), `#120` (non-root API `Dockerfile`, CI idempotent migration-script verification, Supabase RLS compatibility), and `#121` ([spec/deployment-and-operations.md](spec/deployment-and-operations.md) blueprint, rollback runbook, and owner approval gates). Actual hosting commitment, secret provisioning, production migration execution, and deployment remain separately owner-gated. | `#118`–`#120` merged; `#121` prepared; production deployment remains owner-gated |

## Next work and dependencies

1. **Milestone 11 — Deployment & Operations Hardening (unblocked engineering/docs preparation; no production deployment or secrets):**
   - **#118 (`factory:ready`, P1):** Harden API production configuration, error handling, readiness health check, and sanitized operational logging. (Merged)
   - **#119 (P1, depends on #118):** Add OpenAPI documentation and configurable CORS / API base URL for static frontend hosting. (Merged)
   - **#120 (P1, depends on #118, #119):** Add reproducible API container build and CI verification of idempotent migration scripts (plus Supabase RLS defense-in-depth guidance). (Merged)
   - **#121 (P1, depends on #118–#120):** Document deployment architecture, hosting verification, and production release/rollback runbook ([spec/deployment-and-operations.md](spec/deployment-and-operations.md)).
2. **Owner approval gates (parallel external verification & separate authorizations required before deployment or live AI use):**
   - **Provider go/no-go verification (`spec/provider-activation-readiness.md`, O1–O6):** Complete the owner-only external checks (current OpenAI terms/controls/region, project Model Usage and spend-limit/alert verification, disclosure currency, and explicit residual-risk acceptance) before separate decisions on credential provisioning, controlled activation, and real user content.
   - **Production deployment & migrations:** Separately review and approve hosting selection, production secret provisioning, production database migration execution, and initial fail-closed deployment after Milestone 11 hardening is complete.

The Orchestrator should re-evaluate the backlog after implementation,
verification, or other approved work changes these blockers; do not mark a
blocked item ready.

## Technical and safety boundaries

- Keep the modular monolith and the approved .NET, React/Vite/TypeScript/MUI,
  Supabase Auth/PostgreSQL, and EF Core direction. API ownership checks remain
  authoritative.
- `Fsrs.Sharp` 2.0.0 is used behind `ISchedulingEngine` with application-owned
  persisted state; see `spec/fsrs-library-evaluation.md` and `README.md`.
  Do not implement FSRS equations locally.
- Preserve original sources and append-only history. Migrations are
  source-controlled; review and test them against a disposable database.
  Production changes and destructive data changes require approval.
- CI runs backend restore, format, build, and tests with disposable PostgreSQL,
  plus frontend lint, tests, and build. Use fakes and deterministic fixtures;
  ordinary tests must not require paid inference or production credentials.
- A2UI v1.0 is implemented in the review workflow. Its component catalog and
  actions are allowlisted and validated, with a standard React fallback.
- Provider, hosting, data handling, and recurring cost decisions require
  explicit owner approval where specified by the architecture and `AGENTS.md`.
  Never treat a planning issue or fake provider as that approval.
