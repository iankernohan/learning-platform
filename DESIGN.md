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
    warning: "#B45309"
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

<!-- impeccable:design-map -->
Name: Personal Learning & Retention Platform
Colors: primary: light.primary #3730A3; secondary: light.secondary #57534E; neutral: light.background-default #F7F4EE; subtle: light.surface-subtle #F0EBE2; border: light.interactive-border #857B6E; error: light.error #B91C1C; primary: dark.primary #93A8FF; neutral: dark.background-default #141210; subtle: dark.surface-subtle #26221E; border: dark.interactive-border #7A7267
Fonts: Source Sans 3 (body, h4, h5, h6, body2, button, shortcut)
Type sizes: body 0.95rem, h4 1.5rem, h5 1.15rem, h6 1rem, body2 0.875rem, shortcut 0.7rem
Spacing: xs 4px, sm 8px, md 16px, lg 24px, xl 32px
Radius: base/inline 4px, control/inset/BrandMark 8px, card 12px, section 16px
North Star: "The Calm Study Desk"
Rules:
- The Semantic Token Rule. Every component surface, border, and label resolves through MUI semantic palette tokens (`background.default`, `background.paper`, `surface.subtle`, `interactiveBorder.main`, `interactiveBorder.hover`, `text.primary`, `text.secondary`, `divider`, `primary.main`, `alpha(...)`); never hardcode light-only hex values.
- The Earned Status Rule. Reserve MUI semantic status colors (`error`, `warning`, `info`, `success`) strictly for genuine status alerts, validation feedback, and overdue recall badges.
- The No Nested Cards Rule. Avoid placing outlined cards inside outlined cards; separate internal groups with `Divider` or `surface.subtle` inset regions instead.
Elevation:
- Zero elevation: MuiPaper, SectionPaper, MuiCard, MuiButton
- Surface layering: Step from canvas (`background.default`) to primary surfaces (`background.paper` with `1px solid divider` border) to subtle inset regions (`surface.subtle`).
Don't:
- Don't hardcode light-only hex colors (`#FFFFFF`, `#FFFDF9`, `#F7F4EE`, `#E4DDD2`) in React components.
- Don't use structural `divider` borders on interactive controls; use `interactiveBorder.main` / `interactiveBorder.hover` (`>= 3.4:1` WCAG 1.4.11 on `background.paper`).
- Don't nest outlined cards inside outlined cards; use `Divider` or `surface.subtle` inset regions instead.
- Don't use `error`, `warning`, `info`, or `success` palette colors decoratively outside genuine status alerts or overdue recall badges.
- Don't render interactive or content-bearing text below `11px` (`0.7rem` floor for shortcut chips).
Do:
- Do use semantic MUI palette tokens (`background.default`, `background.paper`, `surface.subtle`, `interactiveBorder.main`, `text.primary`, `text.secondary`, `divider`, `primary.main`) for all surfaces and text so Light and Dark modes stay in parity.
- Do enforce `>= 44px` minimum touch-target height on interactive mobile controls, auth actions, settings toggles, and clickable topic chips.
- (+2 more)
Components (9): Buttons (`MuiButton`, `MuiIconButton`), Chips (`MuiChip`), Alerts (`MuiAlert`), Primary Button, Secondary Outlined Button, Appearance Toggle Group (`Light` / `Dark` / `System`), Outlined Text Input, Primary Navigation Bar, Due Review Strip
Map: web/src/theme.ts
Map: web/src/SectionPaper.tsx
Map: web/src/themeMode.tsx
Map: web/src/App.tsx
Map: web/src/fonts.css
Full: .impeccable/design-full.md (read a section when you need its detail)
