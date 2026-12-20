---
name: Personal Learning & Retention Platform
description: Crisp, modern, mobile-first study workspace with Light and Dark modes, high-contrast neutral surfaces, refined indigo-blue accents, and subtle hairline borders.
colors:
  light:
    primary: "#1E40AF"
    primary-dark: "#1E3A8A"
    primary-light: "#3B82F6"
    secondary: "#475569"
    background-default: "#F8FAFC"
    background-paper: "#FFFFFF"
    surface-subtle: "rgba(15, 23, 42, 0.04)"
    text-primary: "#0F172A"
    text-secondary: "#475569"
    divider: "#E2E8F0"
    theme-color: "#FFFFFF"
  dark:
    primary: "#60A5FA"
    primary-dark: "#3B82F6"
    primary-light: "#93C5FD"
    secondary: "#94A3B8"
    background-default: "#0B1120"
    background-paper: "#111827"
    surface-subtle: "rgba(255, 255, 255, 0.05)"
    text-primary: "#F8FAFC"
    text-secondary: "#94A3B8"
    divider: "rgba(148, 163, 184, 0.2)"
    theme-color: "#111827"
typography:
  body:
    fontFamily: '"Inter", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontSize: "0.95rem"
    lineHeight: 1.6
  h4:
    fontFamily: '"Inter", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontSize: "1.5rem"
    fontWeight: 650
    letterSpacing: "-0.02em"
    lineHeight: 1.3
  h5:
    fontFamily: '"Inter", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontSize: "1.15rem"
    fontWeight: 600
    letterSpacing: "-0.015em"
    lineHeight: 1.35
  h6:
    fontFamily: '"Inter", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontSize: "1rem"
    fontWeight: 600
    lineHeight: 1.4
  body2:
    fontFamily: '"Inter", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontSize: "0.875rem"
    lineHeight: 1.5
  button:
    fontFamily: '"Inter", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontWeight: 550
  shortcut:
    fontFamily: '"Inter", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontSize: "0.7rem"
rounded:
  control: "8px"
  base: "10px"
  card: "12px"
  section: "24px"
spacing:
  xs: "4px"
  sm: "8px"
  md: "16px"
  lg: "24px"
  xl: "32px"
components:
  button-primary:
    backgroundColor: "{colors.light.primary}"
    textColor: "{colors.light.background-paper}"
    typography: "{typography.button}"
    rounded: "{rounded.control}"
    padding: "8px 16px"
    height: "44px"
  button-primary-hover:
    backgroundColor: "{colors.light.primary-dark}"
    textColor: "{colors.light.background-paper}"
  button-secondary:
    backgroundColor: "{colors.light.background-paper}"
    textColor: "{colors.light.secondary}"
    typography: "{typography.button}"
    rounded: "{rounded.control}"
    padding: "8px 16px"
    height: "44px"
  toggle-button:
    backgroundColor: "{colors.light.background-paper}"
    textColor: "{colors.light.text-primary}"
    typography: "{typography.button}"
    rounded: "{rounded.control}"
    padding: "8px 20px"
    height: "44px"
  input-outlined:
    backgroundColor: "{colors.light.background-paper}"
    textColor: "{colors.light.text-primary}"
    typography: "{typography.body}"
    rounded: "{rounded.control}"
    padding: "8.5px 14px"
  chip-topic:
    backgroundColor: "{colors.light.background-paper}"
    textColor: "{colors.light.text-primary}"
    typography: "{typography.body2}"
    rounded: "{rounded.control}"
    height: "36px"
  card-surface:
    backgroundColor: "{colors.light.background-paper}"
    textColor: "{colors.light.text-primary}"
    rounded: "{rounded.card}"
    padding: "16px"
  workspace-panel:
    backgroundColor: "{colors.light.background-paper}"
    textColor: "{colors.light.text-primary}"
    rounded: "{rounded.section}"
    padding: "28px"
  alert-banner:
    rounded: "{rounded.base}"
    typography: "{typography.body2}"
    padding: "6px 16px"
---

# Design System: Personal Learning & Retention Platform

This document mirrors the source-of-truth MUI theme factory (`createAppTheme`) in [`web/src/theme.ts`](web/src/theme.ts), theme-mode persistence in [`web/src/themeMode.tsx`](web/src/themeMode.tsx), and workspace layout conventions in [`web/src/App.tsx`](web/src/App.tsx).

