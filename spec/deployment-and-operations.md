# Deployment Architecture, Hosting Verification, and Production Release/Rollback Runbook

**Document status:** **NOT AUTHORIZED FOR PRODUCTION EXECUTION (PREPARED FOR OWNER REVIEW)**  
**Related issues:** [#121](https://github.com/iankernohan/learning-platform/issues/121) (Milestone 11: M11-4), [#152](https://github.com/iankernohan/learning-platform/issues/152) (Milestone 13: M13-5)  
**Cross-referenced gates:** [`spec/provider-activation-readiness.md`](provider-activation-readiness.md) (Gate O5), [`spec/architecture.md`](architecture.md) (§3, §11, §14)

> **Scope & Authorization Boundary:**  
> This document is the pre-deployment operational blueprint, hosting verification checklist, and release/rollback runbook. It does **not** commit to a paid hosting plan, create cloud accounts, provision secrets, apply database migrations to production, deploy the application, or activate any AI provider. Each of those actions requires separate, explicit human owner authorization in Section 7.
>
> **Cost & Billing Boundary (`AGENTS.md` §3):**  
> The human owner manages costs, budgets, billing, and spending limits. Agents must not investigate or enforce them as task prerequisites. Where a hosting tier or plan requires recurring spend, it is flagged for explicit owner approval without imposing cost checks as agent gates.

---

## 1. Hosting Topology & Technical Constraints

Per `spec/architecture.md` §3 and the owner's `2026-11-29` baseline hosting direction recorded in `spec/provider-activation-readiness.md`, the initial target topology consists of three components:

1. **Static Frontend Host:** React + Vite + TypeScript + MUI bundle built from `web/` (for example, GitHub Pages or an equivalent static host).
2. **Containerized API Host:** `PersonalLearning.Api` built from the root `Dockerfile` (`mcr.microsoft.com/dotnet/aspnet:10.0`, non-root `$APP_UID`, listening on `ASPNETCORE_URLS=http://+:8080`, port `8080`) on Render or an equivalent container host.
3. **Managed PostgreSQL & Auth:** Supabase PostgreSQL and Supabase Auth (asymmetric JWKS discovery).

### 1.1 Same-Origin Reverse Proxy vs. Split-Origin Static Hosting

The codebase supports both hosting patterns without code changes:

| Dimension | Same-Origin Reverse Proxy | Split-Origin Static Hosting (Baseline: GitHub Pages + Render) |
| --- | --- | --- |
| **Frontend `VITE_API_BASE_URL`** | **Unset** (`web/.env.example`). `web/src/apiBase.ts` defaults to relative `/api/v1` requests on the browser origin. | **Set** at build time to the exact HTTPS API origin (e.g., `https://api.example.com`; trailing slashes are trimmed). Non-HTTPS origins (except `http://localhost` / `http://127.0.0.1`) and origins with paths/queries/credentials fail safely before issuing requests. |
| **Backend `Cors__AllowedOrigins`** | **Unset / empty** (`[]`). Cross-origin browser requests remain disallowed (`OperationalConfiguration.ParseCorsSettings`). | **Set** to the exact HTTPS frontend origin(s) via `Cors__AllowedOrigins` (comma/semicolon-separated) or `Cors__AllowedOrigins__0`, etc. Allows `GET`, `POST`, `PATCH`, `PUT`, `DELETE` with `Authorization` and `Content-Type` headers (no `AllowAnyOrigin` or `AllowCredentials`). Wildcards (`*`), paths/queries/fragments/userinfo, trailing slashes, and non-HTTPS origins in `Production` fail closed at startup with `InvalidOperationException`. |
| **TLS & Proxy Requirement** | Reverse proxy terminates TLS and routes `/api/*` to the API container on the same origin. | Static host and API host terminate TLS independently on their respective HTTPS origins. |
| **Trade-offs** | Zero CORS preflight overhead; requires a reverse proxy capable of routing both static assets and `/api/*`. | Matches GitHub Pages + Render directly; requires matching `VITE_API_BASE_URL` and `Cors__AllowedOrigins` at build/deploy time. |

### 1.2 Technical Operational Limits to Verify Before Committing to a Host

Do **not** assume unverified vendor plan limits or free-tier always-on behavior (`spec/architecture.md` §3, §14). Before selecting or provisioning a hosting tier, the owner must verify the following technical constraints directly against the chosen provider's current documentation:

1. **Cold-start & sleep behavior:** Verify whether the chosen container plan sleeps after inactivity and what cold-start latency occurs on the first `GET /health`, `GET /health/ready`, or `/api/v1/*` request. Note that in-memory per-process AI counters (`MaxRequestsPerProcess`) reset on container sleep/restart and are not durable spend caps.
2. **Request & proxy timeouts:** Verify the host's HTTP ingress timeout accommodates normal API and AI calls (baseline `RequestTimeoutSeconds=30`, bounded `1`–`60` seconds; `HealthChecks__ReadinessTimeoutSeconds=3`, bounded `1`–`30` seconds).
3. **Reverse-proxy `X-Forwarded-*` headers & TLS termination:**
   - `Program.cs` calls `app.UseForwardedHeaders()` configured by `OperationalConfiguration.ParseForwardedHeadersSettings`:
     - `ForwardedHeaders__ForwardLimit`: `1`–`10` (default `1`).
     - `ForwardedHeaders__TrustAnyProxy`: defaults to `false` (only loopback proxies trusted). Set to `true` **only** when the API container is unreachable except through a trusted platform-managed reverse proxy whose internal proxy IPs are not fixed (such as Render), or configure explicit `ForwardedHeaders__KnownProxies__<n>` / `ForwardedHeaders__KnownNetworks__<n>` entries.
   - `app.UseHsts()` is enabled in non-Development environments (`!app.Environment.IsDevelopment()`). Ensure the platform terminates TLS externally and forwards `X-Forwarded-Proto: https`.
4. **Log-body hygiene (privacy boundary):**
   - `PersonalLearning.Api` logs only sanitized operational metadata via `OperationalLogging` and `SanitizedExceptionHandler` (`EventId` `1000`–`1006`: environment, auth mode, workflow enabled/provider/model, readiness reason, route template, status code, exception type, trace ID) and sets `Microsoft.AspNetCore`, `Microsoft.EntityFrameworkCore`, and `System.Net.Http.HttpClient` log levels to `Warning` in `appsettings.json` / `appsettings.Production.json`.
   - Before go-live, verify that the **hosting platform and reverse proxy** do not log HTTP request/response bodies, `Authorization` headers, or query strings containing user data.
5. **Supabase PostgreSQL connection pooling & EF Core compatibility:**
   - `PersonalLearning.Api` uses Npgsql + EF Core (`LearningDbContext`) and `GET /health/ready` executes `Database.CanConnectAsync`.
   - Verify whether the Supabase connection string targets **Session-mode pooling** (port `5432` / Supavisor session mode or direct IPv6/IPv4) versus **Transaction-mode pooling** (port `6543`). Transaction-mode poolers can interfere with Npgsql prepared statements and EF Core migration advisory locks; use a **direct or session-mode** connection for `dotnet ef` migrations and verify Npgsql pooler compatibility (e.g., `No Reset On Close` / multiplexing settings if using transaction mode) before cutover.

---

## 2. Scheduled Worker Assessment (`spec/architecture.md` §11)

**Assessment:** **No always-on background worker is required for initial MVP launch; proactive review reminders use an owner-approved GitHub Actions schedule.**

Rationale verified in the current codebase:
1. **On-demand daily review selection:** `POST /api/v1/review-sessions/daily` (`ReviewSessionService`) selects due/overdue and new retrieval items on demand from persisted `retrieval_item_scheduling_states` and `review_preferences` without requiring a pre-computed batch job.
2. **Lazy recovery of expired processing claims:** Knowledge-processing claims in `KnowledgeProcessingService` expire after 5 minutes and are reclaimed lazily on subsequent `POST /api/v1/sources/{sourceId}/process` requests; attempt IDs prevent stale workers from overwriting newer claims.
3. **No background LLM traffic:** Keeping background jobs free of AI calls avoids unprompted outbound model traffic and reduces operational surface area (`spec/architecture.md` §11).

**Supported proactive reminder scheduling (Owner Decisions D4, `#137`; D6, `#148`–`#152`; D7c, `#169`):**
- Opt-in FSRS Due-Time Recall Email and W3C Web Push (VAPID) reminders are triggered via `POST /api/v1/internal/reminders/dispatch` (authenticated with `X-Reminder-Dispatch-Secret` against `ReviewReminders__DispatchSecret`).
- Both channels remain disabled by default (`ReviewReminders__Enabled=false`, `WebPush__Enabled=false`), enforce active local hours and overnight quiet hours (`ReminderHourLocal` through `21:59`, or the `ReminderHourLocal` hour if configured `>= 22`), stay silent when `TotalDueCount == 0`, and use per-user, local-day, channel (`email` / `push`), and `LatestDueAtNotified` watermark deduplication in `review_reminder_dispatches`.
- When enabled and provisioned by the owner, the owner-approved [`.github/workflows/dispatch-review-reminders.yml`](../.github/workflows/dispatch-review-reminders.yml) workflow runs on `schedule` (`17 * * * *`) and `workflow_dispatch`, warms up `/health/ready` across Render free-tier cold starts, and triggers `POST /api/v1/internal/reminders/dispatch` without storing or logging raw notes or answers.
- Other future triggers (such as queued asynchronous source processing retries or periodic cleanup of expired transient data) remain unimplemented until needed.

Any scheduled job must remain idempotent (`spec/architecture.md` §11) so duplicate execution never creates duplicate retrieval items, review sessions, reminder emails, or push notifications.

---

## 3. Production Environment & Secrets Matrix

### 3.1 Frontend Build-Time Variables (`web/`)

Frontend `VITE_*` variables are embedded into the static browser bundle at `npm run build` time. **Never** place service-role keys, database passwords, LLM API keys, or private tokens in any `VITE_*` variable.

| Variable | Classification | Required in Production | Verified Behavior & Constraints |
| --- | --- | --- | --- |
| `VITE_SUPABASE_URL` | **Public build-time** | Yes | Supabase project URL used by `web/src/auth.ts` for Supabase Auth sign-in. |
| `VITE_SUPABASE_ANON_KEY` | **Public build-time** | Yes | Supabase public `anon` key used by `web/src/auth.ts`. Never use a service-role key. |
| `VITE_API_BASE_URL` | **Public build-time** | Split-origin only | Optional. Unset = relative `/api/v1` (same-origin proxy). When set, must be `https://...` origin (no path/query/fragment/credentials; `web/src/apiBase.ts`). |
| `API_PROXY_TARGET` | **Local dev only** | No (unused in prod) | Used only by `web/vite.config.ts` dev server proxy (`/api`). |

### 3.2 Backend Runtime Variables (`PersonalLearning.Api`)

Verified against `src/PersonalLearning.Api/Program.cs`, `src/PersonalLearning.Api/Operations/OperationalConfiguration.cs`, `appsettings.json`, `appsettings.Production.json`, and `.env.example`:

| Variable | Classification | Default / Prod Value | Verified Behavior & Constraints |
| --- | --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | **Non-secret config** | `Production` | Enables `UseExceptionHandler` (`ProblemDetails`), `UseHsts()`, `OpenApi__Enabled=false` default, HTTPS-only CORS validation, and `Authentication__SigningKey` rejection. |
| `ASPNETCORE_URLS` | **Non-secret config** | `http://+:8080` (in `Dockerfile`) | Container listens on port `8080` as non-root `$APP_UID`. |
| `Authentication__Issuer` | **Non-secret config** | Required: `https://<project-ref>.supabase.co/auth/v1` | Must be an absolute `https://` URL; startup throws `InvalidOperationException` otherwise. Used for asymmetric JWKS discovery. |
| `Authentication__Audience` | **Non-secret config** | Required: `authenticated` | Must be non-empty; validated on every bearer JWT alongside `sub` claim presence. |
| `Authentication__SigningKey` | **Forbidden in Prod** | **Must remain unset** | Local-dev HMAC test key only. Startup **fails closed** with `InvalidOperationException` if set when `ASPNETCORE_ENVIRONMENT=Production` (#118). |
| `ConnectionStrings__PersonalLearning` | **Server-only secret** | Required (Render secret env) | PostgreSQL connection string for `LearningDbContext`. Never log or expose to browser. If unset/unreachable, `GET /health/ready` returns `503`. |
| `Cors__AllowedOrigins` (or `Cors__AllowedOrigins__0`) | **Non-secret config** | Empty (`[]`) by default | Comma/semicolon-separated or indexed exact origins. Set to static frontend `https://...` origin for split-origin hosting; leave unset for same-origin proxy. |
| `OpenApi__Enabled` | **Non-secret config** | `false` in `Production` | Controls `GET /openapi/v1.json` (`404` when `false`, `200` when `true`). Invalid booleans fail closed at startup. |
| `ForwardedHeaders__ForwardLimit` | **Non-secret config** | `1` (range `1`–`10`) | Hop limit for `X-Forwarded-For` and `X-Forwarded-Proto`. |
| `ForwardedHeaders__TrustAnyProxy` | **Non-secret config** | `false` | Set `true` only when reachable exclusively through a trusted platform proxy without fixed IPs (e.g., Render). |
| `ForwardedHeaders__KnownProxies__0` / `KnownNetworks__0` | **Non-secret config** | Unset | Indexed trusted proxy IPs or CIDR ranges when `TrustAnyProxy=false`. Must be indexed (scalar values fail closed). |
| `HealthChecks__ReadinessTimeoutSeconds` | **Non-secret config** | `3` (range `1`–`30`) | Bounded timeout for `GET /health/ready` database `CanConnectAsync`. |
| `Scheduling__DesiredRetention` | **Non-secret config** | `0.9` | Default FSRS desired retention for users without saved review preferences. |
| `<Workflow>__Provider` | **Non-secret config** | `OpenAI` | Per-workflow (`KnowledgeProcessing`, `RetrievalItemGeneration`, `ReviewEvaluation`). Non-`OpenAI` fails closed if enabled. |
| `<Workflow>__OpenAI__Enabled` | **Non-secret config** | `false` (Stage 1) | Keep `false` for initial deployment. Registers `Unavailable*` adapters returning HTTP `503`. |
| `<Workflow>__OpenAI__Model` | **Non-secret config** | `gpt-6-luna` | Validated by `AiModelIdentifier` (1–100 chars, ASCII alphanumeric + `.`, `_`, `-`). |
| `<Workflow>__OpenAI__DataTransmissionApproved` | **Non-secret config** | `false` (Stage 1) | Must be `true` to enable Stage 2; startup throws `InvalidOperationException` otherwise. |
| `<Workflow>__OpenAI__ProviderControlsVerified` | **Non-secret config** | `false` (Stage 1) | Operator assertion; must be `true` to enable Stage 2. |
| `<Workflow>__OpenAI__ApiKey` | **Server-only secret** | **Unset in Stage 1** | Provisioned in Render secret env **only** when Stage 2 is separately authorized (`spec/provider-activation-readiness.md`). Never expose to frontend or logs. |
| `<Workflow>__OpenAI__MaxInputBytes` / `MaxOutputTokens` / `MaxRequestBytes` / `MaxResponseBytes` / `MaxRequestsPerProcess` / `MaxRetries` / `RequestTimeoutSeconds` | **Non-secret config** | Unset in Stage 1; required in Stage 2 | Required bounded limits when `Enabled=true` (see `spec/provider-activation-readiness.md` G11 for owner-confirmed Stage 2 baseline values). |
| `ReviewReminders__Enabled` | **Non-secret config** | `false` | Enables `SmtpReviewReminderSender` (Daily Email Digest) for `POST /api/v1/internal/reminders/dispatch`. When **both** `ReviewReminders__Enabled=false` and `WebPush__Enabled=false`, dispatch returns HTTP `503`. |
| `ReviewReminders__DispatchSecret` | **Server-only secret** | Unset by default | Shared secret required in `X-Reminder-Dispatch-Secret` for `POST /api/v1/internal/reminders/dispatch`. Unset/mismatched rejects with HTTP `401`. |
| `ReviewReminders__ReviewAppUrl` | **Non-secret config** | Required when email or push enabled | Absolute HTTPS URL to the review view (e.g., `https://<owner>.github.io/<repo>/?tab=review`; `App.tsx` accepts `?tab=review` or `?view=review`). Startup fails closed if unset when either `ReviewReminders__Enabled=true` or `WebPush__Enabled=true`. |
| `ReviewReminders__Smtp__Host` / `Port` / `FromAddress` / `Username` / `Password` / `EnableSsl` | **Server-only config/secret** | Unset by default | Transactional SMTP provider credentials (`Password` is server-only secret). Provisioning remains owner-gated. |
| `WebPush__Enabled` | **Non-secret config** | `false` | Enables `LibWebPushReminderSender` for `POST /api/v1/internal/reminders/dispatch` and exposes `enabled: true` + `vapidPublicKey` on `GET /api/v1/push-subscriptions/config`. |
| `WebPush__Subject` | **Non-secret config** | Required when `WebPush__Enabled=true` | VAPID contact URI: valid `mailto:` email URI or `https://` origin URI (validated fail-closed at startup by `WebPushOptions`). |
| `WebPush__PublicKey` | **Non-secret config** | Required when `WebPush__Enabled=true` | Base64url-encoded 65-byte uncompressed VAPID P-256 public key (served to authenticated browsers for `pushManager.subscribe`). |
| `WebPush__PrivateKey` | **Server-only secret** | **Unset by default** | Base64url-encoded 32-byte VAPID P-256 private key (`WebPushOptions`). Provision in Render secret env only; never expose to the frontend, logs, or Git. |

### 3.3 VAPID Keypair Generation, Render Web Push Setup, and GitHub Actions Secrets

Provisioning live VAPID keys, `ReviewReminders__DispatchSecret`, Render environment variables, and GitHub Actions repository secrets are **owner-executed operational steps** (`AGENTS.md` §10).

1. **Generate a VAPID P-256 keypair offline (never commit keys to Git):**
   Using Node.js 26 LTS (already a repository prerequisite):
   ```sh
   node -e '
   const crypto = require("crypto");
   const { publicKey, privateKey } = crypto.generateKeyPairSync("ec", { namedCurve: "prime256v1" });
   const pubJwk = publicKey.export({ format: "jwk" });
   const privJwk = privateKey.export({ format: "jwk" });
   const pubRaw = Buffer.concat([
     Buffer.from([0x04]),
     Buffer.from(pubJwk.x, "base64url"),
     Buffer.from(pubJwk.y, "base64url")
   ]);
   const privRaw = Buffer.from(privJwk.d, "base64url");
   console.log("WebPush__PublicKey=" + pubRaw.toString("base64url"));
   console.log("WebPush__PrivateKey=" + privRaw.toString("base64url"));
   '
   ```
   Also generate a high-entropy dispatch secret (for example, `openssl rand -base64 32`).

2. **Configure Render API environment variables:**
   - `WebPush__Enabled=true`
   - `WebPush__Subject=mailto:<your-contact-email>` (or `https://<your-frontend-origin>`)
   - `WebPush__PublicKey=<generated 65-byte base64url public key>`
   - `WebPush__PrivateKey=<generated 32-byte base64url private key>` *(Render Secret)*
   - `ReviewReminders__DispatchSecret=<generated dispatch secret>` *(Render Secret)*
   - `ReviewReminders__ReviewAppUrl=https://<owner>.github.io/<repo>/?tab=review` (matching your deployed frontend origin)

   Note: `WebPush__Enabled=true` can be enabled independently of `ReviewReminders__Enabled` (SMTP email). Startup fails closed if `WebPush__Subject`, `WebPush__PublicKey`, `WebPush__PrivateKey`, or `ReviewReminders__ReviewAppUrl` is missing or malformed.

3. **Configure GitHub Actions repository settings for [`.github/workflows/dispatch-review-reminders.yml`](../.github/workflows/dispatch-review-reminders.yml):**
   - **Repository Secret:** `REMINDER_DISPATCH_SECRET` — must match Render's `ReviewReminders__DispatchSecret`.
   - **Repository Variable:** `REMINDER_API_BASE_URL` — exact HTTPS origin of the Render API (e.g., `https://<service>.onrender.com`, no trailing path). If unset, the workflow falls back to `vars.VITE_API_BASE_URL`.
   - **Skip-when-unconfigured behavior:** Until both the API base URL variable and `REMINDER_DISPATCH_SECRET` are configured, the workflow exits `0` with a clear `::notice::` rather than failing scheduled runs prior to owner provisioning.
   - **Cold-start & log hygiene behavior:** The workflow runs on `schedule` (`17 * * * *`) and `workflow_dispatch` with `permissions: {}` and `concurrency` (`cancel-in-progress: false`), warms up `GET /health/ready` (up to 8 attempts, `--max-time 60`), then posts `POST /api/v1/internal/reminders/dispatch` with `X-Reminder-Dispatch-Secret` (`--max-time 90`, bounded retries on `000`/`502`/`503`/`504`). It never logs `REMINDER_DISPATCH_SECRET` or raw response bodies—only HTTP status codes and aggregate dispatch counts.
   - **GitHub 60-day inactivity pause:** In public repositories, GitHub Actions automatically disables `schedule` workflows after 60 days without repository commits and notifies the owner. To resume scheduled reminders after a pause, open **Actions → Dispatch Review Reminders → Enable workflow** in the GitHub UI (or run `gh workflow enable dispatch-review-reminders.yml`).

---

## 4. Database Migration, Supabase RLS, and Rollback Runbook

### 4.1 Pre-Migration & Idempotent Script Generation

CI (`.github/workflows/ci.yml`) generates the `--idempotent` EF Core SQL script on every PR and push to `main` and executes it twice against a fresh PostgreSQL 16 database.

Before applying migrations to a production Supabase PostgreSQL database (only after explicit owner approval in Section 7):

1. **Verify Supabase backup:** Confirm a current Supabase automated backup or manual snapshot exists before any schema change.
2. **Generate and inspect the idempotent SQL script locally** (using a non-production or empty connection context; `dotnet ef migrations script` does not connect to the target database):
   ```sh
   dotnet restore
   dotnet tool restore
   dotnet ef migrations list \
     --project src/PersonalLearning.Infrastructure \
     --startup-project src/PersonalLearning.Infrastructure
   dotnet ef migrations script --idempotent --no-build \
     --project src/PersonalLearning.Infrastructure \
     --startup-project src/PersonalLearning.Infrastructure \
     --output /tmp/learning-migrations.sql
   ```
3. **Review `/tmp/learning-migrations.sql`:** Confirm all statements are additive (`InitialLearningSources` through `AddReviewReminderDispatchWatermark`, including M12/M13/M15-2 migrations `20261206005517_AddReviewSessionItemFollowUpTurns`, `20261206025913_AddReviewReminders`, `20261206175724_AddPushSubscriptionsAndPreferences`, `20261206181828_AddReviewReminderDispatchChannel`, and `20261211194847_AddReviewReminderDispatchWatermark` — 15 `public` tables including `__EFMigrationsHistory`) and contain no unexpected `DROP` or destructive `ALTER` statements. Specifically verify `AddReviewReminderDispatchWatermark` only adds `LatestDueAtNotified` (`timestamptz`), initializes it from `DispatchedAt` on existing rows without dropping rows, and updates the unique index to `IX_review_reminder_dispatches_watermark`.
4. **Apply only after explicit owner approval:** Execute against the approved production Supabase PostgreSQL target (via `psql -v ON_ERROR_STOP=1` with the reviewed script or `dotnet ef database update` using the direct/session connection string).

### 4.2 Supabase PostgREST / Row Level Security (RLS) Lockdown

Because `web/` embeds `VITE_SUPABASE_URL` and `VITE_SUPABASE_ANON_KEY` for Supabase Auth and never calls PostgREST (`/rest/v1/*`) for domain data, `public` tables must be locked down against `anon` and `authenticated` PostgREST access (`README.md` §Supabase PostgreSQL RLS defense-in-depth):

1. **Apply the non-destructive default-deny RLS script** in the Supabase SQL Editor (without `FORCE ROW LEVEL SECURITY`, so the backend `postgres` owner role continues operating via `ConnectionStrings__PersonalLearning` while PostgREST `anon`/`authenticated` roles are denied):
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
2. **Verify RLS and table grants after applying migrations (including M15-2):** Confirm in Supabase SQL Editor that `review_reminder_dispatches` (and all other `public` tables) still have `relrowsecurity = true` and zero privileges granted to `anon` or `authenticated`:
   ```sql
   SELECT c.relname, c.relrowsecurity
   FROM pg_class c
   JOIN pg_namespace n ON n.oid = c.relnamespace
   WHERE n.nspname = 'public'
     AND c.relkind = 'r'
   ORDER BY c.relname;

   SELECT grantee, table_name, privilege_type
   FROM information_schema.role_table_grants
   WHERE table_schema = 'public'
     AND grantee IN ('anon', 'authenticated');
   ```
3. **Additional PostgREST defense in depth:** In Supabase Project Settings → API, remove `public` from PostgREST's **Exposed schemas** if PostgREST is unused, and verify `ALTER DEFAULT PRIVILEGES` for any future tables.
4. **Verify role access:** If using a separate least-privilege backend Postgres role instead of `postgres`, verify it has explicit table privileges and `BYPASSRLS` (or explicit backend-role policies) against a staging database before production cutover.

### 4.3 Non-Destructive Rollback Procedure

1. **Application / configuration rollback (first-line, zero data loss):**
   - Revert the API container image tag or Render deployment to the previous known-good revision, and/or set `<Workflow>__OpenAI__Enabled=false` to immediately disable AI calls (`spec/provider-activation-readiness.md` §5).
   - To disable Web Push reminders without data loss, set `WebPush__Enabled=false` on Render (preserving existing `push_subscriptions` and `review_reminder_dispatches` rows) and/or disable `.github/workflows/dispatch-review-reminders.yml` in GitHub Actions (**Actions → Dispatch Review Reminders → Disable workflow** or `gh workflow disable dispatch-review-reminders.yml`).
   - Leave all additive EF Core migrations intact in PostgreSQL.
2. **Preserve append-only and consent records:**
   - **Never** run `AddProviderConsent` down migration without first exporting `provider_consents` (dropping it deletes user consent and withdrawal timestamps).
   - **Never** truncate or overwrite `learning_sources`, `knowledge_review_events`, or `review_logs`.
3. **Database schema rollback (last resort only):**
   - Do not assume EF Core `Down()` migrations safely restore data. Restore from the pre-migration Supabase backup/snapshot or author a reviewed corrective forward migration (`README.md` §Migration safety).

---

## 5. Staged Go-Live Verification

### Stage 1: Fail-Closed Initial Deployment (AI Disabled)

Deploy `PersonalLearning.Api` (`Dockerfile`) and `web/` with **all three AI workflows disabled** (`Enabled=false`, `DataTransmissionApproved=false`, `ProviderControlsVerified=false`, `<Workflow>__OpenAI__ApiKey` unset):

1. **Liveness & Readiness:**
   - `GET /health` returns HTTP `200` with `{"status":"ok"}`.
   - `GET /health/ready` returns HTTP `200` with `{"status":"ready"}` once `ConnectionStrings__PersonalLearning` is configured and reachable (and `503` `{"status":"unavailable"}` otherwise).
2. **Production Surface Hardening:**
   - `GET /openapi/v1.json` returns HTTP `404` (`OpenApi__Enabled=false` default in `Production`).
   - Unauthenticated `GET /api/v1/me` returns HTTP `401`.
   - Startup logs confirm: `Environment=Production`, `AuthMode=AsymmetricJwks`, `DatabaseConfigured=True`, `OpenApiEnabled=False`, and all three workflows `Enabled=False, Provider=Unavailable, Model=none`.
3. **Authentication & Ownership Isolation:**
   - Sign in through the static frontend via Supabase Auth (asymmetric JWKS; `Authentication__SigningKey` unset).
   - Verify `GET /api/v1/me` returns HTTP `200` with the authenticated user's `sub`.
   - Create and list a source (`POST /api/v1/sources`, `GET /api/v1/sources`) and confirm original content is persisted.
   - Verify cross-user access to an unowned resource ID returns HTTP `404` (owner-scoped backend check) and PostgREST returns permission denied / empty for `anon` and `authenticated` roles.
4. **Fail-Closed AI Endpoints & Log Hygiene:**
   - Trigger `POST /api/v1/sources/{sourceId}/process`, `POST /api/v1/sources/{sourceId}/retrieval-items`, and `POST /api/v1/review-sessions/{sessionId}/answers` (or inspect startup/error logs) and confirm HTTP `503` without outbound AI calls or leaked notes/answers in API or reverse-proxy logs.

### Stage 2: Controlled AI Provider Activation (Separate Gate)

Do **not** combine Stage 2 with Stage 1. After Stage 1 is verified, controlled activation of `OpenAI` (`gpt-6-luna`) is governed exclusively by [`spec/provider-activation-readiness.md`](provider-activation-readiness.md) (Gates `O1`–`O6`, server-side `<Workflow>__OpenAI__ApiKey` provisioning, baseline operational limits, and separate explicit owner authorizations).

### Live iPhone Web Push Verification Checklist (M13)

Execute after applying M13 migrations + `public.push_subscriptions` RLS (§4.1–§4.2), provisioning Render `WebPush__*` and `ReviewReminders__*` settings + GitHub Actions secrets (§3.3), and deploying GitHub Pages from `main`:

1. **Install as Home Screen PWA on iPhone (iOS 16.4+):**
   - Open the GitHub Pages URL in **iOS Safari**.
   - Tap **Share → Add to Home Screen** and confirm the app icon and title appear.
   - Close Safari and launch the app from the **Home Screen** (iOS Web Push requires standalone Home Screen mode).
2. **Sign in and opt in via Settings:**
   - Sign in with your Supabase Auth account.
   - Ensure you have at least one due retrieval item (or create/activate one if testing on a fresh account).
   - Open **Settings**, toggle **Enable push notifications** on, set **Reminder timezone** and **Preferred reminder hour** so the current local hour is at or after the reminder hour, and click **Save review settings**.
   - Tap **Enable push on this device**, accept the iOS notification permission prompt, and verify the device appears under **Registered devices** (`push_subscriptions`).
3. **Trigger on-demand dispatch via GitHub Actions:**
   - Run **Actions → Dispatch Review Reminders → Run workflow** (`workflow_dispatch`, or `gh workflow run dispatch-review-reminders.yml`).
   - Confirm the workflow logs HTTP `200`, `pushSentCount >= 1`, and zero secrets or raw response bodies.
4. **Verify privacy and deep-linking on the iPhone:**
   - Confirm the lock-screen / Notification Center alert shows only due counts and generic reminder text (never raw learning notes, concept definitions, or answers).
   - Tap the notification and verify the installed Home Screen PWA opens directly on the **Review** tab (`?tab=review`).
5. **Test idempotency and rollback readiness:**
   - Re-run `workflow_dispatch` on the same local day and verify `skippedAlreadyDispatchedCount >= 1` and `pushSentCount=0` (no duplicate push notification).
   - To disable or roll back push reminders later, set `WebPush__Enabled=false` on Render and/or disable `dispatch-review-reminders.yml` in GitHub Actions (§4.3).

---

## 6. Verification Evidence (Pre-Deployment Baseline)

Verified on `main` (prior to this documentation PR, CI runs on `#118` / `#119` / `#120`) and re-verified on the PR branch for `#121`:
- **API hardening (#118):** `Program.cs`, `OperationalConfiguration.cs`, `HealthEndpoints.cs`, `OperationalLogging.cs`, `SanitizedExceptionHandler.cs`, `appsettings*.json` (`Production` `SigningKey` rejection, `ProblemDetails`, `ForwardedHeaders`, `UseHsts`, `/health`, `/health/ready`, sanitized logging).
- **OpenAPI, CORS & frontend API base (#119):** `/openapi/v1.json` disabled by default in `Production`, fail-closed `Cors__AllowedOrigins`, and optional `VITE_API_BASE_URL` in `web/src/apiBase.ts`.
- **Container & migration/RLS baseline (#120):** Non-root `Dockerfile`, `.dockerignore`, CI `container` job smoke-testing `/health`, `/health/ready`, and fail-closed startup logs, CI `backend` job verifying `dotnet ef migrations script --idempotent` twice on `postgres:16`, and Supabase RLS lockdown guidance in `README.md`.
- **PWA, Web Push & scheduled dispatch (#148–#152):** Push subscription persistence and `/api/v1/push-subscriptions` endpoints (`#148`), installable PWA shell and push Service Worker (`#149`), `LibWebPushReminderSender` and multi-channel dispatch (`#150`), Settings push UI and iOS guidance (`#151`), and `.github/workflows/dispatch-review-reminders.yml` + operations runbook (`#152`).

---

## 7. Explicit Owner Approval Gates (Decision Record)

Each gate below is initialized to **`NOT AUTHORIZED`** and requires explicit human owner sign-off before execution:

| Gate | Action | Status |
| --- | --- | --- |
| **D1. Hosting Selection & Tier Commitment** | Verify host technical limits (§1.2) and authorize provisioning the Render API service and static frontend host (including any paid plan). | **`NOT AUTHORIZED`** |
| **D2. Production Secret Provisioning** | Provision `ConnectionStrings__PersonalLearning` (and Supabase project configuration) in the hosting secret manager. | **`NOT AUTHORIZED`** |
| **D3. Production Migration & Supabase RLS Execution** | Review `/tmp/learning-migrations.sql`, confirm Supabase backup, apply migrations (including M12/M13), and execute the §4.2 RLS lockdown SQL (including `public.review_reminder_dispatches` and `public.push_subscriptions`). | **`NOT AUTHORIZED`** |
| **D4. Stage 1 Fail-Closed Production Deployment** | Deploy the API container and static frontend with all AI workflows disabled (`Enabled=false`) and execute the Stage 1 smoke checklist. | **`NOT AUTHORIZED`** |
| **D5. Stage 2 Controlled AI Activation** | Separately authorize `O4` secret entry and `Enabled=true` under [`spec/provider-activation-readiness.md`](provider-activation-readiness.md). | **`NOT AUTHORIZED`** |
| **D6. Proactive Reminder & Web Push Secret Provisioning** | Generate VAPID keys and `ReviewReminders__DispatchSecret`, provision Render `WebPush__*` / `ReviewReminders__*` and GitHub Actions `REMINDER_DISPATCH_SECRET` / `REMINDER_API_BASE_URL`, and execute the iPhone live verification checklist (§5). | **`NOT AUTHORIZED`** |
