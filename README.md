# Personal Learning & Retention Platform

See [ROADMAP.md](ROADMAP.md) for the MVP delivery sequence and foundation plan.

## Manual development cycle

The human owner starts each agent session explicitly:

1. Select **Orchestrator** and prompt: "Plan the next work." It evaluates the
   implementation and backlog, creates or updates issues as needed, and marks
   at most one verified ready issue with `factory:ready`.
2. Assign Copilot to that issue and select **Developer**. The assigned issue
   supplies the task; no additional prompt is needed.
3. After the Developer opens a PR, select **Reviewer** and provide its URL.
   The Reviewer publishes findings and an explicit result on the PR.
4. If changes are requested, decide whether to start another **Developer**
   session: "Address the review findings on PR #P for issue #N only; update the
   PR and report verification." Then start **Reviewer** again to review the
   updated diff by supplying its URL.
5. The human owner decides whether to approve and merge. After merging, invoke
   **Orchestrator** again to select the next issue.

These are instructions, not GitHub-enforced access controls. Use appropriate
repository permissions and branch protection to enforce approval and merge
restrictions. The readiness label is not a lock. Existing CI checks remain
separate from this manual agent handoff.

## Prerequisites

- .NET 10 SDK (10.0.100 or later in the 10.0 line; `global.json` selects the latest installed feature band).
- Node.js 26 LTS, 26.13.0 or later within 26.x, and npm. `web/.nvmrc` selects 26.13.1 for nvm users.

## Project layout

- `src/PersonalLearning.Api`: ASP.NET Core host and composition root.
- `src/PersonalLearning.Application`: application use cases.
- `src/PersonalLearning.Domain`: framework-independent domain code.
- `src/PersonalLearning.Infrastructure`: external and persistence adapters.
- `tests/`: backend unit and integration test projects.
- `web/`: React frontend; see [web/README.md](web/README.md).
- `spec/`: product and architecture specifications.

## Environment setup

The current foundations require no credentials, database, or AI service. The
optional [.env.example](.env.example) lists the supported ASP.NET Core
environment setting without secrets. Copy it to `.env` if useful; `.env` is
gitignored and is not loaded automatically by either project. Set any needed
variables in your shell or local tooling instead. Never commit credentials or
real learning material.

## Checks

From the repository root, run the same backend checks as CI:

```sh
dotnet restore
dotnet format --verify-no-changes --no-restore
dotnet build --no-restore
dotnet test --no-build --no-restore
```

From `web/`, run the same frontend checks as CI:

```sh
npm ci
npm run lint
npm test -- --run
npm run build
```

The frontend build type-checks TypeScript before building. The current backend
tests are deterministic runner-wiring smoke tests; no paid model calls or
production services are used. CI runs both sets of checks on pull requests and
pushes to `main`.

To run the applications locally, use `dotnet run --project src/PersonalLearning.Api`
from the repository root and `npm run dev` from `web/`.

## Migration safety

There are no database migrations to apply in the current foundation. When
migrations are introduced, review them before applying them and use only a
local or disposable development database. Ask for approval before destructive
data changes. Production migration and deployment are not part of this milestone.