## Overview

**Creative North Star: "The Calm Study Desk"**

A crisp, modern, mobile-first study workspace built for long-term retention rather than visual spectacle. High-contrast neutral surfaces, refined indigo-blue accents, subtle `1px` hairline borders, and zero-elevation layering keep attention on captured notes and one-at-a-time retrieval prompts.

Both **Light** and **Dark** modes are first-class citizens, switchable immediately from **Settings → Appearance** and persisted in `localStorage` (initializing from `prefers-color-scheme: dark` when no stored preference exists). `<meta name="theme-color">` and document `color-scheme` update dynamically whenever the active theme mode changes.

**Key Characteristics:**
- Zero-elevation flat hierarchy using `1px` hairline `divider` borders and subtle tonal inset surfaces.
- First-class Light and Dark modes powered exclusively by semantic MUI palette tokens.
- Calm, FSRS-honest retention hierarchy with tabular numbers (`tabular-nums`) and no marketing or gamification chrome.
- Mobile-first ergonomics with `>= 44px` interactive touch targets and safe-area-aware PWA navigation.

## Colors

High-contrast slate neutrals frame reading content while a single refined indigo-blue accent carries primary actions, active navigation, and focus indicators.

### Light Mode

| Token | Value | Usage |
| --- | --- | --- |
| `primary.main` | `#1E40AF` | Primary actions, active navigation state, focus rings |
| `primary.dark` | `#1E3A8A` | Hover/active state for primary controls |
| `primary.light` | `#3B82F6` | Subtle primary accents |
| `secondary.main` | `#475569` | Secondary actions, sign out, muted controls |
| `background.default` | `#F8FAFC` | Page canvas and inset neutral panels |
| `background.paper` | `#FFFFFF` | Sticky header, cards, outlined inputs |
| `surface.subtle` | `rgba(15, 23, 42, 0.04)` | Learner answer bubbles and subtle inset regions |
| `text.primary` | `#0F172A` | Headings, body copy, primary labels |
| `text.secondary` | `#475569` | Helper text, metadata captions, secondary labels |
| `divider` | `#E2E8F0` | Card borders, header bottom rule, list dividers |

### Dark Mode

| Token | Value | Usage |
| --- | --- | --- |
| `primary.main` | `#60A5FA` | Primary actions, active navigation state, focus rings |
| `primary.dark` | `#3B82F6` | Hover/active state for primary controls |
| `primary.light` | `#93C5FD` | Subtle primary accents |
| `secondary.main` | `#94A3B8` | Secondary actions, sign out, muted controls |
| `background.default` | `#0B1120` | Page canvas and inset neutral panels |
| `background.paper` | `#111827` | Sticky header, cards, outlined inputs |
| `surface.subtle` | `rgba(255, 255, 255, 0.05)` | Learner answer bubbles and subtle inset regions |
| `text.primary` | `#F8FAFC` | Headings, body copy, primary labels |
| `text.secondary` | `#94A3B8` | Helper text, metadata captions, secondary labels |
| `divider` | `rgba(148, 163, 184, 0.2)` | Card borders, header bottom rule, list dividers |

### Named Rules

**The Semantic Token Rule.** Every component surface, border, and label resolves through MUI semantic palette tokens (`background.default`, `background.paper`, `text.primary`, `text.secondary`, `divider`, `primary.main`, `alpha(...)`); never hardcode light-only hex values (`#FFFFFF`, `#F8FAFC`, `#F1F5F9`, `#E2E8F0`).

**The Earned Status Rule.** Reserve MUI semantic status colors (`error`, `warning`, `info`, `success`) strictly for genuine status alerts, validation feedback, and overdue recall badges.

## Typography

**Body & UI Font:** `"Inter", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif` (self-hosted variable WOFF2 in [`web/src/fonts.css`](web/src/fonts.css)). Crisp grotesque legibility paired with tight display tracking and generous `1.6` body leading supports sustained reading and recall.

### Hierarchy

