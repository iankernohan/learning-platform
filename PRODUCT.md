# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

A personal learner (with multi-user isolation in the data model) who captures free-form study notes and wants to retain that knowledge long-term through active retrieval practice and FSRS spaced repetition.

## Product Purpose

Help the learner move through a calm, end-to-end retention lifecycle:

Capture original learning material -> organize concepts and relationships -> generate source-linked retrieval exercises -> review one question at a time -> evaluate understanding -> update FSRS scheduling state.

## Positioning

Unlike static flashcard apps or daily streak trackers, the platform accepts free-form study notes (typed or extracted from ephemeral photos/screenshots), turns them into source-grounded concepts and relationships with selective human review, and runs mixed-format active retrieval sessions (recall, explanation, application, and cross-concept connection) driven by day-scale FSRS scheduling that stays silent when nothing is due.

## Operating Context

- **Views and workflows:** Five focused workspace views — `Capture`, `Sources`, `Review`, `Progress`, and `Settings` — supporting both desktop (keyboard shortcuts `Ctrl/Cmd+Enter` and `1`–`4`) and mobile-first installable PWA usage.
- **Capture to recall cadence:** Learners capture notes immediately after reading, studying, or photographing handwritten/printed material; newly extracted retrieval items are scheduled for their first recall 24 hours later (with explicit opt-in early practice), followed by short (~10-minute default) FSRS-scheduled recall sessions.
- **Notifications:** Optional Web Push (PWA service worker) and email recall reminders notify only when FSRS recalls are genuinely due and never include raw notes or user answers.

## Workspace Principles

- **Calm, modern, and mobile-first:** High-contrast Light and Dark modes, crisp typography, generous breathing room, `>= 44px` touch targets on mobile controls, and zero decorative clutter, marketing chrome, or gamification noise.
- **Retention-first, FSRS-honest hierarchy:** Surface genuinely due FSRS recalls directly at the top of the workspace (`DueReviewStrip`) and in the primary navigation badge (`Review (N)`) without inflating counts with freshly captured or capped items; when caught up, stay calm and show when the next FSRS recall is scheduled.
- **Capture without friction:** Keep the note-capture form front and center with optional metadata (`Subject`, `Topic`, `Source`, `Tags`) collapsed until requested, dedicate a focused Sources view for browsing saved material, schedule newly extracted items for their first recall in 24 hours (with optional early practice), and preserve every original submission immutably.
- **Selective review inbox:** Auto-accept high-confidence, unflagged, source-grounded concepts and relationships by default; surface only flagged or low-confidence items for explicit review while keeping edit, reject, and provenance controls accessible everywhere.
- **Conversational focus & visible FSRS:** Present one retrieval question at a time in a clean, linear flow with collapsible source evidence, optional/skippable 1–2 turn follow-ups, predicted FSRS next-recall intervals on `Again`, `Hard`, `Good`, `Easy` with keyboard shortcuts (`Ctrl/Cmd+Enter`, `1`–`4`), post-rating next-recall confirmation, and safe session ending.
- **Honest status and consent:** Communicate AI availability, external provider data handling/consent, remaining recall backlog, and upcoming recall schedule plainly and fail closed when unconfigured or unconsented.

## Capabilities and Constraints

- **Stack:** React 19, Vite, TypeScript, and MUI (`@mui/material`) on the frontend; ASP.NET Core Minimal API, EF Core, Supabase Auth, and PostgreSQL on the backend.
- **Ephemeral image-to-text capture (Owner Decision D8):** Optional, feature-flagged workflow for handwritten notes, slides, books, and screenshots with page-by-page user verification before merging extracted Markdown into the capture form; uploaded images are strictly ephemeral and never persisted to PostgreSQL or object storage.
- **Progress, preferences, and reminders:** Includes a learning progress dashboard (source/concept counts, upcoming FSRS recall forecast, and weekly review accuracy), configurable review workload guardrails (target session duration, due/new caps, desired retention), explicit external AI provider consent controls, and opt-in PWA Web Push and email recall reminders.
- **No A2UI runtime:** The conversational review interface uses ordinary, deterministic React/MUI components driven by typed JSON API contracts (Owner Decision D1).
- **Zero runtime design dependency:** `PRODUCT.md`, `DESIGN.md`, and Impeccable checks are strictly dev-time guardrails. Do not add runtime UI libraries, replace MUI, or require LLM API keys for design checks.
- **Privacy and safety:** Never log or leak raw learning notes or user answers in operational telemetry or reminder emails; treat all user-submitted content and AI output as untrusted data validated server-side.
- **Open decisions:** Formal brand commitments (durable product name, brand assets) and a formal accessibility compliance standard are intentionally left unspecified for now.
