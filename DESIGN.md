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

<!-- impeccable:design-map -->
Name: Personal Learning & Retention Platform
Colors: primary: light.primary #1E40AF; secondary: light.secondary #475569; neutral: light.background-default #F8FAFC; primary: dark.primary #60A5FA; neutral: dark.background-default #0B1120
Fonts: Inter (body, h4, h5, h6, body2, button, shortcut)
Type sizes: body 0.95rem, h4 1.5rem, h5 1.15rem, h6 1rem, body2 0.875rem, shortcut 0.7rem
Spacing: xs 4px, sm 8px, md 16px, lg 24px, xl 32px
Radius: control 8px, base 10px, card 12px, section 24px
North Star: "The Calm Study Desk"
Rules:
- The Semantic Token Rule. Every component surface, border, and label resolves through MUI semantic palette tokens (`background.default`, `background.paper`, `text.primary`, `text.secondary`, `divider`, `primary.main`, `alpha(...)`); never hardcode light-only hex values (`#FFF...
- The Earned Status Rule. Reserve MUI semantic status colors (`error`, `warning`, `info`, `success`) strictly for genuine status alerts, validation feedback, and overdue recall badges.
- The No Nested Cards Rule. Avoid placing outlined cards inside outlined cards; separate internal groups with `Divider` or subtle `alpha(...)` inset regions instead.
Elevation:
- Zero elevation: MuiPaper
- Surface layering: Step from canvas (background.default) to primary surfaces (background.paper with 1px solid divider border) to subtle inset regions (surface.subtle / alpha(...)) for learner answer bubbles and secondary panels.
Don't:
- Don't hardcode light-only hex colors (`#FFFFFF`, `#F8FAFC`, `#F1F5F9`, `#E2E8F0`) in React components.
- Don't nest outlined cards inside outlined cards; use `Divider` or `surface.subtle` / `alpha(...)` inset regions instead.
- Don't use `error`, `warning`, `info`, or `success` palette colors decoratively outside genuine status alerts or overdue recall badges.
- Don't render interactive or content-bearing text below `11px` (`0.7rem` floor for shortcut chips).
Do:
- Do use semantic MUI palette tokens (`background.default`, `background.paper`, `text.primary`, `text.secondary`, `divider`, `primary.main`, `alpha(...)`) for all surfaces and text so Light and Dark modes stay in parity.
- Do enforce `>= 44px` minimum touch-target height on interactive mobile controls, auth actions, settings toggles, and clickable topic chips.
- (+2 more)
Components (9): Buttons (`MuiButton`, `MuiIconButton`), Chips (`MuiChip`), Alerts (`MuiAlert`), Primary Button, Secondary Outlined Button, Appearance Toggle Group, Outlined Text Input, Primary Navigation Bar, Due Review Strip
Map: web/src/theme.ts
Map: web/src/themeMode.tsx
Map: web/src/App.tsx
Map: web/src/fonts.css
Full: .impeccable/design-full.md (read a section when you need its detail)
