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
path. Both jobs passed on the current `main` commit in CI run
[44107462810](https://github.com/iankernohan/learning-platform/actions/runs/44107462810).

The full learning lifecycle is **not yet available with the default
configuration**: all three model-backed workflows remain unavailable and
fail closed. The selected model is not permission to transmit user content or
activate paid calls. Explicit approval of the transmitted fields and notice,
current terms and provider controls/region, and spend and request/token limits
is still required before live use. Answer evaluation also requires approval of
the synthetic benchmark quality threshold and budget. See
`spec/ai-provider-data-handling-decision.md`; provider availability and current
account settings must be verified at activation.

The progress dashboard and full-lifecycle integration coverage are implemented
and verified in merged PRs #55 and #56. GitHub milestones 6–8 are now closed
after verifying their implementation outcomes and passing CI. At the time of
planning, issue #57 was the only open implementation issue, and no
implementation pull request was open. A2UI v1.0 is the next scoped MVP
capability; deployment and live provider activation remain separate work with
their documented approval gates.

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
| 9. A2UI v1.0 Presentation | Constrained, versioned review presentation with allowlisted components/actions and ordinary React fallback, tracked in #57. | Ready (P2) |
| Live AI Provider Activation | Existing adapters remain fail-closed pending explicit per-workflow data/notice approval, verification of current terms and provider controls, and hard spend/request limits; answer evaluation also needs an approved synthetic benchmark threshold and budget. | Blocked on owner decisions |
| Deployment & Operations | Hosting, secrets, migration release procedure, and operational limits after current plan and recurring-cost review. | Not started; approval required for material cost |

## Next work and dependencies

1. #57 is the selected ready P2 slice: add constrained A2UI v1.0 presentation
   for the existing review workflow, preserving backend authorization and the
   ordinary React fallback. Core capture-to-review workflows and progress
   behavior are merged and verified (#52/#55 and #53/#56); the latest `main`
   CI run passed. This work requires no provider access or paid inference.
2. Live provider activation remains blocked on explicit owner approval of the
   per-workflow data fields and user notices, current terms and
   retention/region/provider controls, account hard spend caps, and bounded
   request/token limits. Answer evaluation additionally requires an approved
   synthetic quality threshold and budget. Do not treat the provider selection,
   adapter implementation, or environment flags as permission to transmit.
3. Plan deployment and operations after current hosting limits, migration
   procedures, and any recurring costs are reviewed; obtain owner approval
   before adopting a paid service or materially increasing cost.

The Orchestrator selects at most one ready issue based on current evidence;
issue numbering here is not a substitute for rechecking dependencies and
conflicting work.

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
- A2UI work is now sequenced after the verified end-to-end lifecycle. Its
  component catalog and actions must be allowlisted and validated, with a
  standard React fallback.
- Provider, hosting, data handling, and recurring cost decisions require
  explicit owner approval where specified by the architecture and `AGENTS.md`.
  Never treat a planning issue or fake provider as that approval.
