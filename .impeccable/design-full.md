---
name: Personal Learning & Retention Platform
description: Warm, mobile-first study workspace with Light, Dark, and System modes, paper/stone neutral surfaces, refined indigo accents, WCAG AA interactive contrast, and self-hosted Source Sans 3 typography.
colors:
  light:
    primary: "#3730A3"
    primary-dark: "#312E81"
    primary-light: "#4F46E5"
    secondary: "#57534E"
    error: "#B91C1C"
    error-dark: "#991B1B"
    error-light: "#DC2626"
    warning: "#A14908"
    warning-dark: "#92400E"
    warning-light: "#D97706"
    info: "#1E40AF"
    info-dark: "#1E3A8A"
    info-light: "#3B82F6"
    success: "#166534"
    success-dark: "#14532D"
    success-light: "#15803D"
    background-default: "#F7F4EE"
    background-paper: "#FFFDF9"
    surface-subtle: "#F0EBE2"
    interactive-border: "#857B6E"
    interactive-border-hover: "#57534E"
    text-primary: "#1C1917"
    text-secondary: "#57534E"
    divider: "#E4DDD2"
    theme-color: "#FFFDF9"
  dark:
    primary: "#93A8FF"
    primary-dark: "#758DF8"
    primary-light: "#B4C2FF"
    secondary: "#A8A29E"
    error: "#F87171"
    error-dark: "#EF4444"
    error-light: "#FCA5A5"
    warning: "#FBBF24"
    warning-dark: "#F59E0B"
    warning-light: "#FCD34D"
    info: "#7FA8F8"
    info-dark: "#5A8DF4"
    info-light: "#A8C5FA"
    success: "#4ADE80"
    success-dark: "#22C55E"
    success-light: "#86EFAC"
    background-default: "#141210"
    background-paper: "#1C1917"
    surface-subtle: "#26221E"
    interactive-border: "#7A7267"
    interactive-border-hover: "#A8A29E"
    text-primary: "#F5F2EB"
    text-secondary: "#B5ADA3"
    divider: "rgba(214, 206, 194, 0.16)"
    theme-color: "#1C1917"
typography:
  body:
    fontFamily: '"Source Sans 3", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontSize: "0.95rem"
    lineHeight: 1.6
  h4:
    fontFamily: '"Source Sans 3", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontSize: "1.5rem"
    fontWeight: 650
    letterSpacing: "-0.02em"
    lineHeight: 1.3
  h5:
    fontFamily: '"Source Sans 3", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontSize: "1.15rem"
    fontWeight: 600
    letterSpacing: "-0.015em"
    lineHeight: 1.35
  h6:
    fontFamily: '"Source Sans 3", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontSize: "1rem"
    fontWeight: 600
    lineHeight: 1.4
  body2:
    fontFamily: '"Source Sans 3", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontSize: "0.875rem"
    lineHeight: 1.5
  button:
    fontFamily: '"Source Sans 3", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontWeight: 550
  shortcut:
    fontFamily: '"Source Sans 3", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'
    fontSize: "0.7rem"
rounded:
  inline: "4px"
  base: "4px"
  control: "8px"
  card: "12px"
  section: "16px"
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
    rounded: "{rounded.control}"
    typography: "{typography.body2}"
    padding: "6px 16px"
---

# Design System: Personal Learning & Retention Platform

This document mirrors the source-of-truth MUI theme factory (`createAppTheme`) in [`web/src/theme.ts`](web/src/theme.ts), shared panel wrapper in [`web/src/SectionPaper.tsx`](web/src/SectionPaper.tsx), theme-mode persistence in [`web/src/themeMode.tsx`](web/src/themeMode.tsx), and workspace layout conventions in [`web/src/App.tsx`](web/src/App.tsx).

## Overview

**Creative North Star: "The Calm Study Desk"**

