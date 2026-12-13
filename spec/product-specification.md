# Personal Learning & Retention Platform
## Product Specification — MVP v1.0

**Status:** Approved direction for initial implementation  
**Primary user:** Initially one personal user; data model must support multiple users  
**Primary outcome:** Help the user retain knowledge they acquire through ongoing retrieval practice and spaced repetition.

## 1. Vision

Build a personal learning companion that accepts natural-language learning notes, organizes them into structured knowledge, generates meaningful retrieval exercises, and helps the user retain that knowledge over time.

This is not simply a flashcard application. It should support recall, explanation, application, and connections between ideas.

## 2. MVP objectives

The MVP must support:

1. Authentication.
2. Natural-language knowledge capture.
3. Preservation of original submissions.
4. AI-assisted extraction of concepts and relationships.
5. Selective review and correction of extracted knowledge.
6. Generation of reviewable retrieval items.
7. FSRS spaced-repetition scheduling.
8. FSRS-scheduled mixed-format recall sessions (when items become due, plus optional early practice of new items).
9. AI-assisted answer evaluation.
10. User-confirmed recall ratings.
11. Basic progress, review history, and upcoming recall schedule.
12. ~~A2UI support as a controlled presentation layer~~ **Retired (Owner Decision D1, 2026-12-05):** The conversational review interface uses ordinary, deterministic React/MUI components driven by typed JSON API contracts rather than A2UI.

## 3. Out of scope

Do not implement news aggregation, finance briefings, productivity management, calendar integration, collaborative learning, fine-tuned models, custom model training, dedicated graph databases, vector databases, microservices, Kubernetes, or a native mobile application in the MVP.

## 4. Knowledge capture

Use hybrid capture.

The user may submit free-form text or other supported content without a rigid template. Optional metadata includes subject, topic, source, and tags. The AI may suggest missing metadata.

Per **Owner Decision D8 (2026-12-13)**, capture also supports an optional, feature-flagged **image-to-text note extraction** workflow for handwritten notes and typed/printed material (slides, books, screenshots). Uploaded images are strictly ephemeral (never stored in PostgreSQL or object storage); extracted Markdown is reviewed and verified page-by-page by the user before being merged into the capture text box and persisted as `LearningSource.OriginalContent`.

Persist the original submission immediately and preserve it. AI processing must never overwrite original content.

## 5. Knowledge processing and approval

Extract:
- Concepts
- Definitions
- Explanations
- Examples
- Relationships
- Learning objectives
- Suggested subject/topic classification

Use selective approval (**Owner Decision D3, 2026-12-05**):
- Automatically accept high-confidence, unflagged, source-grounded concepts (without requiring the synthesized definition to be a verbatim substring of the source excerpt) and high-confidence, unflagged, source-grounded relationships when validation passes.
- Flag ambiguity, contradictions, unsupported claims, or insufficient source material.
- Surface only flagged or low-confidence items for user review in a compact, topic-grouped review inbox while keeping edit, reject, and provenance controls available on all concepts and relationships.

Confidence is a signal, not proof. The user can edit, accept, reject, or clarify extracted knowledge. Persist corrections and provenance.

## 6. Knowledge layers

### Learning Sources
Original user submissions and metadata. Immutable in the sense that AI processing does not rewrite the source; user edits should be represented explicitly if supported.

### Structured Knowledge
Normalized concepts, explanations, relationships, source references, and approval state.

### Retrieval Items
Individual questions/exercises generated from approved knowledge. One concept may have multiple items; one item may connect multiple concepts.

Each retrieval item has its own FSRS state.

**Owner Decision D7 (2026-12-11):**
- Newly generated retrieval items are scheduled for their **first recall 24 hours after creation** (`Due = CreatedAt + 24h`) rather than immediately due at capture time, so uploading notes does not immediately nag the learner to recall what they just read. Optional on-demand early practice of newly captured items may be started explicitly without inflating due/overdue counts or triggering reminders.
- FSRS runs in **day-scale spaced-repetition mode** (short-term intra-day learning steps disabled) so a learner's confirmed recall rating immediately schedules the item along FSRS's multi-day retention curve rather than bouncing back minutes later.
- Never-reviewed `New` items are never counted as `overdue`, and items whose scheduled `Due` time is in the future are never counted as `due`.

