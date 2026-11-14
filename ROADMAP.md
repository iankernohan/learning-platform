# Product and Engineering Roadmap

This roadmap sequences the approved MVP in `spec/product-specification.md` and
`spec/architecture.md`. It is a delivery plan, not a change to product scope or
architecture. Milestones beyond the foundation are planned and may be refined
as implementation evidence becomes available.

## Current state

- Repository contains product/architecture specifications and agent guidance;
  no application projects, tests, CI workflows, database migrations, milestones,
  or issues existed at planning time.
- Default branch: `main`; the only branch and recent history were inspected.
- Available local tools: .NET SDK 10.0.403, Node.js 26.12.1, npm 11.20.0,
  Git 2.51.1, and GitHub CLI 2.103.3.
- Milestone 1 is tracked in the GitHub [Repository & Solution
  Foundation](https://github.com/iankernohan/learning-platform/milestone/1)
  milestone. Its issues are:
  - [#1 Scaffold the React frontend and frontend test runner](https://github.com/iankernohan/learning-platform/issues/1)
  - [#2 Scaffold the .NET solution and deterministic test projects](https://github.com/iankernohan/learning-platform/issues/2)
  - [#3 Establish the PostgreSQL and EF Core migration workflow](https://github.com/iankernohan/learning-platform/issues/3)
  - [#4 Validate and record the .NET FSRS library choice](https://github.com/iankernohan/learning-platform/issues/4)
  - [#5 Add CI quality gates and contributor setup documentation](https://github.com/iankernohan/learning-platform/issues/5)

## Proposed repository layout

```text
src/
  PersonalLearning.Api/
  PersonalLearning.Application/
  PersonalLearning.Domain/
  PersonalLearning.Infrastructure/
tests/
  PersonalLearning.UnitTests/
  PersonalLearning.IntegrationTests/
web/
  # React, Vite, TypeScript, and MUI
```

Keep this a pragmatic modular monolith. Create only the projects needed for
meaningful boundaries; do not add a separate runtime, service, or speculative
infrastructure. The API owns business logic, authorization, orchestration, and
persistence. The frontend calls versioned REST endpoints and never owns
authorization decisions.

## Milestones

| Milestone | Outcome | Status |
| --- | --- | --- |
| 1. Repository & Solution Foundation | Buildable backend and frontend skeletons, deterministic test projects, migration workflow, CI, and contributor setup. No product workflows or A2UI implementation. | Planned |
| 2. Identity & Protected API | Supabase Auth integration, authenticated API boundaries, user ownership enforcement, and cross-user denial tests. | Planned |
| 3. Source Capture & Persistence | Capture free-form learning material and optional metadata; persist the original before processing and preserve provenance. | Planned |
| 4. Knowledge Extraction & Approval | Provider abstraction, validated extraction, processing status/failures, selective approval, and correction/provenance history. | Planned |
| 5. Retrieval Item Generation | Generate editable, source-linked recall, explanation, application, and connection items from approved knowledge; validate and avoid duplicates. | Planned |
| 6. FSRS Scheduling & Review Selection | Add the scheduling adapter and per-item state; deterministic daily selection honors due/new-item limits and keeps unfinished items due. | Planned |
| 7. Review Sessions & Answer Evaluation | Resumable one-question-at-a-time sessions, grounded evaluation, user-confirmed ratings, append-only review logs, and FSRS updates. | Planned |
| 8. Progress & Review History | Basic captured-concept/item counts, due/overdue workload, history, accuracy trends, and frequently missed concepts. | Planned |
| 9. A2UI v1.0 Presentation | Add the protocol as a constrained presentation layer after core workflows work; retain standard React fallback. | Planned |
| 10. Deployment & Operations | Configure hosting and secrets, health/operational behavior, migration release procedure, and scheduled work only where demonstrated necessary. Verify plans, limits, and cost before selecting deployment services. | Planned |

### Milestone 1: Repository & Solution Foundation

**Goal:** establish a buildable, testable project baseline without implementing
authentication, learning workflows, model calls, scheduling, or A2UI.

The GitHub milestone contains the scoped implementation issues. Its exit
criteria are:

- The .NET solution and React frontend restore and build using documented
  commands.
- Unit and integration test projects exist and run without paid model calls.
- Formatting/lint checks and builds/tests run in CI for pull requests.
- EF Core migration generation and local PostgreSQL application are documented
  and source-controlled; no production database is changed.
- `.env.example` contains variable names only, and the setup guide does not
  require secrets to build or test.
- FSRS selection is recorded only after a small compatibility/parity check.
- A2UI is not installed or implemented in this milestone.

**Expected validation commands (after scaffolding):**

```sh
dotnet restore
dotnet format --verify-no-changes
dotnet build --no-restore
dotnet test --no-build
cd web
npm ci
npm run lint
npm test -- --run
npm run build
```

Use the installed .NET 10 SDK. The installed Node 26 is a Current release, not
the preferred reproducible CI baseline; use a supported Node LTS (currently
Node 24) for CI and document the expected local versions. CI must not depend on
paid AI inference or production credentials.

## Foundation technical recommendations

### FSRS

Evaluate the maintained .NET packages before adding a runtime dependency:

- [`Fsrs.Sharp` 2.0.0](https://www.nuget.org/packages/Fsrs.Sharp/2.0.0):
  MIT, targets `net8.0`, describes FSRS-6 and review-for-review verification
  against `py-fsrs` 6.3.2; its repository had a September 2026 commit at review.
- [`FSRS.Core` 1.0.7](https://www.nuget.org/packages/FSRS.Core/1.0.7):
  MIT, targets `net8.0`, and brings a
  `Microsoft.Extensions.DependencyInjection.Abstractions` 9.0.5 dependency;
  its repository's latest commit was February 2026 at review.

`Fsrs.Sharp` is the current lead candidate because of the reported parity
coverage and more recent repository activity, and its .NET 8 target is
compatible with the proposed .NET 10 application. Before adopting it, verify
API suitability, persisted-state round trips, cancellation/serialization needs,
and deterministic golden-vector behavior in an adapter test. Keep library types
behind `ISchedulingEngine`; do not implement FSRS equations in this repository.
This is a recommendation to validate, not an irrevocable dependency decision.

### A2UI

The official [`@a2ui/react`](https://www.npmjs.com/package/@a2ui/react) and
[`@a2ui/web_core`](https://www.npmjs.com/package/@a2ui/web_core) packages
document support for protocol v1.0, including custom component catalogs. When
Milestone 9 is reached, use these packages with a versioned allowlisted catalog
mapped to MUI components. Validate protocol messages and supported actions;
never execute generated code, HTML, or arbitrary CSS. Keep ordinary React UI as
the fallback. Do not add these packages before the core workflows are stable.

### Persistence, CI, and testing

- Keep EF Core migrations in source control. Add the first domain schema
  migration when the initial domain records are defined; generate and apply it
  against a local/development PostgreSQL database first. Do not apply a
  migration to production without explicit approval.
- Keep provider-specific EF Core, Supabase, and AI client details in
  Infrastructure. Use environment-based configuration and commit only
  placeholder variable names in `.env.example`.
- CI should restore, format-check, build, and test the .NET solution and run
  frontend install, lint, test, and production build checks. Use disposable
  PostgreSQL only when integration tests need it; do not require a paid
  provider.
- Use fake AI providers and deterministic fixtures. Add ownership tests with
  the authentication/API milestone, not as a substitute for backend checks.

## Decisions and approval gates

- The architecture and product scope are unchanged by this roadmap.
- Select an LLM vendor, hosting provider, and recurring-cost plan only after
  reviewing current terms, limits, and data handling; seek human approval
  before introducing a paid provider or a new integration that receives user
  learning material.
- Supabase Auth and PostgreSQL, .NET, React/Vite/TypeScript/MUI, EF Core, and
  the modular-monolith boundary remain the approved direction.
- A2UI remains deferred until the end-to-end capture and review lifecycle is
  functional.