A warm, mobile-first study workspace built for long-term retention rather than visual spectacle. Unbleached paper and warm stone neutral surfaces, refined indigo accents, subtle `1px` hairline structural borders, accessible interactive control borders, and zero-elevation layering keep attention on captured notes and one-at-a-time retrieval prompts.

**Light**, **Dark**, and **System** appearance modes are first-class citizens, switchable immediately from **Settings → Appearance**. Selecting **System** clears the manual `localStorage` override (`learning-platform.theme-mode`) and tracks live `matchMedia('(prefers-color-scheme: dark)')` changes. A tiny synchronous pre-paint script in `web/index.html` sets `color-scheme`, initial canvas `background-color`, `<meta name="theme-color">`, and `<meta name="apple-mobile-web-app-status-bar-style">` before React mounts to prevent Dark-mode startup flashes.

**Key Characteristics:**
- Zero-elevation flat hierarchy using `1px` hairline `divider` rules for structure, `interactiveBorder` tokens (`>= 3.4:1` WCAG 1.4.11) for interactive controls, and `surface.subtle` for inset regions.
- First-class Light, Dark, and System modes powered exclusively by semantic MUI palette tokens.
- Calm, FSRS-honest retention hierarchy with tabular numbers (`tabular-nums`) and no marketing or gamification chrome.
- Mobile-first ergonomics with `>= 44px` interactive touch targets, consistent `:focus-visible` outlines, targeted `prefers-reduced-motion: reduce` support, and safe-area-aware PWA navigation.

## Colors

Warm paper and stone neutrals frame reading content while a refined indigo accent carries primary actions, active navigation, and focus indicators.

### Light Mode

| Token | Value | Usage |
| --- | --- | --- |
| `primary.main` | `#3730A3` | Primary actions, active navigation state, focus rings |
| `primary.dark` | `#312E81` | Hover/active state for primary controls |
| `primary.light` | `#4F46E5` | Subtle primary accents |
| `secondary.main` | `#57534E` | Secondary actions, sign out, muted controls |
| `error.main` | `#B91C1C` | Error alerts, validation, `Incorrect` verdict (`>= 5.79:1` on 6% tint) |
| `error.dark` | `#991B1B` | Pressed/dark error state |
| `error.light` | `#DC2626` | Light error accent |
| `warning.main` | `#A14908` | Overdue badges, warning alerts (`5.09:1` on `surface.subtle`, `5.45:1` on 6% tint) |
| `warning.dark` | `#92400E` | Pressed/dark warning state |
| `warning.light` | `#D97706` | Light warning accent |
| `info.main` | `#1E40AF` | Informational notices (`>= 7.81:1` on 6% tint) |
| `info.dark` | `#1E3A8A` | Pressed/dark info state |
| `info.light` | `#3B82F6` | Light info accent |
| `success.main` | `#166534` | Confirmation alerts, `Correct` verdict (`>= 6.42:1` on 6% tint) |
| `success.dark` | `#14532D` | Pressed/dark success state |
| `success.light` | `#15803D` | Light success accent |
| `background.default` | `#F7F4EE` | Warm paper page canvas |
| `background.paper` | `#FFFDF9` | Sticky header, cards, outlined inputs, `theme-color` |
| `surface.subtle` | `#F0EBE2` | Consistent inset surface for answer bubbles, previews, and stat tiles |
| `interactiveBorder.main` | `#857B6E` | Resting borders on inputs, toggles, rating cards, bordered icon buttons (`4.09:1` on paper) |
| `interactiveBorder.hover` | `#57534E` | Hover borders on interactive controls (`7.51:1` on paper) |
| `text.primary` | `#1C1917` | Headings, body copy, primary labels (`17.21:1` on paper) |
| `text.secondary` | `#57534E` | Helper text, metadata captions, secondary labels (`7.51:1` on paper) |
| `divider` | `#E4DDD2` | Structural hairlines only (cards, header rule, list dividers) |

### Dark Mode

