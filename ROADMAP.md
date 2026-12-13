# Product and Engineering Roadmap

This roadmap sequences the approved MVP in `spec/product-specification.md` and
`spec/architecture.md`. It is a delivery plan, not a change to product scope or
architecture. Status is based on merged implementation and observed evidence,
not solely on GitHub milestone or issue state.

## Current state

As of 2026-12-13, `main` (commit `7d0b653`, CI run
[49132930270](https://github.com/iankernohan/learning-platform/actions/runs/49132930270)
passed `backend`, `frontend`, and `container`; `Deploy Pages` run
[49154079573](https://github.com/iankernohan/learning-platform/actions/runs/49154079573)
succeeded on `7d0b653`; scheduled `Dispatch Review Reminders` run
[49142511332](https://github.com/iankernohan/learning-platform/actions/runs/49142511332)
succeeded on `7d0b653`) contains the .NET
modular monolith, installable mobile-first React PWA frontend (with Light/Dark
mode, flush bottom navigation, dedicated `Sources` page with permanent source
deletion, discreet AI notices, and expandable Settings consent disclosure from
Milestones 14 and 16),
PostgreSQL migrations, API container build, deployment/operations runbooks,
design system documentation (`PRODUCT.md`, `DESIGN.md`), scheduled reminder
dispatch workflow, and CI. Authentication, source capture (including
auto-process capture, LLM-inferred metadata, and 24-hour first-recall framing
with optional early practice), selective auto-acceptance with a compact
topic-grouped review inbox, source-grounded retrieval generation,
retrieval-item editing/activation with FSRS schedule metadata, conversational
native React/MUI review sessions (with A2UI retired, due-topics summary,
concept-filtered launch, retrievability-aware interleaved selection, day-scale
FSRS interval previews and post-rating next-recall feedback, safe session
ending, natural pedagogical feedback, and optional 1–2 turn follow-ups), review
preferences, opt-in email and Web Push (VAPID) notification settings with device
management, and a read-only progress dashboard with an Upcoming recalls forecast
and caught-up next-recall banner are available in the browser. The backend
preserves sources, validates extracted knowledge and generated items, persists
day-scale FSRS state (24h initial recall delay, accurate due/overdue counts) and
review history, selects or resumes owner-scoped review sessions, applies
per-user workload and desired-retention preferences, manages owner-scoped push
subscriptions, and supports an idempotent, disabled-by-default multi-channel
(`email` / `push`) due-time watermark reminder dispatch endpoint with
Render-safe hourly GitHub Actions polling.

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

Current Milestone 12 status (as of 2026-12-06 — all 8 issues completed and merged):

- **M12-1 workspace UI & consent modal (`#131` — completed and merged in PR #130):**
  PR #130 (`838fbc3`, CI run [47571848233](https://github.com/iankernohan/learning-platform/actions/runs/47571848233) passed `backend`, `frontend`, and `container`) delivered the cohesive MUI workspace theme and sticky top navigation (`Workspace`, `Review`, `Progress`, `Settings`, `Sign out`), one-time `ProviderConsentModal` + Settings access + compact contextual `ProviderTransmissionNotice` captions (preserving `spec/provider-activation-readiness.md` G1/R3/O3 safeguards), unobtrusive due review indicator (`Workspace` + `document.title`), and simplified multi-page capture with safe session isolation.
- **M12-2 due-topics summary & retrievability-aware selection (`#132` — completed and merged in PR #139):**
  PR #139 (`24ed44a`, CI run [47574259902](https://github.com/iankernohan/learning-platform/actions/runs/47574259902) passed) added `GET /api/v1/review-sessions/due`, concept-filtered review session launch, retrievability-aware interleaved `ReviewSelectionPolicy`, and `TargetDurationMinutes` enforcement.
- **M12-3 auto-process capture pipeline & LLM-inferred metadata (`#133` — completed and merged in PR #140):**
  PR #140 (`d7a7326`, CI run [47587423038](https://github.com/iankernohan/learning-platform/actions/runs/47587423038) passed) added the save-first auto-process capture pipeline and LLM-inferred `Subject`, `Topic`, and `Tags` without overwriting user-supplied metadata or `OriginalContent`.
- **Owner Decisions D1–D5 recorded (PR #141):**
  PR #141 (`a1200c0`, CI run [47588186182](https://github.com/iankernohan/learning-platform/actions/runs/47588186182) passed) recorded the owner's 2026-12-05 decisions D1–D5 in `spec/product-specification.md` §15 and `spec/architecture.md` §3/§9/§11.
- **M12-4 conversational React/MUI review UI & A2UI retirement (`#134` — completed and merged in PR #142):**
  PR #142 (`94f6125`, CI run [47589674146](https://github.com/iankernohan/learning-platform/actions/runs/47589674146) passed) replaced the A2UI review layer with a native React/MUI conversational review experience (Decision D1).
- **M12-5 source-grounded pedagogical generation, natural feedback & optional follow-ups (`#135` — completed and merged in PR #143):**
  PR #143 (`51cb724`, CI run [47598801304](https://github.com/iankernohan/learning-platform/actions/runs/47598801304) passed) added source-grounded LLM-authored retrieval generation, natural pedagogical feedback, and optional/skippable 1–2 turn follow-ups with migration `20261206005517_AddReviewSessionItemFollowUpTurns` (Decision D2).
- **M12-6 selective auto-acceptance & compact review inbox (`#136` — completed and merged in PR #144):**
  PR #144 (`a6344e5`, CI run [47600500854](https://github.com/iankernohan/learning-platform/actions/runs/47600500854) passed) implemented selective auto-acceptance for high-confidence, unflagged, source-grounded concepts (dropping the verbatim-definition substring rule) and relationships alongside a compact topic-grouped review inbox for flagged items (Decision D3).
- **M12-7 opt-in daily email digest review reminders (`#137` — completed and merged in PR #145):**
  PR #145 (`b1752c6`, CI run [47602014809](https://github.com/iankernohan/learning-platform/actions/runs/47602014809) passed) added opt-in Daily Email Digest settings, the disabled-by-default idempotent `POST /api/v1/internal/reminders/dispatch` endpoint, and migration `20261206025913_AddReviewReminders` adding reminder columns to `review_preferences` and the `review_reminder_dispatches` table (Decision D4).
- **M12-8 design system docs & Impeccable dev-time workflow (`#138` — completed and merged in PR #146):**
  PR #146 (`80a8110`, CI run [47602681865](https://github.com/iankernohan/learning-platform/actions/runs/47602681865) passed; `Deploy Pages` run [47602701087](https://github.com/iankernohan/learning-platform/actions/runs/47602701087) succeeded) added `PRODUCT.md`, `DESIGN.md`, and the dev-time-only Impeccable workflow (Decision D5).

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

All GitHub milestones 1–12 are closed after verifying their implementation and
documentation deliverables and passing CI. On 2026-12-06, all five issues in
**Milestone 13 — PWA & iOS Web Push Review Reminders** (`#148`–`#152`) were
implemented and merged across PRs `#154`–`#158` (`7616355`, CI run
[47688866875](https://github.com/iankernohan/learning-platform/actions/runs/47688866875)
passed; `Deploy Pages` run
[47690422908](https://github.com/iankernohan/learning-platform/actions/runs/47690422908)
succeeded; GitHub Milestone 13 has `0` open / `5` closed issues and is ready
for owner closure).

All four issues in **Milestone 14 — Mobile-First UI/UX Revamp & Dark Mode**
(`#159`–`#162`) were implemented and merged across PRs `#164`–`#167`
(`7711c16`, CI run
[47697119003](https://github.com/iankernohan/learning-platform/actions/runs/47697119003)
passed `backend`, `frontend`, and `container`; `Deploy Pages` run
[47697309606](https://github.com/iankernohan/learning-platform/actions/runs/47697309606)
succeeded on `7711c16`; GitHub Milestone 14 has `0` open / `4` closed issues
and is ready for owner closure alongside Milestone 13).

Following the owner's 2026-12-11 live usage audit and **Owner Decision D7**
(recorded in PR `#172`, `3d28772`, CI run
[48851742441](https://github.com/iankernohan/learning-platform/actions/runs/48851742441)
passed), all four issues in **Milestone 15 — FSRS-First Recall Scheduling,
Notifications & Transparency** (`#168`–`#171`) were implemented and merged
across PRs `#173`–`#176`:

- **M15-1 (`#168` — completed and merged in PR `#173`):** `1b91109`, CI run
  [48861222401](https://github.com/iankernohan/learning-platform/actions/runs/48861222401)
  passed — day-scale FSRS (`EnableShortTerm = false`), 24h initial recall delay
  (`Due = CreatedAt + 24h`), `ISchedulingEngine.PreviewRatings`, accurate
  due/overdue counts, optional `includeEarlyNew` practice, and
  `POST /api/v1/review-sessions/{sessionId}/end`.
- **M15-2 (`#169` — completed and merged in PR `#174`):** `cb00d74`, CI run
  [48865358206](https://github.com/iankernohan/learning-platform/actions/runs/48865358206)
  passed — FSRS due-time notification dispatch with per-user/per-channel
  `LatestDueAtNotified` watermark deduplication (additive EF Core migration
  `20261211194847_AddReviewReminderDispatchWatermark`), active/quiet-hour
  enforcement, recall-oriented email/push copy, and Render-safe hourly GitHub
  Actions polling (`cron: '17 * * * *'`).
- **M15-3 (`#170` — completed and merged in PR `#175`):** `c6d8777`, CI run
  [48870663966](https://github.com/iankernohan/learning-platform/actions/runs/48870663966)
  passed — FSRS interval previews (`Again`/`Hard`/`Good`/`Easy`), post-rating
  next-recall confirmation, per-item FSRS state/due metadata, review-history
  resulting schedule, `"End session"`, and recall-focused UI copy.
- **M15-4 (`#171` — completed and merged in PR `#176`):** `b347c75`, CI run
  [49005071991](https://github.com/iankernohan/learning-platform/actions/runs/49005071991)
  passed `backend`, `frontend`, and `container` — **Upcoming recalls** forecast
  on `ProgressDashboard`, `"All caught up · next recall in …"` in
  `DueReviewStrip`, and capture-to-recall UX polish with optional `"Practice
  now"`.

GitHub Milestone 15 has `0` open / `4` closed issues and is ready for owner
closure alongside Milestones 13 and 14. Live rollout of Milestone 15 is verified
on `b347c75`: `Deploy Pages` run
[49007369178](https://github.com/iankernohan/learning-platform/actions/runs/49007369178)
succeeded on `b347c75`, and scheduled `Dispatch Review Reminders` runs
[49058942470](https://github.com/iankernohan/learning-platform/actions/runs/49058942470)
and [49125163675](https://github.com/iankernohan/learning-platform/actions/runs/49125163675)
succeeded on `b347c75` (confirming the additive M15-2 watermark migration,
Render deployment, and reminder/Web Push dispatch are active in production).

Following the owner's 2026-12-13 live mobile UI/UX feedback, both issues in
**Milestone 16 — Mobile UI/UX Polish & Source Deletion** (`#178`–`#179`) were
implemented, merged, and deployed live on `7d0b653`:

- **M16-1 (`#178` — completed and merged in PR `#180`):** `e205459`, CI run
  [49130400342](https://github.com/iankernohan/learning-platform/actions/runs/49130400342)
  passed; `Deploy Pages` run
  [49131254657](https://github.com/iankernohan/learning-platform/actions/runs/49131254657)
  succeeded — flush `MobileBottomNav` alignment, removed `evaluation`
  `ProviderTransmissionNotice` from `ReviewFlow`, discreet `extraction`/`retrieval`
  notices, expandable Settings consent disclosure, and desktop-only keyboard
  shortcut hints.
- **M16-2 (`#179` — completed and merged in PR `#181`):** `7d0b653`, CI run
  [49132930270](https://github.com/iankernohan/learning-platform/actions/runs/49132930270)
  passed `backend`, `frontend`, and `container`; `Deploy Pages` run
  [49154079573](https://github.com/iankernohan/learning-platform/actions/runs/49154079573)
  succeeded — transactional owner-scoped `DELETE /api/v1/sources/{id}` and
  `SourcesPage` permanent-removal confirmation dialog.

GitHub Milestone 16 has `0` open / `2` closed issues and is ready for owner
closure alongside Milestones 13, 14, and 15.

Following **Owner Decision D8 (2026-12-13)** approving **Modular Image-to-Text
Note Extraction using GPT-6 Luna**, **Milestone 17 — Modular Image-to-Text Note
Extraction (GPT-6 Luna)** (`#182`–`#186`) is planned with `#182` (`M17-1`)
selected as `factory:ready`.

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
| 9. A2UI v1.0 Presentation | Constrained, versioned review presentation merged in #59 and retired from the MVP review workflow in `#134` / PR #142 per Owner Decision D1 (2026-12-05). | Retired in `#134` (PR #142) |
| 10. Benchmarked, Controlled AI Provider Readiness | Consent, adapter safeguards, v1/v2 benchmark tooling and records (#73, #86, #90, #109), holdout v1 (#97), Haiku comparison (#93–#95), configurable provider/model (#110 / PR #115), fake-only Luna contract/prompt hardening (#111 / PR #116), controlled activation readiness checklist (#67 / PR #117, `spec/provider-activation-readiness.md`), and owner `2026-11-29` OpenAI sign-offs (`O1`–`O3`, `O4` baseline bounds policy, `O6` residual-risk acceptance; PR #125) completed and verified. Owner waived further live Luna release-gate benchmarking on 2026-11-28 (#66 and #112 closed as `not planned`). Remaining: Render credential provisioning (`O4` secret entry) and explicit Stage 2 activation. | Deliverables verified; GitHub milestone closed; Stage 2 activation pending |
| 11. Deployment & Operations Hardening | `#118`–`#121` (PRs #123, #124, #126, #127) and PRs #125, #128 merged and CI-verified (`2085cc7`). Stage 1 live deployment (GitHub Pages + Render + Supabase with RLS and production surface checks) verified by owner on 2026-11-30; subsequent M12/M13/M15-2 reminder migrations and Render/Pages deployments are live on `7d0b653` (`Deploy Pages` `49154079573`, `Dispatch Review Reminders` `49142511332`). Remaining: confirm Supabase RLS on newer tables (if not yet recorded) and keep owner-gated Stage 2 AI decision records synchronized. | Deliverables merged and Stage 1 verified live; GitHub milestone closed; Stage 2 AI records remain owner-gated |
| 12. Learning Experience & Workspace Overhaul | All 8 issues `#131`–`#138` merged and CI-verified across PRs #130 and #139–#146 (`80a8110`), with GitHub Pages deployed on `80a8110` (`47602701087`) and `review_reminder_dispatches` active in production (`Dispatch Review Reminders` `49142511332`). Remaining operational step: confirm Supabase RLS on `review_reminder_dispatches` (if not yet recorded). | Implemented and merged; GitHub milestone closed |
| 13. PWA & iOS Web Push Review Reminders | All 5 issues `#148`–`#152` merged and CI-verified across PRs `#154`–`#158` (`7616355`, CI `47688866875`, Deploy Pages `47690422908`). M13 `push_subscriptions` migration and VAPID/GitHub Actions reminder dispatch secrets are active in production (`Dispatch Review Reminders` `49142511332` succeeded). Remaining operational step: confirm Supabase RLS on `push_subscriptions` (if not yet recorded). | Implemented, merged, and live; ready to close GitHub milestone |
| 14. Mobile-First UI/UX Revamp & Dark Mode | All 4 issues `#159`–`#162` merged and CI-verified across PRs `#164`–`#167` (`7711c16`, CI `47697119003`, Deploy Pages `47697309606`). | Implemented and merged; ready to close GitHub milestone |
| 15. FSRS-First Recall Scheduling, Notifications & Transparency | All 4 issues `#168`–`#171` merged and CI-verified across PRs `#173`–`#176` (`b347c75`, CI `49005071991`). Deployed live on `b347c75` and subsequent `7d0b653`. | Implemented, merged, and deployed; ready to close GitHub milestone |
| 16. Mobile UI/UX Polish & Source Deletion | Both issues `#178`–`#179` merged and CI-verified across PRs `#180`–`#181` (`7d0b653`, CI `49132930270`, Deploy Pages `49154079573`). | Implemented, merged, and deployed; ready to close GitHub milestone |
| 17. Modular Image-to-Text Note Extraction (GPT-6 Luna) | Planned per Owner Decision D8 (2026-12-13): `#182` (`M17-1` workflow contract, deterministic Markdown post-processor, validation & status/extract API; `factory:ready`), `#183` (`M17-2` OpenAI `gpt-6-luna` multimodal `/v1/responses` adapter), `#184` (`M17-3` controlled accuracy & token-usage benchmark spike), `#185` (`M17-4` client-side image preprocessing, consent disclosure update & multi-image staging in `CaptureCard`), and `#186` (`M17-5` mobile-first per-page verification view, higher-accuracy retry & `CaptureCard` merge). | Planned (`#182` ready) |

## Next work and dependencies

### Engineering backlog — Milestone 17 (Modular Image-to-Text Note Extraction — GPT-6 Luna)

1. **`#182` — M17-1 (`factory:ready`, P1):** `ImageTextExtraction` workflow contract (`IImageTextExtractor`, `UnavailableImageTextExtractor`), deterministic C# Markdown post-processor (`ImageTextMarkdownNormalizer`), server-side magic-byte/MIME/size validation, `ICurrentUser` + `IProviderConsentGate` enforcement, `appsettings.json` / `.env.example` / `Program.cs` wiring, and `GET /api/v1/image-text-extraction/status` + `POST /api/v1/image-text-extraction/extract` endpoints (no image storage, no DB schema changes).
2. **`#183` — M17-2 (P1, depends on `#182`):** Gated `OpenAiImageTextExtractor` and lean versioned `ImageTextExtractionWorkflowSpec` (~150–250 token prompt, optional ~10-token Subject/Topic hint, `gpt-6-luna` via `/v1/responses`, `input_image` + `input_text`, `store: false`, strict `json_schema`, `reasoning.effort` default + high-accuracy mode, `OpenAiResponseMetadataReader` telemetry, startup fail-closed config validation).
3. **`#184` — M17-3 (P1, depends on `#183`):** Controlled accuracy & token-usage benchmark spike (fake-tested CLI harness + owner-run live evaluation across handwritten & typed/printed samples comparing `reasoning.effort` and image `detail`) recorded in `spec/image-text-extraction-benchmark.md` before locking defaults.
4. **`#185` — M17-4 (P1, depends on `#182`; recommended aligned with `#184` defaults + owner confirmation on consent version bump):** Client-side image preprocessing (EXIF orientation, downscale, JPEG/WebP compression, EXIF/GPS stripping), `ProviderTransmissionNotice` + `ProviderConsentSettings` ephemeral image disclosure update, unobtrusive `"Extract from photos"` entry in `CaptureCard` (hidden when `/status` reports disabled), and multi-image staging (5–8 images, reorder, rotate 90°, remove, bounded 1-image-per-call extraction).
5. **`#186` — M17-5 (P2, depends on `#185`):** Mobile-first per-page verification view (one page at a time; compact expandable/zoomable image peek on mobile, side-by-side on desktop; `warnings` and `[illegible]` chips; per-page Edit, Retry with higher accuracy, and Remove) and final Insert/Append merge into `CaptureCard`'s `Original text` field.

### Operational verification and owner-gated maintenance (parallel / independent)

1. **Consent Disclosure Version Decision (owner-gated, needed before `#185` merges):**
   - Confirm whether updating `ProviderConsentSettings.tsx` to cover optional ephemeral image transmission (`store: false`) should bump `ProviderConsentService.CurrentDisclosureVersion` from `"1"` to `"2"` (prompting existing users to re-consent once) or keep `"1"`.
2. **Supabase RLS Verification (owner-gated, if not yet recorded):**
   - Verify default-deny RLS (`relrowsecurity = true`) and zero grants for `anon`/`authenticated` remain enforced on `review_reminder_dispatches`, `push_subscriptions`, and all other `public` tables (`spec/deployment-and-operations.md` §4.2).
3. **GitHub Milestone Housekeeping (owner-gated):**
   - Close GitHub Milestones 13, 14, 15, and 16 (`0` open issues each; all PRs merged and CI/Pages verified).
4. **Formal Decision Record Updates (owner-gated):**
   - Keep decision tables in `spec/deployment-and-operations.md` (§7 `D1`–`D6`) and `spec/provider-activation-readiness.md` (§6 `O4`–`O5`) synchronized with live production environment status.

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
- A2UI v1.0 was retired from the MVP review flow in `#134` (PR #142) per Owner
  Decision D1 (2026-12-05); the review workflow uses ordinary typed React/MUI
  components.
- Provider, hosting, data handling, and recurring cost decisions require
  explicit owner approval where specified by the architecture and `AGENTS.md`.
  Never treat a planning issue or fake provider as that approval.