| Variant | Size | Weight | Line Height | Tracking | Usage |
| --- | --- | --- | --- | --- | --- |
| `h4` | `1.5rem` | `650` | `1.3` | `-0.02em` | Major view headings |
| `h5` | `1.15rem` | `600` | `1.35` | `-0.015em` | Section titles (capture, sources, auth, settings) |
| `h6` | `1rem` | `600` | `1.4` | — | App bar title, sub-section headings |
| `body1` | `0.95rem` | `400` | `1.6` | — | Primary reading text, notes, prompts |
| `body2` | `0.875rem` | `400` | `1.5` | — | Helper text, descriptions, feedback |
| `button` | — | `550` | — | — | `textTransform: 'none'` on all buttons |

Keep all interactive and content-bearing text at or above `11px` (`0.7rem` minimum for keyboard shortcut chips), and apply `fontVariantNumeric: 'tabular-nums'` to due counts, recall badges, and forecast metrics.

## Layout

- **Primary container:** Centered single-column workspace (`Container maxWidth="md"`, `900px` ceiling) with `Stack spacing={3}` (`24px`) between top-level sections.
- **Responsive shell:** Desktop (`>= 900px`, MUI `md` breakpoint) renders inline top-bar navigation inside the sticky header; mobile (`< 900px`) shifts primary navigation to a fixed bottom bar (`MobileBottomNav`) and reserves bottom padding (`calc(84px + env(safe-area-inset-bottom, 0px))`) plus horizontal/top safe-area insets for installed PWAs.
- **Spacing rhythm:** `4px` (`xs`) micro-gaps, `8px` (`sm`) chip and control clusters, `16px` (`md`) form and card internals, `24px` (`lg`) major section spacing, and `20px` / `28px` (`p: { xs: 2.5, sm: 3.5 }`) inside primary workspace panels.
- **Workspace focus:** Keep Capture uncluttered in the primary workspace with optional metadata collapsed by default, and route browsing and provenance management to the dedicated Sources view.

## Elevation & Depth

Strictly flat with hairline framing and subtle tonal layering — **no drop shadows** on cards, headers, or buttons.

- **Zero elevation:** `MuiPaper`, `MuiCard`, and `MuiButton` default to `elevation: 0` / `disableElevation: true`.
- **Surface layering:** Step from canvas (`background.default`) to primary surfaces (`background.paper` with `1px solid divider` border) to subtle inset regions (`surface.subtle` / `alpha(...)`) for learner answer bubbles and secondary panels.

**The No Nested Cards Rule.** Avoid placing outlined cards inside outlined cards; separate internal groups with `Divider` or subtle `alpha(...)` inset regions instead.

## Shapes

Controlled, consistent corner radii scaled by container hierarchy:

- **Controls (`8px`):** `MuiButton`, `MuiIconButton`, `MuiToggleButton`, `MuiOutlinedInput`, and `MuiChip`.
- **Base & alerts (`10px`):** `theme.shape.borderRadius: 10` and `MuiAlert`.
- **Cards (`12px`):** `MuiCard` with `1px solid divider` border.
- **Due strip (`20px`):** `DueReviewStrip` (`borderRadius: 2.5` on `10px` base -> `25px` / crisp pill-edged panel).
- **Primary workspace sections (`24px`):** Top-level `Paper` containers (`sx={{ borderRadius: 3 }}` with `1px solid divider` border).

## Components

### Buttons (`MuiButton`, `MuiIconButton`)
Direct, flat actions with sentence-case labels (`textTransform: 'none'`, weight `550`) and zero drop shadow.
- **Anatomy:** `8px` radius (`rounded.control`), `16px` inline padding, `minHeight: 44px` on primary and mobile controls (`40px` in compact desktop nav).
- **Variants:** Primary (`contained`, `primary.main` fill with `primary.contrastText`), Secondary (`outlined`, `secondary` or `divider` hairline border), and Text (`text`, inherit/primary label for low-emphasis links).
- **States:** Primary hover shifts to `primary.dark`; `:focus-visible` renders a `2px solid primary.main` outline with `2px` offset; disabled uses MUI standard reduced opacity with non-interactive pointer behavior.

### Toggle Button Group (`MuiToggleButton`, `MuiToggleButtonGroup`)
Segmented binary or multi-choice switches used for settings such as Light/Dark appearance selection.
- **Anatomy:** `8px` radius, `minHeight: 44px`, `minWidth: 100px`, `20px` horizontal padding, `1px solid divider` border, weight `550`, sentence case.
- **States:** Selected state highlights with `primary` tint and `primary.main` text; `:focus-visible` uses a `2px solid primary.main` outline (`2px` offset).