| Token | Value | Usage |
| --- | --- | --- |
| `primary.main` | `#93A8FF` | Primary actions, active navigation state, focus rings |
| `primary.dark` | `#758DF8` | Hover/active state for primary controls |
| `primary.light` | `#B4C2FF` | Subtle primary accents |
| `secondary.main` | `#A8A29E` | Secondary actions, sign out, muted controls |
| `error.main` | `#F87171` | Error alerts, validation, `Incorrect` verdict (`>= 5.30:1` on 12% tint) |
| `error.dark` | `#EF4444` | Pressed/dark error state |
| `error.light` | `#FCA5A5` | Light error accent |
| `warning.main` | `#FBBF24` | Overdue badges, warning alerts (`>= 8.11:1` on 12% tint) |
| `warning.dark` | `#F59E0B` | Pressed/dark warning state |
| `warning.light` | `#FCD34D` | Light warning accent |
| `info.main` | `#7FA8F8` | Informational notices (`>= 6.04:1` on 12% tint) |
| `info.dark` | `#5A8DF4` | Pressed/dark info state |
| `info.light` | `#A8C5FA` | Light info accent |
| `success.main` | `#4ADE80` | Confirmation alerts, `Correct` verdict (`>= 7.86:1` on 12% tint) |
| `success.dark` | `#22C55E` | Pressed/dark success state |
| `success.light` | `#86EFAC` | Light success accent |
| `background.default` | `#141210` | Warm ink-stone page canvas |
| `background.paper` | `#1C1917` | Sticky header, cards, outlined inputs, `theme-color` |
| `surface.subtle` | `#26221E` | Consistent inset surface for answer bubbles, previews, and stat tiles |
| `interactiveBorder.main` | `#7A7267` | Resting borders on inputs, toggles, rating cards, bordered icon buttons (`3.69:1` on paper) |
| `interactiveBorder.hover` | `#A8A29E` | Hover borders on interactive controls (`6.93:1` on paper) |
| `text.primary` | `#F5F2EB` | Headings, body copy, primary labels (`15.64:1` on paper) |
| `text.secondary` | `#B5ADA3` | Helper text, metadata captions, secondary labels (`7.89:1` on paper) |
| `divider` | `rgba(214, 206, 194, 0.16)` | Structural hairlines only (cards, header rule, list dividers) |

### Named Rules

**The Semantic Token Rule.** Every component surface, border, and label resolves through MUI semantic palette tokens (`background.default`, `background.paper`, `surface.subtle`, `interactiveBorder.main`, `interactiveBorder.hover`, `text.primary`, `text.secondary`, `divider`, `primary.main`, `alpha(...)`); never hardcode light-only hex values.

**The Earned Status Rule.** Reserve MUI semantic status colors (`error`, `warning`, `info`, `success`) strictly for genuine status alerts, validation feedback, and overdue recall badges.

## Typography

**Body & UI Font:** `"Source Sans 3", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif` (self-hosted variable WOFF2, weights `200 900`, latin + latin-ext in [`web/src/fonts.css`](web/src/fonts.css)). Warm humanist legibility paired with tight display tracking and generous `1.6` body leading supports sustained reading and recall.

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
- **Spacing rhythm:** `4px` (`xs`) micro-gaps, `8px` (`sm`) chip and control clusters, `16px` (`md`) form and card internals, `24px` (`lg`) major section spacing, and `20px` / `28px` (`p: { xs: 2.5, sm: 3.5 }`) inside primary workspace panels via `SectionPaper`.
- **Workspace focus:** Keep Capture uncluttered in the primary workspace with optional metadata collapsed by default, and route browsing and provenance management to the dedicated Sources view.

## Elevation & Depth

Strictly flat with hairline framing and subtle tonal layering — **no drop shadows** on cards, headers, or buttons.