Generate approximately 1–3 useful retrieval items per meaningful concept as a starting heuristic, not a rigid quota. Avoid redundant or excessive questions.

## 7. Review methodology

Use a mixed review format with four exercise types:

- Recall: retrieve a fact or definition.
- Explanation: explain why/how something works.
- Application: apply knowledge to a scenario.
- Connection: relate multiple concepts, including concepts from different subjects.

Free response is the default. Multiple choice may be used selectively but must not replace active retrieval.

## 8. Recall review experience

The application is an **FSRS-driven recall companion**, not a forced daily habit-checklist platform. When FSRS determines no items are due for recall, the workspace and notifications remain calm and silent while showing when the next recall is scheduled.

Initial configurable defaults (workload guardrails when items are due):
- Target session duration: 10 minutes.
- Maximum due items per session: 20.
- Maximum new items per day: 5.
- Desired retention: 90%.

Recall session behavior:
1. Select items whose FSRS `Due <= now` (prioritizing reviewed items with the highest forgetting risk / lowest estimated retrievability and earliest due timestamp).
2. Mix subjects, concepts, and exercise types when sensible.
3. Introduce due `New` items (past their 24h initial recall delay) within the daily new-item cap; support explicit opt-in early practice for fresh `New` items without altering due counts.
4. Present one question at a time.
5. Permit purposeful conversational follow-ups.
6. Give concise, useful feedback.
7. Show predicted FSRS next-recall intervals on `Again`, `Hard`, `Good`, and `Easy`, record answer, evaluation, final rating, and updated scheduling state, and confirm when the item is scheduled next.
8. Communicate remaining due backlog (or caught-up next-recall time) accurately when a session completes or ends.

Uncompleted items remain due. Do not silently discard or reschedule them. Persist session progress so sessions can be resumed or ended safely.

## 9. Answer evaluation

Evaluate:
- Factual correctness
- Conceptual understanding
- Completeness
- Misconceptions
- Relevance to the prompt

Ground evaluation in the approved retrieval item, rubric, structured knowledge, and source material. Do not treat arbitrary model knowledge as authoritative when it conflicts with the user's material.

Feedback should explain important omissions or misconceptions. The AI may suggest an FSRS rating, but the user confirms or overrides it.

A correct answer can still have been difficult to recall. Semantic correctness and subjective recall effort are distinct.

FSRS grades:
- Again: failed recall.
- Hard: recalled with significant difficulty.
- Good: recalled successfully with reasonable effort.
- Easy: recalled effortlessly.

## 10. Conversational follow-up

Ask a follow-up when it helps clarify partial understanding, expose a misconception, connect concepts, or explore an application.

**Owner Decision D2 (2026-12-05):** Preserve strict verbatim source-evidence citations for grounding, while allowing the LLM to author genuine source-grounded retrieval questions (`Recall`, `Explanation`, `Application`, `Connection`), concise natural-language pedagogical feedback, and purposeful, optional/skippable conversational follow-up questions (bounded to 1–2 turns per item) instead of rigid deterministic string templates.

Do not prolong every question unnecessarily. A conversational follow-up does not automatically create another scheduled retrieval item. New retrieval items must be explicitly generated and persisted.

## 11. Progress

Provide basic indicators:
- Concepts captured
- Active retrieval items
- Due/overdue count (excluding future items and never counting unreviewed `New` items as overdue)
- Upcoming recall schedule (next recall time and 7-day / 30-day due forecast)
- Review history (including resulting next-recall schedule)
- Accuracy trends
- Frequently missed concepts

Avoid a complex analytics suite.

## 12. User controls

