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

Canonical procedural workflows live as reusable skills under `.github/skills/`
(`roadmap-planning`, `issue-implementation`, and `pull-request-review`), exposed
to Antigravity via `.agents/skills.json`. Thin role charters live under
`factory/` and are wired as manual-only custom agents for GitHub Copilot in
`.github/agents/` and for Antigravity in `.agents/agents/`.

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
- `PRODUCT.md` & `DESIGN.md`: workspace product principles and MUI design system tokens aligned with `web/src/theme.ts` (used by dev-time [Impeccable](https://impeccable.style/) checks; see [web/README.md](web/README.md)).
- `spec/`: product and architecture specifications (including [spec/deployment-and-operations.md](spec/deployment-and-operations.md) for the pre-deployment runbook and owner approval gates).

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
`/api/v1` endpoints require an authenticated bearer token. `GET /health` and
`GET /health/ready` are intentionally public, and `GET /api/v1/me` returns only
the validated token subject.

For an offline local authority using HMAC tokens in non-Production environments,
optionally set `Authentication__SigningKey` to a base64-encoded key of at least
32 bytes. Keep that value outside source control. Startup fails closed with
`InvalidOperationException` if `Authentication__SigningKey` is configured when
running in `Production` (`ASPNETCORE_ENVIRONMENT=Production`), ensuring
production always uses asymmetric JWKS discovery from `Authentication__Issuer`.
Integration tests generate their own signing key and configure an isolated test
issuer in memory, so they do not contact Supabase or require production
credentials.

### Operational configuration, health checks, and logging

The API includes non-secret `appsettings.json`, `appsettings.Development.json`,
and `appsettings.Production.json` files under `src/PersonalLearning.Api` with
fail-closed AI workflow defaults (`Enabled: false`) and clean framework log
levels (`Warning` for `Microsoft.AspNetCore`, `Microsoft.EntityFrameworkCore`,
and `System.Net.Http.HttpClient` in base/production config). Never store
credentials, API keys, signing keys, or connection strings in `appsettings*.json`.

- **Production exception handling:** `AddProblemDetails()` and
  `UseExceptionHandler()` return sanitized RFC 7807 `ProblemDetails` (`HTTP 500`,
  `application/problem+json`) for unhandled exceptions in non-Development
  environments without stack traces, connection strings, or raw request content.
- **Reverse-proxy HTTPS and HSTS:** `ForwardedHeaders` (`X-Forwarded-For`,
  `X-Forwarded-Proto`) is enabled with a bounded `ForwardedHeaders__ForwardLimit`
  (default `1`, valid range `1`–`10`). By default only loopback proxies are
  trusted so direct callers cannot spoof forwarded headers. Add explicit proxy
  IPs/CIDRs with `ForwardedHeaders__KnownProxies__<n>` or
  `ForwardedHeaders__KnownNetworks__<n>`, or set
  `ForwardedHeaders__TrustAnyProxy=true` only when the API is unreachable except
  through a trusted platform-managed reverse proxy (such as Render) whose proxy
  IPs are not fixed. `UseHsts()` is enabled in non-Development environments.
- **Health endpoints:**
  - `GET /health` (anonymous liveness): returns `200` with `{"status":"ok"}`
    without touching PostgreSQL.
  - `GET /health/ready` (anonymous database readiness): checks PostgreSQL
    reachability via `CanConnectAsync` with a bounded timeout
    (`HealthChecks__ReadinessTimeoutSeconds`, default `3`, valid range `1`–`30`),
    returning `200` with `{"status":"ready"}` when reachable or `503` with
    `{"status":"unavailable"}` when unreachable or unconfigured—never exposing
    connection strings, SQL, or exception details.
- **OpenAPI specification:** `AddOpenApi()` and `GET /openapi/v1.json` are
  enabled by default in `Development` and disabled (`404`) by default in
  `Production` so internal schema metadata is not exposed unintentionally. Set
  `OpenApi__Enabled=true` (or `false`) to override explicitly; invalid boolean
  values fail closed at startup. The document describes `/api/v1` endpoints
  using explicit request/response DTOs and never exposes EF Core entities.
- **Fail-closed CORS for split-origin static hosting:** `Cors__AllowedOrigins`
  is empty by default, disallowing cross-origin browser requests (`OPTIONS`
  preflight and simple/authenticated requests receive no
  `Access-Control-Allow-Origin` header). Configure exact origins as a
  comma/semicolon-separated list (`Cors__AllowedOrigins`) or indexed array
  (`Cors__AllowedOrigins__0`, `...`) to allow `GET`, `POST`, `PATCH`, `PUT`,
  and `DELETE` with `Authorization` and `Content-Type` headers (without
  `AllowAnyOrigin` or `AllowCredentials`). Startup fails closed with
  `InvalidOperationException` on wildcard `*`, empty entries, malformed URIs,
  origins with paths/queries/fragments/userinfo/trailing slashes, or non-HTTPS
  origins in `Production`. For split-origin static frontend hosting, also set
  `VITE_API_BASE_URL` when building the frontend (see
  [web/README.md](web/README.md)).
- **Sanitized structured operational logging:** At startup, the API logs
  environment name, auth mode (`AsymmetricJwks` vs `LocalSigningKey`), whether
  the database connection is configured, forwarded-header bounds, OpenAPI
  enabled state, configured CORS origin count, and each AI workflow's
  enabled/provider/model state. Handled workflow failures, readiness failures,
  and unhandled server exceptions log only sanitized metadata (workflow name,
  error code, HTTP status, route template, exception type, trace ID)—never API
  keys, signing keys, connection strings, JWTs, raw learning notes, prompts,
  provider responses, or user answers.

### AI provider and model selection

All three AI workflows (`KnowledgeProcessing`, `RetrievalItemGeneration`, and
`ReviewEvaluation`) are disabled and fail-closed by default. When explicitly
enabling a workflow on the API server, you can configure:

- `<Workflow>__Provider` (optional; defaults to `OpenAI`, case-insensitive).
  Only `OpenAI` is currently supported in the runtime API; enabling a workflow
  with an unsupported provider fails closed at startup with
  `InvalidOperationException`.
- `<Workflow>__OpenAI__Model` (optional, or `<Workflow>__Model` when the
  provider-specific key is unset; defaults to `gpt-6-luna`). Model identifiers
  are validated fail-closed at startup (non-empty, at most 100 characters,
  ASCII letters/digits plus `.`, `_`, and `-` only; no whitespace or control
  characters).

Switching to a different provider, or to a model with different
data-handling/retention terms, does not authorize live use by itself: before
enabling live traffic you must update user disclosure and consent
(`ProviderConsentService.CurrentDisclosureVersion`) and re-verify provider terms,
retention, and region/data controls, with synthetic benchmarking remaining
optional at the owner's discretion.

### PWA, Web Push, and scheduled review reminders

The React frontend (`web/`) is an installable Progressive Web App (PWA) with a
Service Worker (`web/public/sw.js`) and opt-in W3C Web Push (VAPID) review
reminders alongside the opt-in Daily Email Digest (`POST /api/v1/internal/reminders/dispatch`).
Push notifications are disabled by default (`WebPush__Enabled=false`), and
automated tests use fake senders without live push traffic or secrets.

To test Web Push locally (never commit real VAPID keys or secrets):

- `WebPush__Enabled=true`
- `WebPush__Subject`: `mailto:` contact URI or `https://` origin URI.
- `WebPush__PublicKey`: 65-byte P-256 uncompressed public key (base64url).
- `WebPush__PrivateKey`: 32-byte P-256 private key (base64url; keep server-only).
- `ReviewReminders__ReviewAppUrl`: absolute HTTPS URL (HTTP allowed only in
  `Development`) to the Review tab (for example, `http://localhost:5173/?tab=review`).
- `ReviewReminders__DispatchSecret`: shared secret sent in the
  `X-Reminder-Dispatch-Secret` header when calling
  `POST /api/v1/internal/reminders/dispatch`.

In production, the owner-approved
[.github/workflows/dispatch-review-reminders.yml](.github/workflows/dispatch-review-reminders.yml)
workflow runs on a multi-time-daily `schedule` (`17 */2 * * *`) and
`workflow_dispatch`, warms up `/health/ready` across Render cold starts, and
triggers `POST /api/v1/internal/reminders/dispatch` (exiting cleanly with a
notice until `REMINDER_API_BASE_URL` / `VITE_API_BASE_URL` and
`REMINDER_DISPATCH_SECRET` are configured). See
[spec/deployment-and-operations.md](spec/deployment-and-operations.md) for
offline VAPID keypair generation, Render and GitHub Actions secret setup,
Supabase RLS SQL for `public.push_subscriptions`, the live iPhone verification
checklist, and rollback steps.

## Knowledge processing

`POST /api/v1/sources/{sourceId}/process` processes an owned source, and
`GET /api/v1/sources/{sourceId}/knowledge` returns its source-linked concepts,
relationships, and review history. Concepts and relationships can be corrected
with `PATCH /api/v1/knowledge/concepts/{id}` and
`PATCH /api/v1/knowledge/relationships/{id}`; each has `/accept`, `/reject`,
and `/clarify` operations. All operations require authentication and enforce
ownership on the server.

Concept corrections accept an optional `applicationEvidence` excerpt, limited
to 1,000 characters and required to be a non-empty, exact substring of that
concept's original source. It is returned with the concept by the knowledge
read endpoint. Invalid excerpts are rejected without changing the concept or
review history. Adding or changing the excerpt is recorded as a user correction
with old and new values and returns the concept to `NeedsReview`; the owner must
accept the corrected concept before retrieval generation can use the excerpt.
Omitting `applicationEvidence` preserves its current value; explicitly sending
`"applicationEvidence": null` clears it and records that change.

The API currently registers an unavailable processor by default, so processing
does not send source material outside the application. An owner-scoped,
versioned consent is required before any configured provider can receive
workflow content. The authenticated consent API exposes
`GET /api/v1/provider-consent`, `POST /api/v1/provider-consent` with explicit
acceptance of the current disclosure version, and
`DELETE /api/v1/provider-consent` to withdraw. Withdrawal is retained as a
timestamped state; consent is never inferred from provider configuration or
frontend state. Missing consent returns 428 and missing provider configuration
returns 503 without a provider call. The frontend shows the provider, workflow
payloads, and retention conditions before processing, with contextual notices
and a withdrawal control. The disclosure explains OpenAI's default up-to-30-day
abuse-monitoring retention and that saved answers/evaluations remain in the
application's append-only review history after withdrawal. Increment
`ProviderConsentService.CurrentDisclosureVersion` when these terms change to
require affected users to consent again.
OpenAI GPT-6 Luna (`gpt-6-luna`) has
been selected as the default configurable model. The owner has approved the
minimized payload boundaries and required user disclosure, and on 2026-11-28
waived further live Luna release-gate benchmarking (`#66` and `#112` closed as
`not planned`). Live user-content processing remains disabled by default and
blocked until the remaining owner checks and explicit approvals in
`spec/provider-activation-readiness.md` are completed. The owner manages costs,
budgets, billing, and spending limits. See
`spec/ai-provider-data-handling-decision.md` and
`spec/provider-activation-readiness.md`. Processing claims
expire after five minutes and can be reclaimed on a later request; attempt IDs
prevent expired workers from persisting results after a newer claim. Concepts
are automatically accepted
only when confidence is at least 0.85, no review flags are present, the complete
definition appears verbatim in its evidence excerpt, and that excerpt is an
exact substring of the original source. All other concepts and all relationships
start in `NeedsReview`. Review history distinguishes system acceptance
(`action: AutoAccept`, `actor: System`) from owner actions (`actor: User`); the
history `userId` identifies the owning account, not the approver for system
events. No hosted provider is enabled by default, and automated tests inject a
deterministic fake processor.

### Gated OpenAI extraction adapter

The OpenAI adapter is an opt-in server-side configuration for knowledge
extraction only. It is not enabled by default, and CI and local development
must continue using the unavailable processor or fake processors; do not make
live calls or use real learning content or credentials for development/tests.
The owner-approved payload is `OriginalContent` only; source ID, subject,
topic, and other metadata are excluded. Before enabling it, confirm the
required user disclosure is in place, verify current `gpt-6-luna` availability,
Responses endpoint terms, retention and region/data controls, and apply
operational limits. Owner-scoped current consent is enforced independently
before each provider call.
Provider selection or these configuration settings alone are not
authorization.

When and only when those checks have been completed, set the following on the
API server. Supply the API key through the hosting platform's secret manager
(or a protected server environment variable), never a checked-in file,
frontend variable, log, or command committed to shell history. Keep
`Enabled=false` and the approval flags false otherwise.

```text
KnowledgeProcessing__Provider=OpenAI
KnowledgeProcessing__OpenAI__Enabled=true
KnowledgeProcessing__OpenAI__Model=gpt-6-luna
KnowledgeProcessing__OpenAI__ApiKey=<server-side secret>
KnowledgeProcessing__OpenAI__DataTransmissionApproved=true
KnowledgeProcessing__OpenAI__ProviderControlsVerified=true
KnowledgeProcessing__OpenAI__MaxInputBytes=32768
KnowledgeProcessing__OpenAI__MaxOutputTokens=4096
KnowledgeProcessing__OpenAI__MaxRequestBytes=131072
KnowledgeProcessing__OpenAI__MaxResponseBytes=131072
KnowledgeProcessing__OpenAI__MaxRequestsPerProcess=100
KnowledgeProcessing__OpenAI__MaxRetries=1
KnowledgeProcessing__OpenAI__RequestTimeoutSeconds=30
```

Activation fails at startup if a required approval, provider-control
acknowledgment, secret, provider selection, model identifier, or bounded limit is
missing, unsupported, or outside its supported range. The adapter sends only the
source text in a JSON-escaped untrusted-data field, uses the fixed OpenAI
Responses endpoint and the configured model (default `gpt-6-luna`), requests
strict JSON Schema output, and sets `store: false`. It does not silently select
another model or endpoint. It limits input and serialized request bytes, output
tokens, response bytes, retries, total request time, and requests per process.
The process request counter resets on restart.
The `ProviderControlsVerified` flag is an operator assertion, not an automatic
check of OpenAI account settings or current terms.

Provider responses are untrusted. Refusals, incomplete/malformed output,
unsupported evidence, timeouts, cancellation, and provider failures are
rejected or surfaced as sanitized failures; the existing local extraction
validator remains authoritative before persistence. Original source content is
not modified. Application telemetry does not include raw provider requests,
responses, or credentials. A local timeout/cancellation cannot guarantee that
a request was not processed remotely, and retries of transient failures may
incur provider charges.
Only transport failures and HTTP 408, 429, or 5xx responses are retried, within
`MaxRetries`; other HTTP failures are returned as a generic provider error
without reading the response body.

## Retrieval item generation

`POST /api/v1/sources/{sourceId}/retrieval-items` generates retrieval items from
the source's accepted concepts. `GET /api/v1/sources/{sourceId}/retrieval-items`
returns its persisted items, and
`GET /api/v1/retrieval-items/{itemId}` returns one owner-scoped item. All routes
require authentication; inaccessible and unknown sources/items return 404.
Owners can update an item's prompt, exercise type, reference answer, and
evaluation rubric with `PATCH /api/v1/retrieval-items/{itemId}`. Text is
required and limited to 2,000 characters for prompts and 4,000 characters for
answers and rubrics; exercise types are Recall, Explanation, Application, and
Connection. The exercise type must match relationship provenance: items with
an approved relationship remain Connection exercises, while other items cannot
be changed to Connection. Edit and status operations return 409 while the item
belongs to an unfinished review session, keeping its question and evaluation
criteria consistent until the session is complete.
`POST /api/v1/retrieval-items/{itemId}/deactivate` and
`POST /api/v1/retrieval-items/{itemId}/reactivate` control whether an item is
eligible for new review sessions. These operations preserve its provenance,
scheduling state, and review history.

The generator contract is version `1.4`. The generator selects an exercise type
and approved concept references only, and must select an accepted relationship
for a Connection item; external providers receive per-request aliases rather
than local concept or relationship IDs. The generator cannot supply free-form
prompt, answer, rubric, or provenance text. The application builds prompts, reference answers, and rubrics from the
currently accepted definitions, explanations, relationships, and application
evidence. Application evidence is sent to generation only for accepted concepts,
and must remain a valid source excerpt. An Application selection without it is
rejected rather than inferred from a generic explanation. Connection items require
an accepted relationship between their linked concepts.
Original source excerpts remain attached as item provenance; Connection items
also retain the accepted relationship ID and its source evidence. Generation
locks the source's concept and relationship rows through persistence so a
concurrent correction or review cannot change the approved snapshot mid-write.
`NeedsReview` and rejected concepts and relationships are never passed to the
generator. Invalid selections or source evidence are rejected with 422, and
generation with no accepted concepts returns 422.

The runtime generator is unavailable by default and returns 503; no source
content is sent to an external provider. Generation is idempotent for an
unchanged approved-concept-and-relationship snapshot, including application
evidence; changed evidence produces a new generation snapshot. Persisted items
remain linked to their source and concept evidence.

### Gated OpenAI retrieval generation

The source-linked browser workflow can list persisted retrieval items and
request generation after knowledge review. The runtime adapter is unavailable
by default. It remains so until the approved payload boundary below and
server-side consent enforcement are in place, provider terms and
region/retention controls are verified, and bounded request/token limits are
applied. The owner has approved the payload boundary and required disclosure.
Provider selection or setting environment variables is not itself authorization. CI
and local development must use fake providers only; do not make live calls or
use real learning content or credentials in tests.

When enabled after those checks and the authenticated owner has current consent,
only accepted concept names, definitions,
explanations, source evidence, optional accepted application evidence, and
accepted relationship type/evidence and their concept links are projected to
the provider. Per-request random aliases replace local concept and relationship
IDs. The complete original source, source/database/account IDs, and other source
metadata are not sent. The browser displays the same transmission boundary.
The model returns only exercise type and aliases; the application resolves those
aliases, validates all references against the approved snapshot, and constructs
prompts, answers, rubrics, and provenance locally before persistence.

Configure the API server only after the required approvals. Keep the feature
disabled and approval flags false otherwise; never expose the key to the
browser, logs, or source control.

```text
RetrievalItemGeneration__Provider=OpenAI
RetrievalItemGeneration__OpenAI__Enabled=true
RetrievalItemGeneration__OpenAI__Model=gpt-6-luna
RetrievalItemGeneration__OpenAI__ApiKey=<server-side secret>
RetrievalItemGeneration__OpenAI__DataTransmissionApproved=true
RetrievalItemGeneration__OpenAI__ProviderControlsVerified=true
RetrievalItemGeneration__OpenAI__MaxInputBytes=32768
RetrievalItemGeneration__OpenAI__MaxOutputTokens=2048
RetrievalItemGeneration__OpenAI__MaxRequestBytes=131072
RetrievalItemGeneration__OpenAI__MaxResponseBytes=131072
RetrievalItemGeneration__OpenAI__MaxRequestsPerProcess=100
RetrievalItemGeneration__OpenAI__MaxRetries=1
RetrievalItemGeneration__OpenAI__RequestTimeoutSeconds=30
```

Activation fails at startup if either approval, the provider-control
acknowledgment, the server-side secret, provider selection, model identifier, or
any bounded limit is missing, unsupported, or outside its supported range. The process request counter resets on restart.
`ProviderControlsVerified` is an operator
assertion, not an automatic check of provider settings or current terms.
Responses are untrusted: unknown aliases, malformed selections, unsupported
types, and ungrounded or stale knowledge are rejected locally. Provider errors
are sanitized and raw source/answer content is not logged. Retried requests may
still incur provider charges.

## FSRS scheduling

The application depends on `ISchedulingEngine` and its owned `SchedulingState`
and `SchedulingRating` types. The Infrastructure adapter uses `Fsrs.Sharp`
2.0.0, explicitly maps Again/Hard/Good/Easy, and supplies review timestamps to
the library. The adapter is deterministic (fuzzing is disabled); its default
desired retention is 90%, configurable with `Scheduling__DesiredRetention`.
FSRS card types are not part of the domain or API contracts.
Confirmed daily-session reviews use the authenticated user's desired retention
from review preferences for the next scheduling state; existing scheduling
states and review-history snapshots are not recalculated when preferences change.
For users without a saved preference, `Scheduling__DesiredRetention` supplies
the effective retention returned by the preferences API and used for reviews;
it defaults to 90%.

Each retrieval item has one row in `retrieval_item_scheduling_states`. The
application-owned state representation persists the card ID, state, learning
step, stability, difficulty, due time, and last-review time. Retrieval
generation initializes that state in the same transaction as the item. The
additive `AddRetrievalItemSchedulingState` migration backfills all existing
retrieval items as `New`, using each item's ID and creation time without
rewriting its source or provenance.

## Daily review sessions

`POST /api/v1/review-sessions/daily` selects a daily review or resumes the
authenticated user's unfinished session. `GET /api/v1/review-sessions/{sessionId}`
returns that session's current question and progress; unknown and other users'
sessions return 404. Both endpoints require authentication. The response includes
the question prompt and exercise type, but not the reference answer.
Session responses also include an `a2ui` array containing an application-built
A2UI v1.0 `createSurface` message. The frontend accepts only the versioned Basic
Catalog subset (`Card`, `Column`, `Text`, `TextField`, `ChoicePicker`, and
`Button`) with the `submitAnswer` and `confirmRating` actions; invalid or
unsupported messages use the regular React review view. The A2UI surface only
controls presentation: authenticated review endpoints remain authoritative.

Selection uses the persisted FSRS due time without changing scheduling state.
Due and overdue items (`Due <= server UTC now`) are presented first, oldest due
time first, up to the owner's configured per-session maximum. Never-reviewed
`New` items may be added up to the configured per-UTC-day maximum across
sessions; repeated starts resume the same selection and do not consume the
limit again. Exercise types are mixed where possible without moving new items
ahead of due items.

`GET` and `PUT /api/v1/review-preferences` read or update the authenticated
owner's settings. Owners without a saved record receive defaults: 10 target
minutes, 20 due items per session, 5 new items per UTC day, and desired
retention from `Scheduling__DesiredRetention` (90% unless configured).
Updates are validated as a whole; accepted ranges are 1–120 target
minutes, 1–100 due items per session, 0–50 new items per UTC day, and 70–99%
desired retention. Preferences are stored in the additive
`AddReviewPreferences` migration. Updating them does not alter an unfinished
session's selected items or rewrite existing scheduling and review history.
Starting when no items are available returns 204. Answer submission and session
advancement are available through `POST /api/v1/review-sessions/{sessionId}/answers`,
which accepts the current
`sessionItemId`, answer, and whether it responds to a purposeful evaluator
follow-up. The API returns concise feedback, source-grounded evidence, and any
suggested rating. At most one follow-up is allowed, and a follow-up answer is
only accepted when the evaluation requests one.

`GET /api/v1/dashboard/progress` returns read-only, owner-scoped aggregates:
source count; non-rejected concept count with accepted and needs-review
(including clarification-requested) counts; active retrieval-item count; due
(`Due <= server UTC now`) and overdue (due before the UTC day start) counts
over active items; four Monday-based UTC weeks of stored evaluator correctness
(`Correct` / evaluated, with reviewed and evaluated counts and a null accuracy
when nothing was evaluated); up to five concepts with the most confirmed
`Again` ratings in the last 30 days (ties by name, then ID); and
`upcomingSchedule` (`nextDueAt` for the earliest active `Due > now`, 24-hour /
7-day / 30-day due counts, and seven UTC-day `dailyForecast` buckets).
Confirmed ratings are never folded into accuracy. `GET /api/v1/review-sessions/due`
also includes `nextDueAt` for the earliest active future item alongside
due counts and topic summaries. Neither endpoint returns source text, answers,
or evaluation payloads, and neither requires a migration.

`POST /api/v1/review-sessions/{sessionId}/confirm` accepts the current
`sessionItemId` and one of `Again`, `Hard`, `Good`, or `Easy`. The user must
confirm or override the advisory suggestion. The server supplies the explicit
review timestamp; it appends the answer, evaluation, confirmed rating, and
resulting scheduling snapshot to the owner-scoped review history while updating
FSRS state and advancing the session in one transaction. Duplicate confirmation
is idempotent, conflicting ratings are rejected, and unfinished items are not
rescheduled. `GET /api/v1/review-sessions/history` returns the authenticated
owner's recent history.

Evaluation is deliberately unavailable in the default runtime. No notes or
answers are sent to an external provider; answer submission returns 503 without
persisting the answer or changing scheduling state until an evaluator is
explicitly configured. Without current owner consent, submission returns 428
before the evaluator is called and does not persist the answer or change the
schedule. Automated tests inject deterministic evaluators. The
additive `AddReviewHistory` migration stores in-progress answers and append-only
confirmed review records; it has not been applied to production.

### Gated OpenAI answer evaluation

The answer evaluator is unavailable by default. Keep it disabled until the
owner-approved active-answer/minimum-context payload and server-side consent
enforcement are in place; current model, Responses endpoint terms, retention
and region/data controls are verified; and bounded operational limits are in
place.
The owner approved a synthetic benchmark and later waived further live Luna
release-gate benchmarking on 2026-11-28 (`#66` and `#112` closed as
`not planned`). Provider selection, the benchmark waiver, or configuration flags
alone are not authorization to transmit user content. Before live use, complete
the owner verification and explicit approval gates in
`spec/provider-activation-readiness.md`, including confirming current account
and endpoint settings; `ProviderControlsVerified` is an operator assertion, not
an automatic check. See `spec/provider-activation-readiness.md` and
`spec/provider-benchmark.md` for the readiness checklist, immutable benchmark
history, fake-only tests, and guarded run instructions.

When and only when those approvals and checks are complete, configure the API
server as follows. Keep the API key in the server's secret manager or protected
environment variable, never in source control, frontend configuration, logs, or
shell history:

```text
ReviewEvaluation__Provider=OpenAI
ReviewEvaluation__OpenAI__Enabled=true
ReviewEvaluation__OpenAI__Model=gpt-6-luna
ReviewEvaluation__OpenAI__ApiKey=<server-side secret>
ReviewEvaluation__OpenAI__DataTransmissionApproved=true
ReviewEvaluation__OpenAI__ProviderControlsVerified=true
ReviewEvaluation__OpenAI__MaxInputBytes=32768
ReviewEvaluation__OpenAI__MaxOutputTokens=2048
ReviewEvaluation__OpenAI__MaxRequestBytes=131072
ReviewEvaluation__OpenAI__MaxResponseBytes=131072
ReviewEvaluation__OpenAI__MaxRequestsPerProcess=100
ReviewEvaluation__OpenAI__MaxRetries=1
ReviewEvaluation__OpenAI__RequestTimeoutSeconds=30
```

Activation fails at startup if either approval acknowledgment, the server-side
key, provider selection, model identifier, or a bounded limit is missing,
unsupported, or outside its supported range. The Responses API request using the
configured model (default `gpt-6-luna`) sends the current question, reference answer,
rubric, approved source evidence, and active answer; a purposeful follow-up also
includes the previous answer and follow-up question. Account, session, retrieval,
and review-history identifiers and other user/session data are not projected.
The request uses strict JSON Schema output and `store: false`, with no tools or
provider conversation state. The application validator remains authoritative
for grounding and contract rules; provider refusals, malformed or invalid
output, timeouts, cancellation, and request failures do not save an answer or
change scheduling. Only transport failures and HTTP 408, 429, or 5xx responses
are retried, within `MaxRetries`; failures are sanitized and raw prompts,
answers, responses, and credentials are not logged. Cancellation or timeout
cannot guarantee the provider did not process a request, and retries may incur
charges. The process request counter resets on restart and is not a monthly
spend cap. User-visible feedback must be an exact approved evidence excerpt;
omission and misconception descriptions must be exact excerpts of their
associated evidence. Unsupported narrative is rejected locally, even when the
response also includes a valid quote. The API renders concise explanatory
feedback deterministically from the validated correctness classification and
grounded omission/misconception excerpts; provider-authored prose is not shown
to the user. For a follow-up, the provider selects an evidence-used excerpt
and the application renders the question from a fixed template; invented
questions and ungrounded excerpts are rejected. Version 1.0 in-progress
follow-up questions are not displayed or accepted after upgrading because
their premises were not validated; the user can still confirm a rating.

## Image text extraction

`GET /api/v1/image-text-extraction/status` reports whether ephemeral image-to-text
extraction is enabled along with `maxImageBytes`, `maxPagesPerBatch`, and
`allowedMimeTypes` (`image/jpeg`, `image/png`, `image/webp`).
`POST /api/v1/image-text-extraction/extract` accepts a `multipart/form-data`
upload (`image`, plus optional `subject`, `topic`, and `highAccuracy`) and
returns normalized Markdown, `warnings`, and `hasIllegibleText`. Uploaded images
are held in memory only for the duration of the request and are never stored in
PostgreSQL, disk, or object storage.

The workflow is disabled by default (`UnavailableImageTextExtractor`, returning
`503`). When explicitly approved and configured on the API server, set:

```text
ImageTextExtraction__Provider=OpenAI
ImageTextExtraction__MaxImageBytes=4194304
ImageTextExtraction__MaxPagesPerBatch=8
ImageTextExtraction__OpenAI__Enabled=true
ImageTextExtraction__OpenAI__Model=gpt-6-luna
ImageTextExtraction__OpenAI__ApiKey=<server-side secret>
ImageTextExtraction__OpenAI__DataTransmissionApproved=true
ImageTextExtraction__OpenAI__ProviderControlsVerified=true
ImageTextExtraction__OpenAI__MaxInputBytes=4194304
ImageTextExtraction__OpenAI__MaxOutputTokens=4096
ImageTextExtraction__OpenAI__MaxRequestBytes=6291456
ImageTextExtraction__OpenAI__MaxResponseBytes=262144
ImageTextExtraction__OpenAI__MaxRequestsPerProcess=100
ImageTextExtraction__OpenAI__MaxRetries=1
ImageTextExtraction__OpenAI__RequestTimeoutSeconds=60
ImageTextExtraction__OpenAI__DefaultReasoningEffort=none
ImageTextExtraction__OpenAI__HighAccuracyReasoningEffort=low
ImageTextExtraction__OpenAI__ImageDetail=high
```

Activation fails closed at startup if required approval flags, provider-control
verification, API key, model identifier, reasoning/detail settings, or bounded
limits are missing or out of range. The adapter calls OpenAI `/v1/responses`
with `store: false`, `input_image` + `input_text`, a lean transcription-only
system prompt (`image-text-extraction-v1`), `reasoning.effort` (`none` by
default, `low` when `highAccuracy=true`), and strict JSON Schema
(`image_text_extraction_v1`). Raw image bytes and extracted text are never
logged.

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
production services. The PostgreSQL-backed source tests use a unique schema in
the configured database and remove it when finished. They are skipped when
`ConnectionStrings__PersonalLearning` is unset; CI starts a disposable
PostgreSQL service and runs them. CI runs both frontend and backend checks on
pull requests and pushes to `main`.

To run only the API authentication integration tests:

```sh
dotnet test tests/PersonalLearning.IntegrationTests
```

To run the PostgreSQL-backed source integration tests locally, start a
disposable database that is bound only to localhost:

```sh
docker run --rm --name learning-platform-postgres-test \
  -e POSTGRES_DB=learning_platform_tests \
  -e POSTGRES_USER=postgres \
  -e POSTGRES_HOST_AUTH_METHOD=trust \
  -p 127.0.0.1:55432:5432 \
  -d postgres:16
until docker exec learning-platform-postgres-test pg_isready -U postgres -d learning_platform_tests; do sleep 1; done
export ConnectionStrings__PersonalLearning='Host=127.0.0.1;Port=55432;Database=learning_platform_tests;Username=postgres'
dotnet test tests/PersonalLearning.IntegrationTests
docker stop learning-platform-postgres-test
```

The source and knowledge-test fixtures create and drop a unique schema for each test. The
database uses trust authentication only inside this disposable local container;
do not use that configuration for a shared or production database.

To run the applications locally, use `dotnet run --project src/PersonalLearning.Api`
from the repository root and `npm run dev` from `web/`.

## API container build

The repository root [Dockerfile](Dockerfile) and [.dockerignore](.dockerignore)
define a reproducible, multi-stage container build for `PersonalLearning.Api`:

- **Pinned .NET 10 base images:** Restores and publishes
  `src/PersonalLearning.Api/PersonalLearning.Api.csproj` on
  `mcr.microsoft.com/dotnet/sdk:10.0`, and copies only the published output into
  `mcr.microsoft.com/dotnet/aspnet:10.0`.
- **Hardened runtime defaults:** Runs as the built-in non-root container user
  (`$APP_UID`), binds `ASPNETCORE_URLS=http://+:8080`, and exposes port `8080`.
  All three AI workflows (`KnowledgeProcessing`, `RetrievalItemGeneration`,
  `ReviewEvaluation`) remain disabled and fail closed by default.
- **Minimal build context:** `.dockerignore` excludes `.env`, `.env.*`, local
  settings overrides, `.git`, `.github`, `.agents`, `factory`, `spec`, `web`,
  `tools`, `tests`, `bin`/`obj`/`TestResults`, and documentation files so no
  secrets or unrelated workspace files enter the image.

Build and smoke-test the container locally with a non-secret test configuration:

```sh
docker build -t personal-learning-api:local .
docker run --rm -p 127.0.0.1:8080:8080 \
  -e ASPNETCORE_ENVIRONMENT=Production \
  -e Authentication__Issuer=https://supabase.example.test/auth/v1 \
  -e Authentication__Audience=authenticated \
  personal-learning-api:local
```

With that configuration, `GET http://127.0.0.1:8080/health` returns `200`
(`{"status":"ok"}`), `GET http://127.0.0.1:8080/health/ready` returns `503`
(`{"status":"unavailable"}`) until `ConnectionStrings__PersonalLearning`
points to a reachable PostgreSQL database, and startup logs confirm all three
AI workflows are `Enabled=False, Provider=Unavailable`. CI runs this container
build and smoke check on every pull request and push to `main`.

## Migration safety

EF Core uses the PostgreSQL provider and an Infrastructure-owned
`LearningDbContext`. The `InitialLearningSources` migration creates the
`learning_sources` table and its user-scoped pagination index. The additive
`AddKnowledgeProcessing` migration adds processing metadata and tables for
concepts, typed relationships, and append-only review events without changing
original source content. The additive `AddRetrievalItems` migration adds
source-linked retrieval items, concept/provenance links, and a uniqueness
constraint for generation retries. The additive
`AddRetrievalItemRelationshipProvenance` migration stores selected relationship
IDs and their source evidence for Connection exercises. The additive
`AddKnowledgeConceptApplicationEvidence` migration adds the nullable, bounded
application-evidence excerpt to concepts. The additive
`AddRetrievalItemSchedulingState` migration creates per-item FSRS state and
backfills existing retrieval items as `New`; it does not alter source or
provenance data. The additive `AddReviewSessions` migration creates owner-scoped
session and session-item tables for persisted selection and presentation state;
it does not alter retrieval items, source provenance, or scheduling state. The
additive `AddReviewHistory` migration adds in-progress evaluation storage and
append-only `review_logs`. The additive `AddReviewPreferences` migration adds
per-owner workload and desired-retention settings. The
migration `AddProviderConsent` adds a per-owner current disclosure version,
grant time, and nullable withdrawal time. It does not update or delete sources,
knowledge, retrieval items, schedules, or review history. Its down migration
drops only the consent table and would remove these choices. For a non-destructive
application rollback, revert the application while leaving this additive
migration in place. If database rollback is necessary, export and preserve the
consent rows first and restore them before re-enabling provider workflows. The
additive `AddReviewSessionItemFollowUpTurns`, `AddReviewReminders`,
`AddPushSubscriptionsAndPreferences`, and `AddReviewReminderDispatchChannel`
migrations add conversational follow-up history, idempotent multi-channel
(`email` / `push`) reminder dispatch tracking (`review_reminder_dispatches`), and
Web Push device subscriptions (`push_subscriptions`). The
migrations and model snapshot are committed under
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

To inspect the full idempotent release SQL script (used for reviewing all
migrations up to the current model snapshot) and verify it before applying:

```sh
dotnet ef migrations list --project src/PersonalLearning.Infrastructure --startup-project src/PersonalLearning.Infrastructure
dotnet ef migrations script --idempotent --project src/PersonalLearning.Infrastructure --startup-project src/PersonalLearning.Infrastructure --output /tmp/learning-migrations.sql
```

On every pull request and push to `main`, CI generates the `--idempotent` SQL
script and executes it **twice** (`psql -v ON_ERROR_STOP=1`) against a fresh
disposable PostgreSQL 16 database to verify release-script validity and
idempotency without touching production.

For an existing development database, you can also inspect a range with `FROM`
and `TO` migration names (see `dotnet ef migrations script --help`) and review
the exact pending SQL. Verify the database target, backup and rollback plan, and
any potential data loss before applying. Ask for approval before destructive
data changes. Only after review, apply it to the explicitly configured
local/development database:

```sh
dotnet ef database update --project src/PersonalLearning.Infrastructure --startup-project src/PersonalLearning.Infrastructure
```

Do not edit applied migrations or assume that a down migration safely restores
data. Plan and review a corrective migration or restoration from backup when
rollback is necessary. Production migration application requires explicit
human approval; this foundation does not apply or deploy migrations.

## Supabase PostgreSQL RLS defense-in-depth

### Schema inventory and PostgREST exposure

All EF Core migrations create tables in PostgreSQL's default `public` schema:

- **Owner-scoped domain tables (with `UserId text`):** `learning_sources`,
  `knowledge_concepts`, `knowledge_relationships`, `knowledge_review_events`,
  `retrieval_items`, `review_sessions`, `review_session_items`, `review_logs`,
  `review_preferences`, `review_reminder_dispatches`, `push_subscriptions`, and
  `provider_consents`.
- **Child/join tables (without a direct `UserId` column; scoped via foreign keys):**
  `retrieval_item_concepts` and `retrieval_item_scheduling_states`.
- **EF Core metadata table:** `__EFMigrationsHistory`.

In Supabase, PostgREST (`/rest/v1/*`) exposes tables in the `public` schema by
default to the `anon` and `authenticated` database roles. Because the browser
frontend intentionally embeds `VITE_SUPABASE_URL` and `VITE_SUPABASE_ANON_KEY`
for Supabase Auth sign-in (`web/src/auth.ts`)—and **never** calls PostgREST for
domain data—leaving `public` tables without Row Level Security (RLS) would allow
any caller holding the public anon key or a signed-in JWT to read or mutate
tables directly through PostgREST, bypassing `PersonalLearning.Api`'s `UserId`
ownership checks, append-only history invariants, and AI consent gates.

### Compatibility analysis and recommended non-destructive lockdown

1. **Deny-all default for PostgREST (`anon` / `authenticated`), API-enforced ownership:**
   `PersonalLearning.Api` connects directly to PostgreSQL via
   `ConnectionStrings__PersonalLearning` and enforces `UserId == ICurrentUser.Subject`
   server-side on every endpoint. Furthermore, `UserId` is stored as `text`
   (matching the validated JWT `sub` string) rather than `uuid`, and
   `retrieval_item_concepts`, `retrieval_item_scheduling_states`, and
   `__EFMigrationsHistory` do not carry a `UserId` column. Therefore, enabling
   RLS with **no permissive `anon` or `authenticated` policies** (default-deny)
   is cleaner and safer than maintaining `auth.uid()` PostgREST policies that
   the frontend never uses.
2. **Recommended non-destructive SQL lockdown (to apply under owner-gated
   production hardening / Gate O5):**
   Enable RLS on all 15 `public` tables (without `FORCE ROW LEVEL SECURITY` if
   the backend connects as table owner) and revoke direct `anon` and
   `authenticated` table privileges:

   ```sql
   ALTER TABLE public."__EFMigrationsHistory" ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.learning_sources ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.knowledge_concepts ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.knowledge_relationships ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.knowledge_review_events ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.retrieval_items ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.retrieval_item_concepts ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.retrieval_item_scheduling_states ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.review_sessions ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.review_session_items ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.review_logs ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.review_preferences ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.review_reminder_dispatches ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.push_subscriptions ENABLE ROW LEVEL SECURITY;
   ALTER TABLE public.provider_consents ENABLE ROW LEVEL SECURITY;

   REVOKE ALL ON TABLE
     public."__EFMigrationsHistory",
     public.learning_sources,
     public.knowledge_concepts,
     public.knowledge_relationships,
     public.knowledge_review_events,
     public.retrieval_items,
     public.retrieval_item_concepts,
     public.retrieval_item_scheduling_states,
     public.review_sessions,
     public.review_session_items,
     public.review_logs,
     public.review_preferences,
     public.review_reminder_dispatches,
     public.push_subscriptions,
     public.provider_consents
   FROM anon, authenticated;
   ```

   As additional defense in depth when PostgREST is unused, also remove `public`
   from PostgREST's **Exposed schemas** in Supabase Project Settings → API and
   review `ALTER DEFAULT PRIVILEGES` for future tables.
3. **Backend Postgres role verification:**
   - Connecting as Supabase's `postgres` role (which has `BYPASSRLS` and owns
     EF Core-created tables) continues to work without policy overhead as long
     as `FORCE ROW LEVEL SECURITY` is not set.
   - If a separate least-privilege backend role is provisioned without
     `BYPASSRLS` or table ownership, grant it explicit schema/table privileges
     and either `BYPASSRLS` (if supported) or explicit backend-role RLS policies,
     and verify it against a disposable/staging Supabase database before
     production cutover so default-deny RLS does not block the API.
4. **Migration trade-off (standard PostgreSQL CI vs. Supabase roles):**
   Standard `postgres:16` instances used in local Docker and CI do not define
   Supabase's `anon` or `authenticated` roles, so an unguarded
   `REVOKE ... FROM anon, authenticated` in an EF Core migration would fail CI.
   If the owner chooses in M11-4 ([spec/deployment-and-operations.md](spec/deployment-and-operations.md)) to track
   RLS inside an additive EF Core migration rather than a Supabase post-migration
   script, emit `ALTER TABLE public.<table> ENABLE ROW LEVEL SECURITY;` directly
   (valid in standard PostgreSQL) and guard role revocations with
   `IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname IN ('anon', 'authenticated'))`,
   and include the same step for every future migration that adds a `public`
   table. No production database or schema changes are applied by this baseline.