- **Zero elevation:** `MuiPaper`, `SectionPaper`, `MuiCard`, and `MuiButton` default to `elevation: 0` / `disableElevation: true`.
- **Surface layering:** Step from canvas (`background.default`) to primary surfaces (`background.paper` with `1px solid divider` border) to subtle inset regions (`surface.subtle`) for learner answer bubbles, previews, and secondary panels.

**The No Nested Cards Rule.** Avoid placing outlined cards inside outlined cards; separate internal groups with `Divider` or `surface.subtle` inset regions instead.

## Shapes

`theme.shape.borderRadius` is rebased to `4` (4px unit) so numeric MUI `sx={{ borderRadius: ... }}` values form a clean, concentric hierarchy:

- **Inline & tiny elements (`borderRadius: 1` -> `4px`):** Inline code blocks and compact highlights.
- **Controls, inset panels, alerts & `BrandMark` (`borderRadius: 2` -> `8px`):** `MuiButton`, `MuiIconButton`, `MuiToggleButton`, `MuiOutlinedInput`, `MuiChip`, `MuiAlert`, `BrandMark` (`30×30px`), and `surface.subtle` inset panels.
- **Cards & message bubbles (`borderRadius: 3` -> `12px`):** `MuiCard`, `DueReviewStrip`, and review message bubbles.
- **Primary workspace sections (`borderRadius: 4` -> `16px`):** Top-level `SectionPaper` containers (`p: { xs: 2.5, sm: 3.5 }`) and `SourcesPage` list wrappers with `1px solid divider` border.
- **Progress bars & pills (`999px`):** `LinearProgress` bars and forecast meters.

## Components

### Buttons (`MuiButton`, `MuiIconButton`)
Direct, flat actions with sentence-case labels (`textTransform: 'none'`, weight `550`) and zero drop shadow.
- **Anatomy:** `8px` radius, `16px` inline padding, `minHeight: 44px` on primary and mobile controls (`40px` in compact desktop nav).
- **Bordered IconButtons:** Use `interactiveBorder.main` resting border and `interactiveBorder.hover` on hover.
- **Focus:** `:focus-visible` renders a `2px solid primary.main` outline with `2px` offset.

### Toggle Button Group (`MuiToggleButton`, `MuiToggleButtonGroup`)
Segmented multi-choice switches used for settings such as `Light` / `Dark` / `System` appearance selection.
- **Anatomy:** `8px` radius, `minHeight: 44px`, `minWidth: 92px`, `20px` horizontal padding, `1px solid interactiveBorder.main` border (`interactiveBorder.hover` on hover), weight `550`, sentence case.

### Form Controls (`MuiCheckbox`, `MuiRadio`, `MuiSwitch`, `MuiMenuItem`)
Global `:focus-visible` (`&.Mui-focusVisible, &:focus-visible`) renders a `2px solid primary.main` outline (`2px` offset on checkboxes/radios/switches, `-2px` inset on menu items).

### Outlined Inputs (`MuiTextField`, `MuiOutlinedInput`)
Quiet, bordered form fields defaulting to `variant="outlined"` and `size="small"`.
- **Anatomy:** `background.paper` fill, `8px` radius, `1px solid interactiveBorder.main` resting outline, `primary.main` text caret.
- **States:** Resting hover (when not focused, errored, or disabled) shifts outline to `interactiveBorder.hover`; focus activates `primary.main` border; error uses semantic `error.main` border and helper text.

### Chips (`MuiChip`)
Compact metadata tags, topic filters, and status indicators.
- **Anatomy:** `8px` radius, `outlined` variant by default. Clickable concept/topic chips meet `minHeight: 44px` on mobile (`36px` on desktop) with `tabular-nums` counts; status chips (`overdue`, `Incorrect`) use semantic `warning` / `error` tokens meeting WCAG 1.4.3 (`>= 4.5:1`).

