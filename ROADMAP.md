# Product and Engineering Roadmap

This roadmap sequences the approved MVP in `spec/product-specification.md` and
`spec/architecture.md`. It is a delivery plan, not a change to product scope or
architecture. Status is based on merged implementation and observed evidence,
not solely on GitHub milestone or issue state.

## Current state

As of 2026-11-16, `main` contains the .NET modular monolith, React frontend,
PostgreSQL migrations, and CI. Authentication, source capture, and the review
session flow are available in the browser. The backend preserves sources,
provides APIs to validate and review extracted knowledge and generate
source-linked retrieval items, persists FSRS state, and selects/resumes an
owner-scoped daily session.
PR #36 merged fake-backed answer evaluation, confirmed ratings, and review
history; the default evaluator remains unavailable. The CI run on the current
`main` commit passed its backend and frontend jobs.

The end-to-end learning lifecycle is **not yet functional**: extraction and
retrieval generation and answer evaluation default to unavailable providers;
the browser has no knowledge review or retrieval-generation flow. Basic
progress reporting beyond review history, retrieval item editing/deactivation,
and user-configurable workload are also outstanding.

PR #37 records OpenAI GPT-6 Luna as the selected initial model. It does not
authorize paid activation or transmission of user data. Exact payloads and
notice, region and current terms/settings, spend and request/token limits
require explicit owner approval before live use; the proposed synthetic
benchmark also needs an approved quality threshold and budget. See
`spec/ai-provider-data-handling-decision.md`. Model availability and vendor
terms still need independent verification before activation.

GitHub milestone closure is not proof of complete product capability. In
particular, milestones 5 and 6 are closed on GitHub, but their usable
end-to-end outcomes remain partial. GitHub milestone 7 remains open despite
its two implementation issues being merged.

## Delivery sequence

The first eight rows match existing GitHub milestones. Later rows describe
planned work, not existing GitHub milestones.

| Milestone | Evidence and remaining work | Status |
| --- | --- | --- |
| 1. Repository & Solution Foundation | Solution, frontend, CI, migration workflow, and FSRS evaluation merged. | Implemented |
| 2. Identity & Protected API | Supabase JWT boundary and ownership checks merged. | Implemented |
| 3. Source Capture & Persistence | Owner-scoped original source persistence merged. | Implemented |
| 4. Authenticated Capture Experience | Sign-in, capture, and source listing UI merged. | Implemented |
| 5. Knowledge Extraction & Approval | Validated extraction and review APIs merged; #34 covers the missing browser review and #38 the gated extraction adapter. | Partial |
| 6. Retrieval Item Generation | Validated, source-linked generation API merged; #39 covers gated generation and browser access. Item editing/deactivation remains missing. | Partial |
| 7. FSRS Scheduling & Review Selection | FSRS adapter, persisted state, and deterministic owner-scoped selection merged; workload preferences are not yet configurable. | Implemented slice; GitHub milestone open |
| 8. Review Sessions & Answer Evaluation | Session selection/resumption, fake-backed evaluation, confirmed ratings, review history, and review UI merged in #36. #40 covers the gated live evaluator. | Partial; GitHub milestone open |
| Progress & Review History | Basic review history exists; workload indicators, accuracy trends, and missed-concept indicators remain. | Partial |
| A2UI v1.0 Presentation | Constrained protocol/catalog and React fallback after the core lifecycle works. | Deferred |
| Deployment & Operations | Hosting, secrets, migration release procedure, and necessary operations after cost and plan review. | Not started |

## Next work and dependencies

1. #34 is the next ready P1 slice: source-linked knowledge review over the
   merged authenticated APIs. It uses mocked API responses and handles the
   unavailable processor without waiting for a live provider.
2. #38 adds the gated extraction adapter and reusable provider boundary.
   #39 follows #34 and #38 for retrieval generation and browser access; #40
   follows #38 for answer evaluation. Tests use synthetic data and fake HTTP
   responses. Live activation remains blocked on the separate approvals and
   verification above; selection of a model alone is not consent.
3. Follow with the remaining retrieval-item controls, user workload settings,
   review history/progress, and an end-to-end test using fake providers.
   Sequence A2UI and deployment hardening only after the core flows work.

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
