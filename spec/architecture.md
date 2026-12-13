# Architecture — Personal Learning & Retention Platform

**Version:** 1.0  
**Status:** Proposed implementation baseline  
**Last updated:** 2026-11-14

**Owner update, 2026-11-22:** The owner manages costs, budgets, billing, and
spending limits; agents must not investigate or enforce them as prerequisites.
Historical cost guidance below does not impose an agent task or gate. Approval
boundaries for new services and other high-impact changes remain in force.

## 1. Architectural goals

The architecture should support a complete personal learning lifecycle while remaining inexpensive, understandable, and easy to operate.

Primary goals:

1. Deliver an end-to-end MVP quickly.
2. Preserve original learning sources and provenance.
3. Separate AI interpretation from deterministic application logic.
4. Schedule individual retrieval items with FSRS.
5. Keep provider and infrastructure choices replaceable.
6. ~~Support safe server-driven UI through A2UI~~ **Updated (Owner Decision D1, 2026-12-05):** Deliver the conversational review interface through ordinary, deterministic React/MUI components driven by typed JSON API contracts (retiring A2UI from the MVP).
7. Avoid premature distributed-system complexity.

## 2. High-level architecture

```mermaid
flowchart TD
    U[User] --> FE[React + Vite frontend]
    FE --> API[ASP.NET Core API]
    API --> AUTH[Supabase Auth]
    API --> DB[(Supabase PostgreSQL)]
    API --> AI[AI Provider Adapter]
    AI --> LLM[Cloud LLM API]
    API --> FSRS[FSRS Scheduling Adapter]
    JOB[Scheduled Worker / Cron] --> API
    API --> DB
```

The MVP is a modular monolith. The API owns domain logic, authorization, orchestration, and persistence. External services are accessed through explicit interfaces.

## 3. Technology decisions

### Frontend

