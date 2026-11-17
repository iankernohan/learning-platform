# Product and Engineering Roadmap

This roadmap sequences the approved MVP in `spec/product-specification.md` and
`spec/architecture.md`. It is a delivery plan, not a change to product scope or
architecture. Status is based on merged implementation and observed evidence,
not solely on GitHub milestone or issue state.

## Current state

As of 2026-11-17, `main` contains the .NET modular monolith, React frontend,
PostgreSQL migrations, and CI. Authentication, source capture, source-linked
knowledge review and retrieval generation, retrieval-item editing/activation,
and review sessions are available in the browser. The backend preserves
sources, validates extracted knowledge and generated items, persists FSRS state
and review history, and selects or resumes owner-scoped daily sessions. PRs
#42–#45 added the knowledge and retrieval browser flows and gated OpenAI
adapters for extraction, generation, and answer evaluation; PR #47 added
owner-scoped retrieval-item editing and activation. CI run
`43999060370` on the current `main` commit passed both backend and frontend
jobs.

The full learning lifecycle is **not yet available with the default
configuration**: all three model-backed workflows remain unavailable and
fail closed. The selected model is not permission to transmit user content or
activate paid calls. Explicit approval of the transmitted fields and notice,
current terms and provider controls/region, and spend and request/token limits
is still required before live use. See
`spec/ai-provider-data-handling-decision.md`; provider availability and current
account settings must also be verified at activation.

Remaining product gaps include configurable review workload and progress
indicators beyond review history. Retrieval-item editing and activation controls
are now implemented by PR #47. GitHub milestone state is tracked separately
from implementation evidence; closing a milestone or issue alone does not
prove capability completion.

## Delivery sequence

The first eight rows match existing GitHub milestones. Later rows describe
planned work, not existing GitHub milestones.

| Milestone | Evidence and remaining work | Status |
| --- | --- | --- |
| 1. Repository & Solution Foundation | Solution, frontend, CI, migration workflow, and FSRS evaluation merged. | Implemented |
| 2. Identity & Protected API | Supabase JWT boundary and ownership checks merged. | Implemented |
| 3. Source Capture & Persistence | Owner-scoped original source persistence merged. | Implemented |
| 4. Authenticated Capture Experience | Sign-in, capture, and source listing UI merged. | Implemented |
| 5. Knowledge Extraction & Approval | Validated extraction and review APIs, source-linked browser review, and gated extraction adapter merged (#34, #38, #42, #43). Live provider use remains approval-gated. | Implemented with activation gate |
| 6. Retrieval Item Generation | Validated source-linked generation API/UI, gated adapter, and user editing/activation controls merged (#39, #44, #46/#47). Live provider use remains approval-gated. | Implemented with activation gate |
| 7. FSRS Scheduling & Review Selection | FSRS adapter, persisted state, and deterministic owner-scoped selection merged. Per-user workload and desired-retention preferences are the next ready slice (#49). | Partial |
| 8. Review Sessions & Answer Evaluation | Session selection/resumption, fake-backed evaluation, confirmed ratings, review history, and review UI merged (#31, #36). Gated answer-evaluation adapter merged in #40; live use remains approval-gated. | Implemented with activation gate; GitHub milestone open |
| Progress & Review History | Basic review history exists; workload indicators, accuracy trends, and missed-concept indicators remain. | Partial |
| A2UI v1.0 Presentation | Constrained protocol/catalog and React fallback after the core lifecycle works. | Deferred |
| Deployment & Operations | Hosting, secrets, migration release procedure, and necessary operations after cost and plan review. | Not started |

## Next work and dependencies

1. #49 is the next ready P1 slice: owner-scoped preferences for the 10-minute
   target, due/new-item limits, and 90% desired retention. Its prerequisites
   (#29, #32, and #47) are merged and verified. It needs no provider access,
   paid inference, or destructive data change.
2. Follow with basic progress indicators beyond the existing review history
   (captured concepts, active retrieval items, due/overdue workload, accuracy,
   and frequently missed concepts), then a deterministic end-to-end lifecycle
   test using fake providers. Keep owner isolation and append-only review
   history intact.
3. Live provider activation remains blocked on the separate owner approvals and
   current provider/account verification above. Do not treat the gated adapter
   implementation as approval to transmit data. Sequence A2UI and deployment
   hardening only after the core flows work.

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
- A2UI remains deferred until the end-to-end capture and review lifecycle is
  functional. Its eventual catalog and actions must be allowlisted and
  validated, with a standard React fallback.
- Provider, hosting, data handling, and recurring cost decisions require
  explicit owner approval where specified by the architecture and `AGENTS.md`.
  Never treat a planning issue or fake provider as that approval.
