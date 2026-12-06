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
8. Daily mixed-format review sessions.
9. AI-assisted answer evaluation.
10. User-confirmed recall ratings.
11. Basic progress and review history.
12. ~~A2UI support as a controlled presentation layer~~ **Retired (Owner Decision D1, 2026-12-05):** The conversational review interface uses ordinary, deterministic React/MUI components driven by typed JSON API contracts rather than A2UI.

## 3. Out of scope

Do not implement news aggregation, finance briefings, productivity management, calendar integration, collaborative learning, fine-tuned models, custom model training, dedicated graph databases, vector databases, microservices, Kubernetes, or a native mobile application in the MVP.

## 4. Knowledge capture

Use hybrid capture.

The user may submit free-form text or other supported content without a rigid template. Optional metadata includes subject, topic, source, and tags. The AI may suggest missing metadata.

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

Generate approximately 1–3 useful retrieval items per meaningful concept as a starting heuristic, not a rigid quota. Avoid redundant or excessive questions.

## 7. Review methodology

Use a mixed review format with four exercise types:

- Recall: retrieve a fact or definition.
- Explanation: explain why/how something works.
- Application: apply knowledge to a scenario.
- Connection: relate multiple concepts, including concepts from different subjects.

Free response is the default. Multiple choice may be used selectively but must not replace active retrieval.

## 8. Daily review experience

Initial configurable defaults:
- Target session duration: 10 minutes.
- Maximum due items per session: 20.
- Maximum new items per day: 5.
- Desired retention: 90%.

Daily review behavior:
1. Select due/overdue items.
2. Prioritize forgetting risk and overdue items.
3. Mix subjects and exercise types when sensible.
4. Introduce new items within the cap.
5. Present one question at a time.
6. Permit purposeful conversational follow-ups.
7. Give concise, useful feedback.
8. Record answer, evaluation, final rating, and updated scheduling state.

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
- Due/overdue count
- Review history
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
6. Start a daily review.
7. Answer questions in free response.
8. Receive grounded feedback.
9. Confirm recall difficulty.
10. Have FSRS update the item's schedule.
11. See review history and upcoming workload.

## 14. Product principles

- Minimize capture friction.
- Preserve source material and provenance.
- Prefer meaningful questions over question quantity.
- Favor active retrieval over recognition.
- Keep AI advisory where deterministic logic or user judgment is better.
- Avoid overwhelming the user with review debt.
- Build the smallest useful product first.

## 15. Owner decisions record (2026-12-05 — Milestone 12)

On **2026-12-05**, the human owner approved the following five product and engineering decisions (accepting the orchestrator's recommendations):

- **D1 — Retire A2UI from the MVP review flow:** Replace the deterministic A2UI layer in the review workflow with ordinary, deterministic React/MUI components for the conversational review experience (`#134`).
- **D2 — Grounded pedagogical generation, feedback, and optional multi-turn follow-ups:** Retain strict verbatim source-evidence citations and fail-closed schema validation while allowing the LLM to author source-grounded retrieval questions, natural pedagogical feedback, and optional/skippable 1–2 turn follow-ups (`#135`).
- **D3 — Selective auto-acceptance & compact review inbox:** Auto-accept high-confidence, unflagged, source-grounded concepts (without requiring verbatim `Definition` inside `Evidence`) and relationships by default; surface only flagged/low-confidence items in a compact topic-grouped review inbox while keeping edit/reject controls accessible everywhere (`#136`).
- **D4 — Proactive review reminders (Tier 1 in-app + Tier 2 Daily Email Digest):** Pair in-app due indicators and tab badges (Tier 1) with an opt-in Daily Email Digest triggered by an idempotent external schedule (Tier 2) rather than Web Push first (`#137`). Payloads must include only due counts, topic titles (or generic reminder), and a direct link into review—never raw notes or answers. Specific transactional email provider provisioning remains subject to standard operational setup.
- **D5 — Adopt Impeccable (dev-time only):** Author `PRODUCT.md` and `DESIGN.md` and use [Impeccable](https://impeccable.style/) as a dev-time frontend design guardrail with zero runtime dependency (`#138`).
- **D6 — PWA + iOS Web Push review reminders & GitHub Actions dispatch trigger (2026-12-06 — Milestone 13):** Extend the existing React/Vite web application into an installable Progressive Web App (PWA) with opt-in W3C Web Push (VAPID) review reminders targeting iOS 16.4+ Home Screen apps, Android, and desktop browsers (`#148`–`#152`), alongside the existing Daily Email Digest channel, triggered multiple times daily via a cold-start-safe GitHub Actions `schedule` workflow calling `POST /api/v1/internal/reminders/dispatch` (skipping cleanly until owner secrets are provisioned). Push notification payloads must remain strictly privacy-safe (due counts, generic reminder text, and a same-origin Review deep-link—never raw notes or answers). A separate native mobile app remains out of scope.