The user should be able to:
- Edit and correct concepts.
- Approve or reject flagged knowledge.
- Edit, deactivate, or suspend retrieval items.
- Confirm or override suggested ratings.
- Adjust daily workload and desired retention.
- Review source provenance and review history.

## 13. Product success criteria

The MVP is successful when the user can complete this full path:

1. Submit natural-language learning notes.
2. See the original source preserved.
3. Receive structured concepts and relationships.
4. Review or correct flagged knowledge.
5. Generate source-linked retrieval exercises.
6. Receive an FSRS-timed notification (or open the workspace) when items become due for recall.
7. Answer questions in free response.
8. Receive grounded feedback.
9. Confirm recall difficulty with visible FSRS interval previews.
10. Have FSRS update the item's multi-day schedule and display when it will be recalled next.
11. See review history and upcoming recall workload.

## 14. Product principles

- Minimize capture friction.
- Preserve source material and provenance.
- Prefer meaningful questions over question quantity.
- Favor active retrieval over recognition.
- Keep AI advisory where deterministic logic or user judgment is better.
- Avoid overwhelming the user with review debt.
- Build the smallest useful product first.

## 15. Owner decisions record (2026-12-05 — Milestone 12+)

On **2026-12-05**, the human owner approved the following five product and engineering decisions (accepting the orchestrator's recommendations):

- **D1 — Retire A2UI from the MVP review flow:** Replace the deterministic A2UI layer in the review workflow with ordinary, deterministic React/MUI components for the conversational review experience (`#134`).
- **D2 — Grounded pedagogical generation, feedback, and optional multi-turn follow-ups:** Retain strict verbatim source-evidence citations and fail-closed schema validation while allowing the LLM to author source-grounded retrieval questions, natural pedagogical feedback, and optional/skippable 1–2 turn follow-ups (`#135`).
- **D3 — Selective auto-acceptance & compact review inbox:** Auto-accept high-confidence, unflagged, source-grounded concepts (without requiring verbatim `Definition` inside `Evidence`) and relationships by default; surface only flagged/low-confidence items in a compact topic-grouped review inbox while keeping edit/reject controls accessible everywhere (`#136`).
- **D4 — Proactive review reminders (Tier 1 in-app + Tier 2 Email):** Pair in-app due indicators and tab badges (Tier 1) with opt-in email notifications triggered by an idempotent external schedule (Tier 2) rather than Web Push first (`#137`). Payloads must include only due counts, topic titles (or generic reminder), and a direct link into review—never raw notes or answers. *(Dispatch semantics refined by D7c on 2026-12-11.)*
- **D5 — Adopt Impeccable (dev-time only):** Author `PRODUCT.md` and `DESIGN.md` and use [Impeccable](https://impeccable.style/) as a dev-time frontend design guardrail with zero runtime dependency (`#138`).
- **D6 — PWA + iOS Web Push review reminders & GitHub Actions dispatch trigger (2026-12-06 — Milestone 13):** Extend the existing React/Vite web application into an installable Progressive Web App (PWA) with opt-in W3C Web Push (VAPID) review reminders targeting iOS 16.4+ Home Screen apps, Android, and desktop browsers (`#148`–`#152`), alongside the existing email channel, triggered multiple times daily via a cold-start-safe GitHub Actions `schedule` workflow calling `POST /api/v1/internal/reminders/dispatch` (skipping cleanly until owner secrets are provisioned). Push notification payloads must remain strictly privacy-safe (due counts, generic reminder text, and a same-origin Review deep-link—never raw notes or answers). A separate native mobile app remains out of scope.
- **D7 — FSRS-First Recall Scheduling, Due-Time Notifications & Schedule Transparency (2026-12-11 — Milestone 15, `#168`–`#171`):** Realign the application and specification away from a "daily review platform" feel and back to FSRS-driven recall notifications:
  - **D7a (Initial recall delay):** Initialize newly generated retrieval items with `Due = CreatedAt + 24h` so freshly captured notes are scheduled for first recall ~24 hours later rather than immediately due; allow explicit opt-in early practice without counting future/capped `New` items as due or overdue (`#168`, `#171`).
  - **D7b (Day-scale FSRS scheduling & accurate due/overdue counts):** Disable FSRS short-term intra-day learning steps (`EnableShortTerm = false`) so confirmed recall ratings immediately schedule multi-day FSRS intervals without 10-minute bounce-back; ensure never-reviewed `New` items are never counted as `overdue` and `TotalDueCount` reflects genuinely due selectable items (`#168`).
  - **D7c (Render-safe FSRS due-time notifications via multi-daily GitHub Actions polling):** Keep the zero-cost Render free-tier + GitHub Actions scheduled polling topology (`dispatch-review-reminders.yml`, running multiple times daily / hourly with cold-start retries), but replace the strict once-per-calendar-day lock with per-user/per-channel due-time watermark deduplication (`LatestDueAtNotified`). Notifications stay strictly silent when zero FSRS items are due, fire within the user's active hours when newly due items cross their FSRS `Due` timestamp (even later the same day), and never spam duplicate alerts for already-notified items (`#169`).
  - **D7d (FSRS schedule visibility & recall-focused UX):** Expose FSRS interval previews on `Again`/`Hard`/`Good`/`Easy`, post-rating next-recall confirmation, per-item FSRS state/due date, review-history resulting schedule, safe session ending (`POST /end`), an **Upcoming recalls** forecast on `ProgressDashboard`, caught-up `"next recall in …"` home banner, and recall-focused wording throughout (`#170`, `#171`).
- **D8 — Modular Image-to-Text Note Extraction using GPT-6 Luna (2026-12-13 — Milestone 17, `#182`–`#186`):** Add an optional, feature-flagged 4th AI workflow (`ImageTextExtraction`) enabling users to photograph or upload handwritten notes and typed/printed material (slides, books, screenshots) and extract structured Markdown into `CaptureCard` before saving:
  - **Modular & opt-in:** Mirrors `KnowledgeProcessing`, `RetrievalItemGeneration`, and `ReviewEvaluation` in `appsettings.json` and `Program.cs` using `gpt-6-luna` via OpenAI `/v1/responses` (`input_image` + `input_text`, `store: false`, strict `json_schema`, `OpenAiResponseMetadataReader` telemetry) with an `UnavailableImageTextExtractor` fallback when disabled/unconfigured.
  - **Ephemeral images only:** Uploaded images are never stored in PostgreSQL or object storage (no Supabase Storage bucket, no image-blob DB schema changes). Only user-verified extracted Markdown is persisted into `LearningSource.OriginalContent` via `CaptureAndProcessService`.
  - **Format preservation & deterministic post-processing:** Canonical output is structured Markdown (headings, bullets, nested hierarchy, numbered lists, callouts) returned alongside structured `warnings` and `hasIllegibleText` (`[illegible]` markers), normalized by a deterministic C# post-processor outside the LLM prompt.
  - **Token efficiency & early benchmark spike:** Keep prompt context lean (~150–250 tokens, optional ~10-token Subject/Topic hint), default to low-overhead reasoning (`reasoning.effort: "none"` or benchmark-validated `"low"`) with per-page higher-accuracy retry, preprocess images client-side (EXIF orientation, downscale, compress, strip EXIF/GPS), send one image per API call with bounded concurrency, and run an early controlled accuracy/token benchmark spike (`#184`) before locking defaults.
  - **Mobile-first per-page verification & guardrails:** Follow `DESIGN.md` with an unobtrusive `"Extract from photos"` entry in `CaptureCard`, bounded multi-image staging (5–8 images, reorder, rotate 90°, remove, transmission notice), a per-page verification stepper (compact expandable/zoomable image peek on mobile; side-by-side on desktop; `warnings`/`[illegible]` chips; per-page Edit, Retry higher accuracy, and Remove), final Insert/Append merge into `CaptureCard`, strict server-side `ICurrentUser`, `IProviderConsentGate`, magic-byte/MIME/size validation, no raw image/text logging, and deterministic fakes in CI.


