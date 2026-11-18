# Product and Engineering Roadmap

This roadmap sequences the approved MVP in `spec/product-specification.md` and
`spec/architecture.md`. It is a delivery plan, not a change to product scope or
architecture. Status is based on merged implementation and observed evidence,
not solely on GitHub milestone or issue state.

## Current state

As of 2026-11-18, `main` contains the .NET modular monolith, React frontend,
PostgreSQL migrations, and CI. Authentication, source capture, source-linked
knowledge review and retrieval generation, retrieval-item editing/activation,
review sessions, review settings, and a read-only progress dashboard are
available in the browser. The backend preserves sources, validates extracted
knowledge and generated items, persists FSRS state and review history, selects
or resumes owner-scoped daily sessions, and applies per-user workload and
desired-retention preferences.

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
retrieval 0/10, and answer evaluation 8/20. The preflight estimate was
$3.280896 against owner-reported $5 remaining headroom, but actual provider
usage and billed cost were not captured; billing and current headroom must be
verified before any further paid call. PRs #78–#81 completed the v2 scoring
and diagnostic follow-ups for #74–#77. PR #84 wired the separate v2 scorers
into the runner. An owner-authorized v2 synthetic screening run then completed
on 2026-11-18: extraction 0/5, retrieval 1/6, and answer evaluation 4/6, in 17
attempts with no retries or provider failures. This is a screening result, not
a release gate; it does not revise the failed v1 run or establish provider
readiness. PR #86 records the run and line-ending-stable v1 scorer fingerprint.
It is open with backend and frontend checks passing, but is not merged. The v2
report omits actual token usage and billed cost; its $3.280896 preflight ceiling
is not actual spend evidence, so verify billing and remaining headroom before
any further paid call. Draft PR #85 predates this run and contains `Fixes #66`;
do not merge it as written because the issue must remain open after a failed
gate.

The full learning lifecycle is **not yet available with the default
configuration**: all three model-backed workflows remain unavailable and
fail closed. The owner has approved minimized payloads for all three
workflows, required user disclosure, a $5 maximum-target monthly API budget,
and synthetic benchmark release gates. These decisions do not enable calls or
authorize credentials, deployment, or transmission of user content. Before
live use, implement and verify disclosure and fail-closed behavior; verify
current terms, provider controls, model/endpoint, and region; verify the
applicable spend limit, billing period, shared usage and alert settings,
including enforcement timing and overspend risk; and pass the benchmark.
Application request counters are not provider-side spending enforcement. On
2026-11-17, the owner reported creating the dedicated project, configuring
$1/$4 alerts, buying $5 in prepaid credits, disabling automatic reloads, and
generating an owner-controlled key. The owner corrected the limit scope: the
only configured $5 budget is organization-level, with no reset configured;
there is no separate $5 monthly project limit. OpenAI documentation says
organization limits apply across projects, so other organization projects
can share that budget. Actual organization usage and available headroom after
the PR #73 and #86 runs are unverified; prepaid credit balance does not
establish spend-limit headroom. The owner additionally confirmed Global project
geography, all models enabled in Model Usage, and $5 remaining prepaid balance
before the run. Both alerts are configured for the expected owner email, but
alert-specific delivery is unverified. The owner accepts the possibility of
slight overspending due to enforcement lag; the $5 target is not an absolute
ceiling. No further paid benchmark, credential provisioning, provider
activation, or deployment is authorized. No additional allowance or limit
increase is approved. Any future paid run requires separate explicit owner
authorization, review of the revised v2 criteria, and verified actual billing
and remaining spend headroom. See
`spec/ai-provider-data-handling-decision.md` and `spec/provider-benchmark.md`.

The progress dashboard, full-lifecycle integration coverage, and A2UI
presentation are implemented and verified in merged PRs #55, #56, and #59.
GitHub milestones 6–9 are closed after verifying their implementation
outcomes and passing CI. Issue #57 is closed by PR #59; its stale
`factory:ready` label has been removed. The next milestone plans disclosure,
provider safeguards, synthetic benchmarking, and activation readiness.
Consent, adapter safeguards, and the owner controls record have merged, but
the v1 benchmark release gate failed. The v2 scoring follow-ups and runner
integration have merged, and a live v2 screening has been recorded; it is not
a release gate and does not establish provider readiness. Activation remains
blocked on benchmark review and operational verification, and deployment
remains unstarted pending review of hosting limits and any recurring costs.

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
| 10. Benchmarked, Controlled AI Provider Readiness | Consent enforcement, adapter hardening, benchmark v1 runner, and owner controls record merged (#62–#65, #69–#72). The live v1 run failed its release thresholds (#66/#73); v2 adjudication and diagnostics follow-ups merged (#74–#81), but the v2 scorers are not wired into the live runner. Activation remains blocked. | In progress; benchmark gate failed, v2 runner integration and owner verification remain |
| Deployment & Operations | Hosting, secrets, migration release procedure, and operational limits after current plan and recurring-cost review. | Not started; approval required for material cost |

## Next work and dependencies

1. **Review and record the v2 screening (#66/#86):** The recorded v1 release
   gate failed. The later v2 screening scored 0/5 extraction, 1/6 retrieval,
   and 4/6 answer evaluation, but has no release thresholds and is not an
   activation gate. Keep the v1 result and thresholds unchanged; review and
   merge PR #86 only through the normal human-reviewed process.
2. **Keep further paid use blocked:** Verify actual billing and remaining
   organization-limit headroom after the v2 run. Before any additional live
   run, require owner review of its criteria and separate explicit
   authorization. Triage the recorded v2 failure categories without further
   provider calls; do not infer semantic causes that the sanitized record
   cannot establish.
3. **Controlled activation readiness (#67):** Remains blocked until the
   benchmark and all operational criteria have verified evidence. Record
   outstanding prerequisites; deployment, credential provisioning, and
   production activation remain separate owner decisions. Do not treat a
   readiness issue, adapter implementation, or environment flags as
   permission to transmit real user content.
4. **Deployment and operations are not started.** Review current hosting
   limits and migration/release procedures, then obtain owner approval before
   adopting a paid service or materially increasing recurring cost.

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
