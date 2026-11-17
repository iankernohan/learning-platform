# Product and Engineering Roadmap

This roadmap sequences the approved MVP in `spec/product-specification.md` and
`spec/architecture.md`. It is a delivery plan, not a change to product scope or
architecture. Status is based on merged implementation and observed evidence,
not solely on GitHub milestone or issue state.

## Current state

As of 2026-11-17, `main` contains the .NET modular monolith, React frontend,
PostgreSQL migrations, and CI. Authentication, source capture, source-linked
knowledge review and retrieval generation, and review sessions are available
in the browser. The backend preserves sources, validates extracted knowledge
and generated items, persists FSRS state and review history, and selects or
resumes owner-scoped daily sessions. PRs #42–#45 added the knowledge and
retrieval browser flows and gated OpenAI adapters for extraction, generation,
and answer evaluation. The latest CI run on `main` passed both backend and
frontend jobs.

The full learning lifecycle is **not yet available with the default
configuration**: all three model-backed workflows remain unavailable and
fail closed. The selected model is not permission to transmit user content or
activate paid calls. Explicit approval of the transmitted fields and notice,
current terms and provider controls/region, and spend and request/token limits
is still required before live use. See
`spec/ai-provider-data-handling-decision.md`; provider availability and current
account settings must also be verified at activation.

User editing and activation controls for retrieval items, configurable review
workload, and progress indicators beyond review history remain outstanding.
Milestone 6 was reopened because generated-item editing and activation controls
are not implemented; closed issues and milestones are not proof of complete
capability.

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
| 6. Retrieval Item Generation | Validated source-linked generation API/UI and gated adapter merged (#39, #44). User editing and activation controls are next in #46; this GitHub milestone is reopened. | Partial |
| 7. FSRS Scheduling & Review Selection | FSRS adapter, persisted state, and deterministic owner-scoped selection merged; workload preferences are not yet configurable. | Implemented slice; GitHub milestone open |
| 8. Review Sessions & Answer Evaluation | Session selection/resumption, fake-backed evaluation, confirmed ratings, review history, and review UI merged (#31, #36). Gated answer-evaluation adapter merged in #40; live use remains approval-gated. | Implemented with activation gate; GitHub milestone open |
| Progress & Review History | Basic review history exists; workload indicators, accuracy trends, and missed-concept indicators remain. | Partial |
| A2UI v1.0 Presentation | Constrained protocol/catalog and React fallback after the core lifecycle works. | Deferred |
| Deployment & Operations | Hosting, secrets, migration release procedure, and necessary operations after cost and plan review. | Not started |

## Next work and dependencies

1. #46 is the next ready P1 slice: owner-scoped editing and activation controls
   for generated retrieval items. Its prerequisites (#34/PR #42 and #39/PR #44)
   are merged and verified; it needs no provider access, paid inference, or
   production data changes.
2. Follow with configurable review workload, basic progress indicators, and an
   end-to-end test using deterministic fake providers. These should preserve
   owner isolation, existing FSRS state, and append-only review history.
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