### Cards & Workspace Panels (`MuiCard`, `SectionPaper`, `MuiPaper`)
Calm, bordered containers that separate major tasks without shadow clutter.
- **Anatomy:** `background.paper` fill, `elevation: 0`, `1px solid divider` border. `MuiCard` uses `12px` radius; primary workspace `SectionPaper` containers use `borderRadius: 4` (`16px`) and `p: { xs: 2.5, sm: 3.5 }`.

### Reduced Motion
MUI v9 `motion: { reducedMotion: 'system' }` handles `LinearProgress` static indeterminate geometry (`left: 30%, width: 40%`), `CircularProgress`, and `Skeleton` animations natively without collapsing indeterminate bars to `0px`. Targeted overrides in `MuiCssBaseline`, `MuiSkeleton`, `MuiCollapse`, and button/toggle components disable pulse/wave and collapse decorative transitions to `0ms` while preserving instant state feedback.

### Navigation (Sticky Header & `MobileBottomNav`)
Consistent 5-view workspace navigation (`Capture`, `Sources`, `Review`, `Progress`, `Settings`) with live FSRS due count.
- **Desktop header:** Sticky `background.paper` bar with `1px` bottom `divider`, `30px` `BrandMark` (`8px` radius, `primary.main` on `12%` alpha tile; mirrored by `web/public/favicon.svg`), `h6` title, and inline `Button` controls (`contained primary` for current page, `Review (N)` label with `tabular-nums`).
- **Mobile bottom nav (`< md`):** Fixed bottom bar (`background.paper`, `1px` top `divider`, safe-area aware), 5 equal-width vertical tabs (`minHeight: 56px + safe-area`), `20px` stroke icons, `0.72rem` labels, `primary.main` text over `8%` primary tint when active, and MUI `Badge` on Review when recalls are due.

### Alerts (`MuiAlert`)
Inline, bordered/tinted operational feedback for auth, provider consent, and validation errors.
- **Anatomy:** `8px` radius, `body2` copy, semantic `error` / `warning` / `info` / `success` severity styling.

### Due Review Strip (`DueReviewStrip`) — Signature Component
FSRS-honest recall entry point pinned above the Capture card.
- **Due state (`due > 0`):** Outlined `Paper` (`borderRadius: 3` -> `12px`, `px: 20px`, `py: 14px`, `background.paper`) showing tabular-num ready count, optional `warning` overdue chip, up to 4 clickable concept chips with expandable `+N more`, and a `44px`-tall contained `Start recall` button.
- **Caught-up state (`due === 0`):** Collapses out of its card container into a single quiet `body2` line (`All caught up · next recall ...`) plus an optional text `Practice new items` button when upcoming new items exist.

## Do's and Don'ts

### Do:
- **Do** use semantic MUI palette tokens (`background.default`, `background.paper`, `surface.subtle`, `interactiveBorder.main`, `text.primary`, `text.secondary`, `divider`, `primary.main`) for all surfaces and text so Light and Dark modes stay in parity.
- **Do** enforce `>= 44px` minimum touch-target height on interactive mobile controls, auth actions, settings toggles, and clickable topic chips.
- **Do** keep `MuiPaper`, `SectionPaper`, `MuiCard`, and `MuiButton` flat (`elevation: 0` / `disableElevation: true`) with `:focus-visible` `2px solid primary.main` outlines.
- **Do** use `fontVariantNumeric: 'tabular-nums'` on due counts, navigation badges, and progress metrics.

### Don't:
- **Don't** hardcode light-only hex colors (`#FFFFFF`, `#FFFDF9`, `#F7F4EE`, `#E4DDD2`) in React components.
- **Don't** use structural `divider` borders on interactive controls; use `interactiveBorder.main` / `interactiveBorder.hover`.
- **Don't** nest outlined cards inside outlined cards; use `Divider` or `surface.subtle` inset regions instead.
- **Don't** use `error`, `warning`, `info`, or `success` palette colors decoratively outside genuine status alerts or overdue recall badges.
- **Don't** render interactive or content-bearing text below `11px` (`0.7rem` floor for shortcut chips).
