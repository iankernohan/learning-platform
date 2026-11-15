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

The solution requires no credentials, database, or AI service to build or test.
The optional [.env.example](.env.example) lists environment variable names
without secrets. Copy it to `.env` if useful; `.env` is gitignored and is not
loaded automatically by either project. Set any needed variables in your shell
or local tooling instead. Never commit credentials or real learning material.

### API authentication

The API requires `Authentication__Issuer` and `Authentication__Audience` at
startup. Set them to the Supabase project's Auth issuer URL
(`https://<project-ref>.supabase.co/auth/v1`) and its access-token audience
(normally `authenticated`). Production validation discovers public signing keys
from the configured HTTPS issuer's JWKS endpoint; it does not fetch or accept
the project's shared signing secret. Configure Supabase Auth to issue tokens
with an asymmetric signing key before using this API, and verify that access
tokens use that key's algorithm and `kid` is published in the issuer's JWKS.
Legacy HS256/shared-secret tokens are not supported by this production
configuration and will be rejected. Do not copy a Supabase shared secret into
`Authentication__SigningKey`: that optional setting is only for a controlled,
offline local authority. Changing a project's signing algorithm can affect
other clients, so coordinate and obtain owner approval before changing it.
`/api/v1` endpoints require an authenticated bearer token. `GET /health` is
intentionally public, and `GET /api/v1/me` returns only the validated token
subject.

For an offline local authority using HMAC tokens, optionally set
`Authentication__SigningKey` to a base64-encoded key of at least 32 bytes. Keep
that value outside source control. Integration tests generate their own signing
key and configure an isolated test issuer in memory, so they do not contact
Supabase or require production credentials.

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

The frontend build type-checks TypeScript before building. Backend integration
tests are deterministic and do not use paid model calls, live Supabase, or
production services. CI runs both sets of checks on pull requests and pushes to
`main`.

To run only the API authentication integration tests:

```sh
dotnet test tests/PersonalLearning.IntegrationTests
```

To run the applications locally, use `dotnet run --project src/PersonalLearning.Api`
from the repository root and `npm run dev` from `web/`.

## Migration safety

EF Core uses the PostgreSQL provider and an Infrastructure-owned
`LearningDbContext`. No domain records or migrations exist yet: create the
first **non-empty** migration when the first records are defined, not an empty
baseline. Commit generated migrations and the model snapshot under
`src/PersonalLearning.Infrastructure/Persistence/Migrations`.

From the repository root, restore the pinned EF tool and set
`ConnectionStrings__PersonalLearning` in your shell to an Npgsql connection
string for a local or disposable development PostgreSQL database. The API uses
the same variable when the context is resolved. Do not commit the value.
Discovery and migration generation only need a syntactically valid connection
string; applying migrations requires a reachable database and suitable
permissions.

```sh
dotnet restore
dotnet tool restore
dotnet ef dbcontext list --project src/PersonalLearning.Infrastructure --startup-project src/PersonalLearning.Infrastructure
dotnet ef dbcontext info --project src/PersonalLearning.Infrastructure --startup-project src/PersonalLearning.Infrastructure
```

Once domain records have been added to the context, generate a descriptive
migration, inspect all generated files and the SQL, and commit the files:

```sh
dotnet ef migrations add InitialLearningRecords --project src/PersonalLearning.Infrastructure --startup-project src/PersonalLearning.Infrastructure --output-dir Persistence/Migrations
dotnet ef migrations script --project src/PersonalLearning.Infrastructure --startup-project src/PersonalLearning.Infrastructure --output /tmp/learning-migrations.sql
```

The script contains SQL from the initial migration through the latest; for an
existing database, specify appropriate `FROM` and `TO` migration names (see
`dotnet ef migrations script --help`) and review the exact pending SQL. Check
the database target, backup and rollback plan, and any potential data loss
before applying. Ask for approval before destructive data changes. Only after
review, apply to the local/development database:

```sh
dotnet ef database update --project src/PersonalLearning.Infrastructure --startup-project src/PersonalLearning.Infrastructure
```

Do not edit applied migrations or assume that a down migration safely restores
data. Plan and review a corrective migration or restoration from backup when
rollback is necessary. Production migration application requires explicit
human approval; this foundation does not apply or deploy migrations.
