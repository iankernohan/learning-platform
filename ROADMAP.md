# Product and Engineering Roadmap

This roadmap sequences the approved MVP in `spec/product-specification.md` and
`spec/architecture.md`. It is a delivery plan, not a change to product scope or
architecture. Status is based on merged implementation and observed evidence,
not solely on GitHub milestone or issue state.

## Current state

As of 2026-11-16, `main` contains the .NET modular monolith, React frontend,
PostgreSQL migrations, and CI. Authentication and source capture are available
in the browser. The backend preserves sources, validates and reviews extracted
knowledge, generates source-linked retrieval items, persists FSRS state, and
selects/resumes an owner-scoped daily session. The latest scheduling and
selection PRs, #29 and #32, are merged; their backend and frontend CI passed.

The end-to-end learning lifecycle is **not yet functional**: extraction and
retrieval generation default to unavailable providers; the browser has no
knowledge review or review-session flow; and answer evaluation, confirmed
ratings, review logs, and progress reporting are not implemented. Retrieval
item editing/deactivation and user-configurable workload are also outstanding.
No live AI provider may receive user content without explicit owner approval.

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
| 5. Knowledge Extraction & Approval | Validated extraction and review APIs merged; provider unavailable and browser review missing. #34 covers the UI. | Partial |
| 6. Retrieval Item Generation | Validated, source-linked generation API merged; generator unavailable and item editing/deactivation missing. | Partial |
| 7. FSRS Scheduling & Review Selection | FSRS adapter, persisted state, and deterministic owner-scoped selection merged; workload preferences are not yet configurable. | Implemented slice; GitHub milestone open |
| 8. Review Sessions & Answer Evaluation | Session selection/resumption exists; #31 covers fake-backed evaluation, rating, history, and review UI. Live evaluation remains unavailable without provider approval. | Partial |
| Progress & Review History | Basic workload, history, accuracy trends, and missed-concept indicators. | Not started |
| A2UI v1.0 Presentation | Constrained protocol/catalog and React fallback after the core lifecycle works. | Deferred |
| Deployment & Operations | Hosting, secrets, migration release procedure, and necessary operations after cost and plan review. | Not started |

## Next work and dependencies

1. #31 is the next P1 implementation slice. It depends on merged daily
   selection (#30 / PR #32) and uses a fake evaluator in tests with an
   unavailable, fail-closed runtime default. It must not be presented as live
   AI evaluation or a complete production lifecycle.
2. #34 adds the missing source-linked knowledge review UI over existing
   authenticated APIs. It can handle the current unavailable processor without
   waiting for a provider, using mocked API responses in tests.
3. #33 tracks the owner decision on provider, transmitted data, terms, and
   cost. An actual integration is separate work and must not send user data
   until the owner explicitly approves it.
4. Follow with the remaining retrieval-item controls, user workload settings,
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
