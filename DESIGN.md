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
---

# Design System: Personal Learning & Retention Platform

This document mirrors the source-of-truth MUI theme factory (`createAppTheme`) in [`web/src/theme.ts`](web/src/theme.ts), theme-mode persistence in [`web/src/themeMode.tsx`](web/src/themeMode.tsx), and workspace layout conventions in [`web/src/App.tsx`](web/src/App.tsx).

## Visual Direction

**Crisp, modern, mobile-first study workspace.** High-contrast neutral surfaces, refined indigo-blue accents, subtle `1px` hairline borders, and zero-elevation layering. Both **Light** and **Dark** modes are first-class citizens, switchable immediately from **Settings → Appearance** and persisted in `localStorage` (initializing from `prefers-color-scheme: dark` when no stored preference exists).

- **Light & Dark modes:** Use semantic MUI palette tokens (`background.default`, `background.paper`, `text.primary`, `text.secondary`, `divider`, `primary.main`, `alpha(...)`) everywhere. Never hardcode light-only hex colors (`#FFFFFF`, `#F8FAFC`, `#F1F5F9`, `#E2E8F0`) in components.
- **Flat hierarchy:** `MuiPaper` and `MuiCard` default to `elevation: 0` with `variant: 'outlined'` and `divider` borders. Avoid nested cards inside cards; use `Divider` or subtle `alpha(...)` inset regions instead.
- **PWA & browser chrome sync:** `<meta name="theme-color">` and document `color-scheme` update dynamically whenever the active theme mode changes.
- **Accessibility & touch targets:** Maintain WCAG AA text contrast and visible `:focus-visible` outlines in both modes. Interactive controls on mobile-first shells and settings should meet a `>= 44px` minimum touch-target height.

## Color Palette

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

Use MUI semantic palette colors (`error`, `warning`, `info`, `success`) only for genuine status alerts and overdue badges.

## Typography Scale

Font stack: `"Inter", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif`.

| Variant | Size | Weight | Line Height | Tracking | Usage |
| --- | --- | --- | --- | --- | --- |
| `h4` | `1.5rem` | `650` | `1.3` | `-0.02em` | Major view headings |
| `h5` | `1.15rem` | `600` | `1.35` | `-0.015em` | Section titles (capture, sources, auth, settings) |
| `h6` | `1rem` | `600` | `1.4` | — | App bar title, sub-section headings |
| `body1` | `0.95rem` | `400` | `1.6` | — | Primary reading text, notes, prompts |
| `body2` | `0.875rem` | `400` | `1.5` | — | Helper text, descriptions, feedback |
| `button` | — | `550` | — | — | `textTransform: 'none'` on all buttons |

Keep all interactive and content-bearing text at or above `11px` (`0.7rem` minimum for keyboard shortcut chips).

## Shape, Spacing, and Layout

- **Theme base radius:** `shape.borderRadius: 10` (`10px`).
- **Component radii:**
  - Buttons, toggle buttons, & outlined inputs: `8px` (`styleOverrides.root.borderRadius: 8`).
  - Alerts: `10px`.
  - Cards (`MuiCard`): `12px` with `divider` border.
  - Primary workspace `Paper` containers: `sx={{ borderRadius: 3 }}` (with `p: { xs: 2.5, sm: 3.5 }`).
- **Mobile-first shell direction:** Design for comfortable thumb reach and `>= 44px` touch targets on mobile viewports (including safe-area insets for installed PWAs) while keeping desktop layouts crisp and uncluttered (`Container maxWidth="md"`).
- **Navigation & Sources direction:** Keep Capture uncluttered in the primary workspace, with a dedicated Sources view/page planned for browsing and managing saved sources without crowding note capture.
- **Form defaults:** `MuiTextField` defaults to `variant="outlined"` and `size="small"`. `MuiButton` defaults to `disableElevation: true` and `paddingInline: 16`.
