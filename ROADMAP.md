# Product and Engineering Roadmap

This roadmap sequences the approved MVP in `spec/product-specification.md` and
`spec/architecture.md`. It is a delivery plan, not a change to product scope or
architecture. Status is based on merged implementation and observed evidence,
not solely on GitHub milestone or issue state.

## Current state

As of 2026-11-17, `main` contains the .NET modular monolith, React frontend,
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
React fallback. Both CI jobs passed for PR #59 and for the current `main`
commit `15bc3b4` in run
[44116004568](https://github.com/iankernohan/learning-platform/actions/runs/44116004568).

The full learning lifecycle is **not yet available with the default
configuration**: all three model-backed workflows remain unavailable and
fail closed. The selected model is not permission to transmit user content or
activate paid calls. Explicit approval of the transmitted fields and notice,
current terms and provider controls/region, and spend and request/token limits
is still required before live use. Answer evaluation also requires approval of
the synthetic benchmark quality threshold and budget. See
`spec/ai-provider-data-handling-decision.md`; provider availability and current
account settings must be verified at activation.

The progress dashboard, full-lifecycle integration coverage, and A2UI
presentation are implemented and verified in merged PRs #55, #56, and #59.
GitHub milestones 6–9 are closed after verifying their implementation
outcomes and passing CI. Issue #57 is closed by PR #59; its stale
`factory:ready` label has been removed. There are currently no open
implementation issues or pull requests. Live provider activation remains
blocked on owner decisions, and deployment remains unstarted pending review of
hosting limits and any recurring costs.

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
| Live AI Provider Activation | Existing adapters remain fail-closed pending explicit per-workflow data/notice approval, verification of current terms and provider controls, and hard spend/request limits; answer evaluation also needs an approved synthetic benchmark threshold and budget. | Blocked on owner decisions |
| Deployment & Operations | Hosting, secrets, migration release procedure, and operational limits after current plan and recurring-cost review. | Not started; approval required for material cost |

## Next work and dependencies

1. **No implementation issue is currently ready.** The backlog has no open
   issues or pull requests after #59 completed the A2UI milestone. No new
   implementation issue is created until an actionable, unblocked scope is
   approved.
2. **Live AI provider activation is blocked on owner decisions.** Before
   proposing a separately scoped activation issue, obtain explicit approval
   for each workflow's transmitted fields and user notice, verify current
   terms and provider controls/region, set hard spend and bounded
   request/token limits, and approve a synthetic answer-evaluation quality
   threshold and budget. Do not treat the provider selection, adapter
   implementation, or environment flags as permission to transmit.
3. **Deployment and operations are not started.** Review current hosting
   limits and migration/release procedures, then obtain owner approval before
   adopting a paid service or materially increasing recurring cost.

The Orchestrator should re-evaluate the backlog after the owner decisions or
other approved work changes these blockers; do not mark a blocked item ready.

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
