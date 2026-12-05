# Product and Engineering Roadmap

This roadmap sequences the approved MVP in `spec/product-specification.md` and
`spec/architecture.md`. It is a delivery plan, not a change to product scope or
architecture. Status is based on merged implementation and observed evidence,
not solely on GitHub milestone or issue state.

## Current state

As of 2026-12-05, `main` (commit `838fbc3`, CI run
[47571848233](https://github.com/iankernohan/learning-platform/actions/runs/47571848233)
passed `backend`, `frontend`, and `container`; most recent `Deploy Pages` run
[46537216741](https://github.com/iankernohan/learning-platform/actions/runs/46537216741)
succeeded on `2085cc7`) contains the .NET modular monolith, React frontend,
PostgreSQL migrations, API container build, deployment/operations runbooks,
and CI.
Authentication, source capture,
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

Current Milestone 11 and Stage 1 deployment status (as of 2026-11-30):

- **Pre-deployment hardening & Pages hosting (PRs #122–#128 — completed and merged):**
  - PR #122 (`d611ba6`, CI run [46286040119](https://github.com/iankernohan/learning-platform/actions/runs/46286040119) passed) reconciled `ROADMAP.md` after PR #117 and planned Milestone 11.
  - PR #123 (`43a12d2`, CI run [46314257261](https://github.com/iankernohan/learning-platform/actions/runs/46314257261) passed, closed `#118`) hardened API production configuration, `ProblemDetails`, `ForwardedHeaders`/HSTS, the `Production` `Authentication__SigningKey` guardrail, `/health/ready`, and sanitized logging.
  - PR #124 (`3ad0fc8`, CI run [46316817166](https://github.com/iankernohan/learning-platform/actions/runs/46316817166) passed, closed `#119`) added OpenAPI v1 (disabled by default in `Production`), fail-closed `Cors__AllowedOrigins`, and optional `VITE_API_BASE_URL`.
  - PR #125 (`f65fad9`, CI run [46525997733](https://github.com/iankernohan/learning-platform/actions/runs/46525997733) passed) recorded the owner's `2026-11-29` OpenAI pre-activation sign-offs (`O1`–`O3`, `O4` baseline bounds policy, `O6` residual-risk acceptance) and baseline hosting topology (**Render** + **GitHub Pages** + **Supabase**) in `spec/provider-activation-readiness.md`.
  - PR #126 (`5bc9c40`, CI run [46522990990](https://github.com/iankernohan/learning-platform/actions/runs/46522990990) passed, closed `#120`) added the non-root API `Dockerfile`, `.dockerignore`, CI `container` smoke test, CI double-run idempotent EF Core migration verification on PostgreSQL 16, and Supabase RLS defense-in-depth guidance.
  - PR #127 (`fce22eb`, CI run [46527646722](https://github.com/iankernohan/learning-platform/actions/runs/46527646722) passed, closed `#121`) documented the deployment architecture, hosting verification checklist, migration/RLS/rollback runbook, and owner approval gates (`D1`–`D5`) in `spec/deployment-and-operations.md`.
  - PR #128 (`2085cc7`, CI run [46536214119](https://github.com/iankernohan/learning-platform/actions/runs/46536214119) passed; `Deploy Pages` run [46537216741](https://github.com/iankernohan/learning-platform/actions/runs/46537216741) succeeded) added configurable Vite `VITE_BASE_PATH` support and the manual GitHub Pages deploy workflow (`.github/workflows/deploy-pages.yml`).
- **Stage 1 fail-closed deployment (owner-verified live on 2026-11-30):**
  - The static React frontend is live on **GitHub Pages**, the containerized API is live and healthy on **Render**, and PostgreSQL + Supabase Auth are active on **Supabase**.
  - The owner verified sign-in via Supabase Auth, saving sources to PostgreSQL via the live frontend, Supabase RLS applied across all tables, and all Stage 1 production surface checks (`spec/deployment-and-operations.md` §5).
- **Stage 2 controlled AI activation (pending):**
  - OpenAI environment variables have not yet been provisioned on **Render** (not Supabase). The full learning lifecycle is **not yet active in production**: all three model-backed workflows remain disabled and fail closed (`Enabled=false`, HTTP `503`) pending owner credential provisioning on Render, explicit Stage 2 authorization, and live end-to-end smoke testing.

Current Milestone 12 status (as of 2026-12-05):

- **M12-1 workspace UI & consent modal (`#131` — completed and merged in PR #130):**
  PR #130 (`838fbc3`, CI run [47571848233](https://github.com/iankernohan/learning-platform/actions/runs/47571848233) passed `backend`, `frontend`, and `container`) delivered the cohesive MUI workspace theme and sticky top navigation (`Workspace`, `Review`, `Progress`, `Settings`, `Sign out`), one-time `ProviderConsentModal` + Settings access + compact contextual `ProviderTransmissionNotice` captions (preserving `spec/provider-activation-readiness.md` G1/R3/O3 safeguards), unobtrusive due review indicator (`Workspace` + `document.title`), and simplified multi-page capture with safe session isolation. Frontend-only; A2UI, backend consent enforcement, and classification/approval policies remain unchanged. Re-running the manual `Deploy Pages` workflow is required to publish PR #130 to GitHub Pages.
- **Remaining Milestone 12 backlog (`#132`–`#138`):**
  `#132` (M12-2: due-topics endpoint, per-topic review launch, and retrievability-aware interleaved selection) is marked `factory:ready`; `#133` (M12-3: auto-process capture pipeline and LLM-inferred subject/topic/tags) is unblocked next; `#134`–`#138` (M12-4 through M12-8) remain blocked pending owner decisions **D1–D5**.

The owner manages costs, budgets, billing, and spending limits; these are not
agent prerequisites. Neither historical benchmark screens, the benchmark waiver,
nor the readiness checklist authorizes server-side credential provisioning,
Stage 2 activation (`Enabled=true`), or real user-content processing without
explicit owner approval. See `spec/deployment-and-operations.md`,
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
as `not planned` per the owner's 2026-11-28 waiver). All four Milestone 11
issues (`#118`–`#121`) are closed with merged, CI-verified PRs (`#123`, `#124`,
`#126`, `#127`) alongside PRs `#125` and `#128` (GitHub Milestone 11 itself
remains open pending owner closure, and closed issue `#118` still carries a
stale `factory:ready` label). GitHub Milestone 12 (`Learning Experience &
Workspace Overhaul`) is open with **1 closed issue** (`#131`, merged in PR
#130) and **7 open issues** (`#132`–`#138`); `#132` is the active open
`factory:ready` task.

## Delivery sequence

Numbered rows match existing GitHub milestones; the other rows describe
capabilities or planned work outside those milestones.

| Milestone | Evidence and remaining work | Status |
| --- | --- | --- |
| 1. Repository & Solution Foundation | Solution, frontend, CI, migration workflow, and FSRS evaluation merged. | Implemented |
| 2. Identity & Protected API | Supabase JWT boundary and ownership checks merged. | Implemented |
| 3. Source Capture & Persistence | Owner-scoped original source persistence merged. | Implemented |
| 4. Authenticated Capture Experience | Sign-in, capture, and source listing UI merged. | Implemented |
| 5. Knowledge Extraction & Approval | Validated extraction and review APIs, source-linked browser review, and gated extraction adapter merged (#34, #38, #42, #43). Live provider use remains Stage 2 owner-gated. | Implemented with activation gate |
| 6. Retrieval Item Generation | Validated source-linked generation API/UI, gated adapter, and user editing/activation controls merged (#39, #44, #46/#47). Live provider use remains Stage 2 owner-gated. | Implemented; GitHub milestone closed |
| 7. FSRS Scheduling & Review Selection | FSRS adapter, persisted state, deterministic owner-scoped selection, and per-user workload/desired-retention preferences merged (#29, #32, #49/#51). | Implemented; GitHub milestone closed |
| 8. Review Sessions & Answer Evaluation | Session selection/resumption, fake-backed evaluation, confirmed ratings, review history, and review UI merged (#31, #36). Gated answer-evaluation adapter merged in #45; live use remains Stage 2 owner-gated. | Implemented; GitHub milestone closed |
| Progress & Review History | Owner-scoped summary, weekly evaluation accuracy, missed concepts, and progress view merged in #52/#55; complete API lifecycle coverage merged in #53/#56. | Implemented |
| 9. A2UI v1.0 Presentation | Constrained, versioned review presentation with allowlisted components/actions and ordinary React fallback merged in #59. | Implemented; GitHub milestone closed |
| 10. Benchmarked, Controlled AI Provider Readiness | Consent, adapter safeguards, v1/v2 benchmark tooling and records (#73, #86, #90, #109), holdout v1 (#97), Haiku comparison (#93–#95), configurable provider/model (#110 / PR #115), fake-only Luna contract/prompt hardening (#111 / PR #116), controlled activation readiness checklist (#67 / PR #117, `spec/provider-activation-readiness.md`), and owner `2026-11-29` OpenAI sign-offs (`O1`–`O3`, `O4` baseline bounds policy, `O6` residual-risk acceptance; PR #125) completed and verified. Owner waived further live Luna release-gate benchmarking on 2026-11-28 (#66 and #112 closed as `not planned`). Remaining: Render credential provisioning (`O4` secret entry) and explicit Stage 2 activation. | Deliverables verified; GitHub milestone closed; Stage 2 activation pending |
| 11. Deployment & Operations Hardening | `#118` (PR #123: API prod config, `ProblemDetails`, `ForwardedHeaders`/HSTS, production `SigningKey` guardrail, `/health/ready`, sanitized logging), `#119` (PR #124: OpenAPI, fail-closed CORS, optional `VITE_API_BASE_URL`), `#120` (PR #126: non-root API `Dockerfile`, CI idempotent migration check, Supabase RLS guidance), `#121` (PR #127: `spec/deployment-and-operations.md`), and PR #128 (configurable Vite base path and manual GitHub Pages deploy workflow) all merged and CI-verified (`2085cc7`). Stage 1 live deployment (GitHub Pages + Render + Supabase with RLS and production surface checks) verified by owner on 2026-11-30. Remaining: Stage 2 OpenAI activation on Render and Milestone 11 closure. | Deliverables merged and Stage 1 verified live; GitHub milestone pending closure; Stage 2 AI activation remains owner-gated |
| 12. Learning Experience & Workspace Overhaul | `#131` (M12-1, PR #130: cohesive MUI workspace UI, one-time AI consent modal + compact `ProviderTransmissionNotice` captions, due review indicator, simplified capture with session isolation) merged and CI-verified (`838fbc3`). Remaining: `#132` (M12-2, `factory:ready`), `#133` (M12-3, queued), and `#134`–`#138` (M12-4–M12-8, blocked pending owner decisions D1–D5). | In progress; `#131` merged, `#132` `factory:ready`, `#134`–`#138` pending owner decisions |

## Next work and dependencies

Active engineering work is sequenced under **Milestone 12**, in parallel with
owner-gated Stage 2 operational activation and Milestone 11 housekeeping:

1. **Milestone 12 — Unblocked engineering queue (`#132`–`#133`):**
   - **`#132` (`factory:ready`, M12-2):** Due-topics endpoint, per-topic review launch, and retrievability-aware interleaved selection.
   - **`#133` (M12-3, queued next):** Auto-process capture pipeline and LLM-inferred subject, topic, and tags.
2. **Milestone 12 — Owner-decision-gated issues (`#134`–`#138`, blocked on Decisions D1–D5):**
   - **`#134` (M12-4, blocked on D1 — retire A2UI):** Conversational chat-style review experience in native React/MUI.
   - **`#135` (M12-5, blocked on D2):** Source-grounded pedagogical questions, natural feedback, and optional multi-turn follow-ups.
   - **`#136` (M12-6, blocked on D3):** Selective auto-acceptance policy and compact topic-grouped review inbox.
   - **`#137` (M12-7, blocked on D4):** Proactive review reminders (daily email digest or web push).
   - **`#138` (M12-8, blocked on D5):** Design system documentation (`PRODUCT.md` / `DESIGN.md`) and Impeccable dev workflow.
3. **Stage 2 — Controlled OpenAI Activation on Render (`spec/deployment-and-operations.md` `D5`, `spec/provider-activation-readiness.md` `O4`):**
   - Provision OpenAI environment variables (`<Workflow>__OpenAI__ApiKey`, `Enabled=true`, `DataTransmissionApproved=true`, `ProviderControlsVerified=true`, and the owner-confirmed baseline bounds) in **Render** secret environment variables (not Supabase) for `KnowledgeProcessing`, `RetrievalItemGeneration`, and `ReviewEvaluation` (individually or together).
   - Confirm Render startup logs show `Enabled=True, Provider=OpenAI, Model=gpt-6-luna` for each enabled workflow.
4. **Live End-to-End MVP Smoke Test & Frontend Redeploy (owner-gated):**
   - Re-run the manual `Deploy Pages` workflow if publishing PR #130's frontend updates to GitHub Pages.
   - Grant AI provider consent in the UI (`ProviderConsentModal` / Settings, avoiding HTTP `428`) and exercise the full path in `spec/product-specification.md` §13: source capture → extraction → concept approval → retrieval item generation → daily review session (with A2UI rendering) → grounded answer evaluation → FSRS rating confirmation → review history and progress dashboard.
   - Monitor for Residual Risk **R1** (`422`/`502` strict-validator rejections on live `gpt-6-luna` with unbenchmarked `#111` prompts); open focused follow-up issues only if live usage reveals concrete defects or prompt/model tuning needs.
5. **Decision Record & Milestone Housekeeping (owner-gated):**
   - Update formal decision records in `spec/deployment-and-operations.md` (§7 `D1`–`D5`) and `spec/provider-activation-readiness.md` (§6 `O4`–`O5`) once Stage 1/Stage 2 sign-offs are recorded, close GitHub Milestone 11, and remove the stale `factory:ready` label from closed `#118`.

The Orchestrator should re-evaluate the backlog as Milestone 12 tasks merge,
owner decisions D1–D5 are recorded, or Stage 2 live verification surfaces new
priorities; do not mark a blocked item ready.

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