### Outlined Inputs (`MuiTextField`, `MuiOutlinedInput`)
Quiet, bordered form fields defaulting to `variant="outlined"` and `size="small"`.
- **Anatomy:** `background.paper` fill, `8px` radius, `1px solid divider` resting outline, `primary.main` text caret.
- **States:** Hover darkens/brightens outline to `alpha(text.primary, 0.35)`; focus activates `primary.main` border; error uses semantic `error.main` border and helper text.

### Chips (`MuiChip`)
Compact metadata tags, topic filters, and status indicators.
- **Anatomy:** `8px` radius, `outlined` variant by default. Clickable concept/topic chips meet `minHeight: 44px` on mobile (`36px` on desktop) with `tabular-nums` counts; status chips (`overdue`) use `size="small"` with semantic `warning` outline.
- **States:** Hover adds subtle tonal fill on clickable chips; `:focus-visible` shows a `2px solid primary.main` outline (`2px` offset).

### Cards & Workspace Panels (`MuiCard`, `MuiPaper`)
Calm, bordered containers that separate major tasks without shadow clutter.
- **Anatomy:** `background.paper` fill, `elevation: 0`, `1px solid divider` border. `MuiCard` uses `12px` radius; primary workspace `Paper` containers use `borderRadius: 3` (`24px` visual framing) and `20px` / `28px` responsive padding (`p: { xs: 2.5, sm: 3.5 }`).

### Navigation (Sticky Header & `MobileBottomNav`)
Consistent 5-view workspace navigation (`Capture`, `Sources`, `Review`, `Progress`, `Settings`) with live FSRS due count.
- **Desktop header:** Sticky `background.paper` bar with `1px` bottom `divider`, `30px` `BrandMark` (`primary.main` on `12%` alpha tile), `h6` title, and inline `Button` controls (`contained primary` for current page, `Review (N)` label with `tabular-nums`).
- **Mobile bottom nav (`< md`):** Fixed bottom bar (`background.paper`, `1px` top `divider`, safe-area aware), 5 equal-width vertical tabs (`minHeight: 56px + safe-area`), `20px` stroke icons, `0.72rem` labels, `primary.main` text over `8%` primary tint when active, and MUI `Badge` on Review when recalls are due.

### Alerts (`MuiAlert`)
Inline, bordered/tinted operational feedback for auth, provider consent, and validation errors.
- **Anatomy:** `10px` radius (`rounded.base`), `body2` copy, semantic `error` / `warning` / `info` / `success` severity styling.

### Due Review Strip (`DueReviewStrip`) — Signature Component
FSRS-honest recall entry point pinned above the Capture card.
- **Due state (`due > 0`):** Outlined `Paper` (`px: 20px`, `py: 14px`, `background.paper`) showing tabular-num ready count, optional `warning` overdue chip, up to 4 clickable concept chips with expandable `+N more`, and a `44px`-tall contained `Start recall` button.
- **Caught-up state (`due === 0`):** Collapses out of its card container into a single quiet `body2` line (`All caught up · next recall ...`) plus an optional text `Practice new items` button when upcoming new items exist.

## Do's and Don'ts

### Do:
- **Do** use semantic MUI palette tokens (`background.default`, `background.paper`, `text.primary`, `text.secondary`, `divider`, `primary.main`, `alpha(...)`) for all surfaces and text so Light and Dark modes stay in parity.
- **Do** enforce `>= 44px` minimum touch-target height on interactive mobile controls, auth actions, settings toggles, and clickable topic chips.
- **Do** keep `MuiPaper`, `MuiCard`, and `MuiButton` flat (`elevation: 0` / `disableElevation: true`) with `1px solid divider` borders and `:focus-visible` `2px solid primary.main` outlines.
- **Do** use `fontVariantNumeric: 'tabular-nums'` on due counts, navigation badges, and progress metrics.

### Don't:
- **Don't** hardcode light-only hex colors (`#FFFFFF`, `#F8FAFC`, `#F1F5F9`, `#E2E8F0`) in React components.
- **Don't** nest outlined cards inside outlined cards; use `Divider` or `surface.subtle` / `alpha(...)` inset regions instead.
- **Don't** use `error`, `warning`, `info`, or `success` palette colors decoratively outside genuine status alerts or overdue recall badges.
- **Don't** render interactive or content-bearing text below `11px` (`0.7rem` floor for shortcut chips).
