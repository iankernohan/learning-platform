# Product and Engineering Roadmap

This roadmap sequences the approved MVP in `spec/product-specification.md` and
`spec/architecture.md`. It is a delivery plan, not a change to product scope or
architecture. Status is based on merged implementation and observed evidence,
not solely on GitHub milestone or issue state.

## Current state

As of 2026-11-28, `main` (commit `b6b92b4`, CI run
[46168684795](https://github.com/iankernohan/learning-platform/actions/runs/46168684795)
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
protocol in `spec/luna-haiku-comparison-v1.md`, and stale `factory:ready` was
removed from #91. PR #97 (`17a981f`, CI run
[45472935120](https://github.com/iankernohan/learning-platform/actions/runs/45472935120)
passed, closed #92) added the separately versioned synthetic holdout v1
(`spec/provider-benchmark-holdout-v1.md`, `SyntheticProviderBenchmarkHoldoutV1`,
with line-ending-normalized validator/scorer hashing; pending owner review
before any live use). PR #100 (`0946e04`, CI run
[45509064235](https://github.com/iankernohan/learning-platform/actions/runs/45509064235)
passed) added Antigravity custom agent definitions and skills discovery.
PR #102 (`b6b92b4`, CI run
[46168684795](https://github.com/iankernohan/learning-platform/actions/runs/46168684795)
passed) reconciled roadmap and benchmark docs after PR #86 merged.

Current Milestone 10 implementation queue:

- **v2 scorer fingerprint portability (#101, `factory:ready`):** While PR #86
  normalized v1 scorer hashing (`BenchmarkRunManifestFactory`) and PR #97
  normalized holdout v1 (`SyntheticProviderBenchmarkHoldoutV1`),
  `BenchmarkV2RunManifestFactory.ScorerMaterial` still hashes raw embedded
  stream bytes. Normalizing CRLF/lone-CR to LF in `BenchmarkV2RunManifestFactory`
  is the active ready fake-only prerequisite for cross-platform v2 reproducibility.
- **Benchmark-only Haiku provider selection (#93, unblocked via Option A):**
  On 2026-11-28, the owner approved **Option A** to resolve the Anthropic
  structured-output JSON Schema subset blocker (empty blocker draft PR #99 was
  closed): derive the Anthropic benchmark schema envelope by stripping only
  Anthropic-unsupported bound keywords (`minimum`/`maximum`,
  `minLength`/`maxLength`, `maxItems`, and any unsupported `minItems`) while
  preserving all properties, types, enums, `required`, `additionalProperties: false`,
  and unchanged authoritative local validators, and classify matched runs as a
  provider-plus-envelope workflow comparison. #93 is now unblocked and queued
  next behind #101; #94 and #95 remain sequenced after #93.

The full learning lifecycle is **not yet available with the default
configuration**: all three model-backed workflows remain unavailable and
fail closed. The owner manages costs, budgets, billing, and spending limits;
these are not agent prerequisites. Before live user-content processing, verify
disclosure, fail-closed behavior, current terms and provider controls,
model/endpoint and region, and a passing release benchmark. No screening result
or protocol authorizes provider activation, deployment, or real user content.
See `spec/ai-provider-data-handling-decision.md`, `spec/provider-benchmark.md`,
`spec/luna-haiku-comparison-v1.md`, and `spec/provider-benchmark-holdout-v1.md`.

The progress dashboard, full-lifecycle integration coverage, and A2UI
presentation are implemented and verified in merged PRs #55, #56, and #59.
GitHub milestones 1–9 are closed after verifying their implementation outcomes
and passing CI. Milestone 10 remains open: #66 remains open because the
immutable v1 release gate failed, #67 remains blocked on benchmark and
operational verification, #101 holds `factory:ready` for fake-only v2 scorer
normalization, #93 is unblocked under Option A as the next task after #101, and
#94/#95 remain sequenced downstream. Deployment remains unstarted and requires
separate owner approval.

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
| 10. Benchmarked, Controlled AI Provider Readiness | Consent, adapter safeguards, v1 runner, v2 scorers/runner, v1 scorer portability (#86), Luna three-arm v2 screen (#88–#90), frozen Luna–Haiku comparison protocol (#91/#96), and synthetic holdout v1 (#92/#97) merged. v1 release gate remains failed (#66); v2 scorer portability (#101) is `factory:ready`; Haiku selection (#93) is unblocked via Option A (PR #99 closed) and queued next; #94, #95, and activation (#67) remain downstream/blocked. | In progress; #101 ready, #93 unblocked next |
| Deployment & Operations | Hosting, secrets, migration release procedure, and operational verification. | Not started; separate owner approval required |

## Next work and dependencies

1. **Normalize v2 benchmark scorer fingerprints (#101 — `factory:ready`):**
   Fake-only task to canonicalize `\r\n` and lone `\r` line endings to `\n` in
   `BenchmarkV2RunManifestFactory.ScorerMaterial` (matching v1 from PR #86 and
   holdout v1 from PR #97), preserving the pinned LF v2 scorer hashes and
   removing the remaining cross-platform fingerprint portability blocker.
2. **Benchmark-only Haiku provider selection (#93 — unblocked under Option A, next after #101):**
   Fake-only task to add selectable Haiku support in `tools/ProviderBenchmark`
   using the owner-approved Option A schema-envelope adaptation (strip only
   Anthropic-unsupported bound keywords at the Anthropic provider boundary, keep
   OpenAI schemas and local application validators unchanged, document/test
   exact envelope differences, and classify matched runs as provider-plus-envelope
   workflow comparisons). Draft PR #99 was closed.
3. **Matched benchmark telemetry and comparison reporting (#94):** Fake-only
   task; sequenced after #93 merges (coordinates with #101) and records the
   Option A provider-envelope differences explicitly.
4. **Matched Luna–Haiku synthetic comparison (#95):** Blocked until #101 (or an
   owner-accepted reproducibility limitation), #93, and #94 are merged and
   verified, and until separate explicit owner authorization, pre-registered
   margins/schedule, and verified provider controls are recorded.
5. **Unresolved release gate (#66) and controlled activation readiness (#67):**
   #66 remains open because the immutable v1 release gate failed (0/10, 0/10,
   8/20) and v2 screens are not release gates. #67 remains blocked until
   release-gate benchmark evidence and all operational criteria are verified.
   Do not treat a readiness issue, adapter implementation, or environment flags
   as permission to transmit real user content.
6. **Deployment and operations are not started.** Review hosting and
   migration/release procedures and obtain the required owner approval.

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
