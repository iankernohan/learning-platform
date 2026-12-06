---
name: Personal Learning & Retention Platform
description: Calm, focused study workspace. Cool slate paper surfaces, deep navy primary actions, crisp hairline borders, and zero elevation.
colors:
  primary: "#1E3A5F"
  primary-dark: "#152A45"
  primary-light: "#3B5E8C"
  secondary: "#475569"
  background-default: "#F8FAFC"
  background-paper: "#FFFFFF"
  surface-subtle: "#F1F5F9"
  text-primary: "#0F172A"
  text-secondary: "#475569"
  divider: "#E2E8F0"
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
  section: "30px"
spacing:
  xs: "4px"
  sm: "8px"
  md: "16px"
  lg: "24px"
  xl: "32px"
---

# Design System: Personal Learning & Retention Platform

This document mirrors the source-of-truth MUI theme in [`web/src/theme.ts`](web/src/theme.ts) and the workspace layout conventions in [`web/src/App.tsx`](web/src/App.tsx).

## Visual Direction

**Calm, focused study workspace.** Cool slate-white paper (`#F8FAFC`), crisp white cards (`#FFFFFF`), hairline borders (`#E2E8F0`), and deep navy primary actions (`#1E3A5F`). Surfaces are flat (`elevation: 0` everywhere) and separated by `1px` dividers rather than drop shadows.

- **Light mode only:** `palette.mode: 'light'`. Do not introduce dark-mode neon/glow accents or decorative gradients.
- **Flat hierarchy:** `MuiPaper` and `MuiCard` default to `elevation: 0` with `variant: 'outlined'` and `#E2E8F0` borders. Avoid nested cards inside cards; use `Divider` or subtle `#F8FAFC` / `#F1F5F9` inset regions instead.

## Color Palette

| Token | Hex | Usage |
| --- | --- | --- |
| `primary.main` | `#1E3A5F` | Primary actions, active navigation tab |
| `primary.dark` | `#152A45` | Hover/active state for primary controls |
| `primary.light` | `#3B5E8C` | Subtle primary accents |
| `secondary.main` | `#475569` | Secondary actions, sign out, muted controls |
| `background.default` | `#F8FAFC` | Page canvas and inset neutral panels |
| `background.paper` | `#FFFFFF` | Sticky header, cards, outlined inputs |
| `surface.subtle` | `#F1F5F9` | Learner answer bubbles in [`ReviewFlow.tsx`](web/src/ReviewFlow.tsx) |
| `text.primary` | `#0F172A` | Headings, body copy, primary labels |
| `text.secondary` | `#475569` | Helper text, metadata captions, secondary labels |
| `divider` | `#E2E8F0` | Card borders, header bottom rule, list dividers |

Use MUI semantic palette colors (`error`, `warning`, `info`, `success`) only for genuine status alerts and overdue badges.

## Typography Scale

Font stack: `"Inter", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif`.

| Variant | Size | Weight | Line Height | Tracking | Usage |
| --- | --- | --- | --- | --- | --- |
| `h4` | `1.5rem` | `650` | `1.3` | `-0.02em` | Major view headings |
| `h5` | `1.15rem` | `600` | `1.35` | `-0.015em` | Section titles (capture, sources, auth) |
| `h6` | `1rem` | `600` | `1.4` | — | App bar title, sub-section headings |
| `body1` | `0.95rem` | `400` | `1.6` | — | Primary reading text, notes, prompts |
| `body2` | `0.875rem` | `400` | `1.5` | — | Helper text, descriptions, feedback |
| `button` | — | `550` | — | — | `textTransform: 'none'` on all buttons |

Keep all interactive and content-bearing text at or above `11px` (`0.7rem` minimum for keyboard shortcut chips).

## Shape, Spacing, and Layout

- **Theme base radius:** `shape.borderRadius: 10` (`10px`).
- **Component radii:**
  - Buttons & outlined inputs: `8px` (`styleOverrides.root.borderRadius: 8`).
  - Alerts: `10px`.
  - Cards (`MuiCard`): `12px` with `#E2E8F0` border.
  - Primary workspace `Paper` containers: `sx={{ borderRadius: 3 }}` (with `p: { xs: 2.5, sm: 3.5 }`).
- **Page container:** Sticky top header (`Container maxWidth="md"`, `py: 1.5`) and single-column main workspace (`Container maxWidth="md"`, `py: 4`).
- **Top-level navigation:** Four focused views (`Workspace`, `Review`, `Progress`, `Settings`) plus `Sign out`, with `Review (N)` badge when reviews are due.
- **Form defaults:** `MuiTextField` defaults to `variant="outlined"` and `size="small"`. `MuiButton` defaults to `disableElevation: true` and `paddingInline: 16`.