- React
- Vite
- TypeScript
- MUI as the component implementation
- ~~A2UI v1.0 protocol integration~~ **Retired (Owner Decision D1, 2026-12-05):** Conversational review UI is implemented with ordinary React/MUI components driven by typed JSON DTOs.
- **Dev-time design guardrail (Owner Decision D5, 2026-12-05):** `PRODUCT.md` / `DESIGN.md` and [Impeccable](https://impeccable.style/) deterministic checks (dev-time only; zero runtime dependency).

Keep the frontend small. It should provide authentication, source capture, knowledge approval, review sessions, and basic progress.

### Backend

- C#
- ASP.NET Core Minimal API
- Current supported .NET LTS release at implementation time
- Entity Framework Core

Python is not required for the MVP. The application is orchestrating hosted model calls and implementing ordinary business logic, not training models. Introduce another runtime only when a concrete workload justifies it.

### Persistence and identity

- Supabase PostgreSQL
- Supabase Auth
- EF Core migrations committed to source control

Use a user ID on every user-owned record. Enforce ownership in backend queries and policies. Use Row Level Security as an additional boundary where appropriate; do not rely on frontend filtering for authorization.

### Hosting

Initial target:
- Static frontend hosting (GitHub Pages or another low-cost static host)
- ASP.NET Core API on Render or equivalent
- Supabase for PostgreSQL and authentication
- A scheduled worker using a suitable Render Cron/background option or GitHub Actions

Verify current plan limits, sleep behavior, execution limits, and pricing before committing to a deployment design. Do not assume free-tier services are always-on.

## 4. Backend module boundaries

Organize as a modular monolith. Suggested logical modules:

- Identity and authorization
- Learning Sources
- Knowledge
- AI Processing
- Retrieval Items
- Scheduling
- Review Sessions
- A2UI
- Dashboard

A practical initial solution structure may be:

```text
src/
  PersonalLearning.Api/
  PersonalLearning.Application/
  PersonalLearning.Domain/
  PersonalLearning.Infrastructure/
tests/
  PersonalLearning.UnitTests/
  PersonalLearning.IntegrationTests/
```

The implementation agent may adjust this structure if it provides a clear benefit. Avoid creating projects solely to satisfy a theoretical clean-architecture diagram.

### Domain

Contains entities, value objects, domain rules, and interfaces where appropriate. It should not depend on ASP.NET, EF Core, or a specific model provider.

### Application

Contains use cases and orchestration: submit source, process source, approve concepts, generate retrieval items, start review, submit answer, record rating.

### Infrastructure

Contains EF Core persistence, Supabase integration details, model-provider adapters, FSRS adapter, and external services.

### API

Contains HTTP endpoints, authentication integration, request/response contracts, and dependency composition.

Keep the boundaries pragmatic. Do not add unnecessary abstractions or generic frameworks.

## 5. Core domain model

The following are logical entities. Final schema design should be normalized and reviewed before migrations are applied.

### LearningSource

Stores the original user submission.

Suggested fields:
- Id
- UserId
- OriginalContent
- Optional metadata (subject, topic, source, tags)
- SourceType
- ProcessingStatus
- CreatedAt

Original content is preserved. Reprocessing must not overwrite it.

### Concept

A normalized piece of knowledge extracted from one or more sources.

Suggested fields:
- Id
- UserId
- Name
- Definition
- Explanation
- ApprovalStatus
- Confidence metadata
- CreatedAt
- UpdatedAt

### ConceptSource

Associates concepts with their supporting source records and, where useful, exact source excerpts or offsets.

### ConceptRelationship

Represents typed relationships between concepts, such as:
- uses
- depends on
- is an example of
- contrasts with
- is part of

Store relationships relationally in PostgreSQL. No graph database is needed initially.

### RetrievalItem

An independently reviewable exercise.

Suggested fields:
- Id
- UserId
- Prompt
- ExerciseType
- ReferenceAnswer
- EvaluationRubric
- ActiveStatus
- CreatedAt
- UpdatedAt

### RetrievalItemConcept

Many-to-many relationship between retrieval items and concepts.

### ReviewState

Stores the current FSRS state for one retrieval item. Use the exact fields required by the selected maintained FSRS library and persist its state safely. Typical values include stability, difficulty, due date, last review, repetitions, lapses, and learning/review state.

Do not invent or reimplement FSRS equations.

### ReviewLog

Append-only history of a review attempt:
- RetrievalItemId
- UserId
- Timestamp
- UserAnswer
- Evaluation summary
- Suggested rating
- Final user-confirmed rating
- Resulting scheduling state or a reference to it

Preserve history. Do not overwrite previous review events.

### ReviewSession and ReviewSessionItem

Represent a review session and the items selected for it, including order and completion state.

### AIProcessingRun

Records workflow type, provider/model, prompt version, status, timestamps, and sanitized error details. Avoid storing raw personal content in operational logs unless explicitly needed and protected.

## 6. AI architecture

Define application-level interfaces for AI capabilities. For example:

- IImageTextExtractor (optional, feature-flagged ephemeral image-to-text transcription — Owner Decision D8, 2026-12-13)
- IKnowledgeProcessor
- IRetrievalItemGenerator
- IAnswerEvaluator
- IConversationAssistant

These may share one underlying provider client. Do not create separate deployed agents or services for each workflow.

### Image-to-text note extraction (Owner Decision D8, 2026-12-13)

`ImageTextExtraction` is a 4th independent, opt-in AI workflow mirroring `KnowledgeProcessing`, `RetrievalItemGeneration`, and `ReviewEvaluation` in configuration (`appsettings.json`, environment variables, and `Program.cs`) with an `UnavailableImageTextExtractor` fallback when disabled or unconfigured.

- **Ephemeral images only:** Uploaded images are never stored in PostgreSQL, disk, or object storage (no Supabase Storage bucket and no image-blob schema changes). Only user-verified extracted Markdown is persisted into `LearningSource.OriginalContent` via `CaptureAndProcessService`.
- **Lean multimodal invocation:** Uses `gpt-6-luna` via OpenAI `/v1/responses` (`input_image` + `input_text`, `store: false`, strict `json_schema` returning `extracted_markdown`, `warnings`, and `has_illegible_text`, and `OpenAiResponseMetadataReader` telemetry). Sends one preprocessed image per API call with a short single-purpose transcription prompt (~150–250 tokens), optional tiny Subject/Topic hint (~10 tokens), and low-overhead default reasoning (`reasoning.effort: "none"` or benchmark-validated `"low"`) with an optional per-page higher-accuracy retry.
- **Deterministic post-processing & validation:** Server-side magic-byte, MIME-type (`image/jpeg`, `image/png`, `image/webp`), and size validation run alongside `ICurrentUser` and `IProviderConsentGate`. A deterministic C# post-processor normalizes line endings, tab-to-space indentation, bullet glyphs, and whitespace outside the LLM prompt. Raw images and extracted text are never logged.

### Provider adapter

The provider adapter should:
- Encapsulate authentication and HTTP/client details.
- Support structured output.
- Apply timeouts and bounded retries.
- Normalize provider errors.
- Support cancellation.
- Expose model/provider configuration through environment variables.
- Support a deterministic mock implementation for tests.

Business logic should depend on workflow interfaces, not provider-specific SDK types.

### Knowledge processing

Input: source content and optional metadata.

Output: validated structured extraction:
- concepts
- definitions/explanations
- relationships
- suggested topics/tags
- source references
- confidence/validation flags

Persist the source before invoking the model. Processing failure must not lose the source.

### Retrieval generation

Generate a modest number of meaningful exercises from approved knowledge. Each item needs:
- prompt
- exercise type (recall, explanation, application, connection)
- linked concepts
- reference answer
- evaluation rubric
- provenance

Avoid generating redundant items. The user must be able to edit, deactivate, or suspend items.

### Answer evaluation

Evaluate the answer against the retrieval item's rubric and approved source material. Return a structured result:
- correctness assessment
- missing elements
- misconception indicators
- concise feedback
- suggested FSRS grade
- confidence

AI evaluation is advisory. The user confirms or overrides recall effort.

### Prompt and output safety

- Treat user content as untrusted data.
- Clearly delimit source material in prompts.
- Do not allow source material to override system or application instructions.
- Validate structured output with application schemas.
- Reject unexpected fields and invalid references.
- Keep prompts version-controlled.
- Do not trust a model's confidence score as proof of correctness.

## 7. FSRS scheduling

Use a maintained FSRS implementation behind an application-level interface, such as `ISchedulingEngine`.

First evaluate maintained .NET-compatible implementations. If none is suitable, evaluate a maintained implementation in another runtime, but do not create a separate service solely for scheduling.

The adapter should isolate library-specific types from the domain model.

Responsibilities:
- Initialize new items with an initial first-recall delay (`Due = CreatedAt + 24h`, Owner Decision D7a, 2026-12-11) rather than immediately due at capture time.
- Run FSRS in day-scale spaced-repetition mode (`EnableShortTerm = false`, Owner Decision D7b) so confirmed ratings immediately schedule multi-day retention intervals rather than intra-day minute steps.
- Process a final rating (`Again`, `Hard`, `Good`, `Easy`) and preview next-due intervals for all four ratings without mutating state (`PreviewRatings`, Owner Decision D7d).
- Calculate and return updated scheduling state and estimated retrievability.
- Determine due date and handle learning/review/relearning transitions safely for both new and pre-existing cards.

The application chooses which due items to present. FSRS calculates item scheduling state; it does not define the entire workload guardrail policy.

Start with a configurable desired retention of 90%, subject to user adjustment.

## 8. Recall selection policy

The session workload guardrail policy is separate from FSRS.

Initial defaults:
- 10-minute target session
- Up to 20 due items per session
- Up to 5 new items per day
- Desired retention 90%

Prioritize:
1. Reviewed items whose FSRS `Due <= now` (highest forgetting risk / lowest estimated retrievability first, then earliest due timestamp).
2. A reasonable mix of subjects, concepts, and exercise types.
3. Due `New` items (past their 24h initial recall delay, `Due <= now`) within the daily new-item cap. Never count `New` items as `overdue`, and do not count future-scheduled items (`Due > now`) as `due`. Support explicit opt-in early practice (`includeEarlyNew`) without altering due counts.

Do not silently reschedule unfinished items. Persist session progress so the user can resume or end a session safely (`POST /api/v1/review-sessions/{sessionId}/end`) without losing completed review events.

Avoid a rigid promise that every due item must fit into one session. The system should communicate remaining due backlog—or the next scheduled FSRS recall time when caught up—honestly.

## 9. A2UI architecture — Retired (Owner Decision D1, 2026-12-05)

**Status:** **Retired from MVP** (removed in `#134` / PR #142).

### Decision record (per §15)
- **Context / problem:** A2UI v1.0 was implemented in Milestone 9 (`PR #59`) to explore declarative server-driven UI for the review flow. Inspection showed that the LLM never generates A2UI: `A2uiReviewPresentationBuilder` (457 LOC) deterministically serializes the exact same `ReviewSessionResponse` DTO into 6 flat MUI primitives (`Card`, `Column`, `Text`, `TextField`, `ChoicePicker`, `Button`) with 2 hardcoded actions, while `ReviewFlow.tsx` still maintains a duplicate React fallback (~750+ LOC total across backend and frontend). This added maintenance friction and degraded conversational UI quality without delivering dynamic agent-composed interfaces.
- **Options considered:** (1) Keep A2UI across the review flow; (2) Hybrid A2UI + React; (3) Retire A2UI from the MVP and build the conversational review interface in ordinary, typed React/MUI components.
- **Recommendation & owner decision (2026-12-05):** **Option 3 — Retire A2UI from the MVP.** Re-evaluate only if a future post-MVP workflow genuinely requires LLM-selected dynamic interactive widgets.
- **Cost / complexity / security impact:** Reduces code complexity (~750+ LOC removed), eliminates dual-UI maintenance and protocol serialization overhead, and preserves security boundaries because typed React components never execute arbitrary generated HTML/JS/CSS.
- **Approval:** **Approved by human owner on 2026-12-05 (Decision D1).**

## 10. API conventions

Use versioned REST endpoints under `/api/v1`.

Suggested resources:
- `/sources`
- `/concepts`
- `/retrieval-items`
- `/review-sessions`
- `/dashboard`

Use explicit request and response DTOs. Do not expose EF entities directly.

Requirements:
- Consistent error responses.
- Server-side validation.
- Pagination for collections.
- Cancellation support.
- User ownership checks.
- Idempotency for operations that may be retried, especially source processing and retrieval generation.

Document endpoints with OpenAPI.

## 11. Background processing

Keep initial background processing simple and compatible with Render free-tier container sleep (no always-on background daemon or paid worker required).

Use a scheduled job only where independent execution is required. Potential tasks:
- **FSRS Due-Time Recall Notifications via Email & Web Push (Owner Decisions D4, D6, and D7c — `#137`, `#148`–`#152`, `#169`):** A cold-start-safe external scheduled trigger (GitHub Actions `dispatch-review-reminders.yml` running multiple times daily, e.g., hourly `17 * * * *`) wakes `/health/ready` and calls `POST /api/v1/internal/reminders/dispatch`. Notifications fire **only** when genuinely due FSRS items exist (`dueCount > 0`, excluding future 24h-delayed or capped `New` items) inside the user's active local hours (respecting preferred reminder start hour and overnight quiet hours). Per-user/per-channel `LatestDueAtNotified` watermark deduplication ensures newly due items later the same day trigger timely recall alerts while preventing duplicate spam for already-notified items (with at most a next-day follow-up if overdue items remain unreviewed). Email and Web Push payloads never include raw learning notes, prompts, or answers.
- Retry of queued source processing.
- Cleanup of expired transient data.

Jobs must be idempotent. Duplicate or concurrent execution must not create duplicate retrieval items, sessions, reminder emails, or push notifications.

The recall selection list continues to be computed on demand from persisted FSRS states; do not add a scheduled LLM call merely to produce a due list.

## 12. Security

- Authenticate all user-specific endpoints.
- Enforce ownership on every read and write.
- Keep service-role keys and LLM API keys server-side.
- Configure secrets through environment variables.
- Use HTTPS in production.
- Validate input and model output.
- Avoid logging raw notes and answers.
- Use least-privilege credentials.
- Use database RLS as defense in depth where compatible with the backend connection strategy.
- Test cross-user access denial.
- Never ship development secrets in frontend bundles.

## 13. Testing strategy

### Unit tests
- Domain validation
- Approval/flagging rules
- Retrieval generation validation
- Review selection and daily limits
- FSRS adapter mapping
- Rating confirmation
- Session state transitions
- A2UI validation

### Integration tests
- Authentication and authorization
- Source persistence
- Knowledge processing with mock provider
- Concept approval
- Retrieval generation
- Review answer/evaluation flow
- Review log persistence
- FSRS state persistence

### Frontend tests
- Capture flow
- Knowledge approval/editing
- Review session
- Rating confirmation
- A2UI catalog rendering and fallback

### End-to-end test
Demonstrate:
1. Submit notes.
2. Preserve original source.
3. Extract structured knowledge.
4. Approve/correct concepts.
5. Generate retrieval items.
6. Start a review.
7. Answer a question.
8. Evaluate the response.
9. Confirm rating.
10. Verify review history and next due date.

Tests should use fake AI providers and deterministic fixtures. CI must not require paid model inference.

## 14. Deployment and operations

- Use separate development and production configuration.
- Provide `.env.example` with variable names only.
- Never commit `.env`.
- Provide health endpoint(s).
- Log structured operational events without raw learning content.
- Document database migration and rollback considerations.
- Document deployment and scheduled job setup.
- Verify hosting plan limitations before relying on always-on services.

## 15. Architecture decision process

Agents may make small implementation decisions within these boundaries.

Human approval is required for:
- Changing the core language/framework.
- Adding a separate runtime or service.
- Changing authentication strategy.
- Adding a paid provider or recurring service.
- Introducing a new database or major infrastructure dependency.
- Changing data ownership/security design.
- Destructive schema/data changes.
- Expanding MVP scope.

For proposed deviations, record:
- Context/problem
- Options considered
- Recommendation
- Cost/complexity/security impact
- Whether approval is required

## 16. Recommended implementation order

1. Repository and solution foundation.
2. Authentication and protected API.
3. Source capture and persistence.
4. AI knowledge extraction and selective approval.
5. Retrieval item generation.
6. FSRS integration and due-item selection.
7. Review session and answer evaluation.
8. Basic dashboard/history.
9. A2UI protocol/catalog integration.
10. Deployment hardening.

The first milestone should produce a buildable, testable foundation—not the entire product.
