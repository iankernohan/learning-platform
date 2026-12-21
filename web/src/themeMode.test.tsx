// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useTheme } from '@mui/material/styles'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { AppearanceSettings } from './AppearanceSettings'
import {
  DARK_CANVAS_COLOR,
  DARK_THEME_COLOR,
  LIGHT_CANVAS_COLOR,
  LIGHT_THEME_COLOR,
  createAppTheme,
} from './theme'
import { ThemeModeProvider } from './themeMode'
import {
  THEME_MODE_STORAGE_KEY,
  resolveInitialThemeMode,
  useThemeMode,
} from './themeModeContext'

function luminance(hex: string) {
  const normalized = hex.replace('#', '')
  const [r, g, b] = [0, 2, 4].map((offset) => {
    const channel = parseInt(normalized.slice(offset, offset + 2), 16) / 255
    return channel <= 0.03928 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4
  })
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}

function blendHex(fg: string, bg: string, alpha: number) {
  const f = [0, 2, 4].map((o) => parseInt(fg.replace('#', '').slice(o, o + 2), 16))
  const b = [0, 2, 4].map((o) => parseInt(bg.replace('#', '').slice(o, o + 2), 16))
  return (
    '#' +
    [0, 1, 2]
      .map((i) => Math.round(f[i] * alpha + b[i] * (1 - alpha)).toString(16).padStart(2, '0'))
      .join('')
  )
}

function contrast(a: string, b: string) {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (hi + 0.05) / (lo + 0.05)
}

function createMockMatchMedia(initialMatches: boolean) {
  let matches = initialMatches
  const listeners = new Set<(event: MediaQueryListEvent) => void>()

  const mediaQuery = {
    media: '(prefers-color-scheme: dark)',
    get matches() {
      return matches
    },
    onchange: null,
    addEventListener: vi.fn((type: string, listener: EventListenerOrEventListenerObject) => {
      if (type === 'change' && typeof listener === 'function') {
        listeners.add(listener as (event: MediaQueryListEvent) => void)
      }
    }),
    removeEventListener: vi.fn((type: string, listener: EventListenerOrEventListenerObject) => {
      if (type === 'change' && typeof listener === 'function') {
        listeners.delete(listener as (event: MediaQueryListEvent) => void)
      }
    }),
    addListener: vi.fn(),
    removeListener: vi.fn(),
    dispatchEvent: vi.fn(),
  }

  return {
    matchMedia: vi.fn().mockReturnValue(mediaQuery),
    emit(nextMatches: boolean) {
      matches = nextMatches
      const event = { matches: nextMatches, media: mediaQuery.media } as MediaQueryListEvent
      for (const listener of listeners) {
        listener(event)
      }
    },
  }
}

function ThemeInspector() {
  const theme = useTheme()
  const { mode, preference, toggleMode } = useThemeMode()
  return (
    <div>
      <span data-testid="mui-mode">{theme.palette.mode}</span>
      <span data-testid="context-mode">{mode}</span>
      <span data-testid="context-preference">{preference}</span>
      <button type="button" onClick={toggleMode}>
        Toggle theme
      </button>
    </div>
  )
}

describe('themeMode', () => {
  beforeEach(() => {
    window.localStorage.clear()
    const themeMeta = document.querySelector('meta[name="theme-color"]')
    if (themeMeta) {
      themeMeta.setAttribute('content', LIGHT_THEME_COLOR)
    }
    const statusMeta = document.querySelector('meta[name="apple-mobile-web-app-status-bar-style"]')
    if (statusMeta) {
      statusMeta.setAttribute('content', 'default')
    }
    document.documentElement.style.colorScheme = ''
    document.documentElement.style.backgroundColor = ''
  })

  afterEach(() => {
    cleanup()
    vi.restoreAllMocks()
    vi.unstubAllGlobals()
  })

  it('creates light and dark themes with base-4 radii, surface.subtle, Source Sans 3, and WCAG-compliant contrast', () => {
    const light = createAppTheme('light')
    const dark = createAppTheme('dark')

    expect(light.palette.mode).toBe('light')
    expect(dark.palette.mode).toBe('dark')
    expect(light.shape.borderRadius).toBe(4)
    expect(dark.shape.borderRadius).toBe(4)
    expect(light.typography.fontFamily).toContain('Source Sans 3')
    expect(dark.typography.fontFamily).toContain('Source Sans 3')

    expect(light.palette.background.default).not.toBe(dark.palette.background.default)
    expect(light.palette.background.paper).not.toBe(dark.palette.background.paper)
    expect(light.palette.surface.subtle).toBeTruthy()
    expect(dark.palette.surface.subtle).toBeTruthy()
    expect(light.palette.surface.subtle).not.toBe(dark.palette.surface.subtle)

    // WCAG 1.4.11 interactive control borders (>= 3.4:1 on paper, >= 3.0:1 on subtle/canvas)
    expect(contrast(light.palette.interactiveBorder.main, light.palette.background.paper)).toBeGreaterThanOrEqual(3.4)
    expect(contrast(light.palette.interactiveBorder.main, light.palette.surface.subtle)).toBeGreaterThanOrEqual(3.0)
    expect(contrast(light.palette.interactiveBorder.hover, light.palette.background.paper)).toBeGreaterThanOrEqual(3.4)
    expect(contrast(dark.palette.interactiveBorder.main, dark.palette.background.paper)).toBeGreaterThanOrEqual(3.4)
    expect(contrast(dark.palette.interactiveBorder.main, dark.palette.surface.subtle)).toBeGreaterThanOrEqual(3.0)
    expect(contrast(dark.palette.interactiveBorder.hover, dark.palette.background.paper)).toBeGreaterThanOrEqual(3.4)

    // WCAG 1.4.3 semantic status text contrast on paper, surface.subtle, contrastText, and alert/verdict tints
    for (const [modeTheme, tintAlpha] of [
      [light, 0.06],
      [dark, 0.12],
    ] as const) {
      for (const token of ['error', 'warning', 'info', 'success'] as const) {
        const color = modeTheme.palette[token]
        expect(contrast(color.main, color.contrastText)).toBeGreaterThanOrEqual(4.5)
        expect(contrast(color.main, modeTheme.palette.background.paper)).toBeGreaterThanOrEqual(4.5)
        expect(contrast(color.main, modeTheme.palette.surface.subtle)).toBeGreaterThanOrEqual(4.5)
        expect(
          contrast(color.main, blendHex(color.main, modeTheme.palette.background.paper, tintAlpha)),
        ).toBeGreaterThanOrEqual(4.5)
      }
    }
  })

  it('enables MUI reducedMotion: system without blanking indeterminate LinearProgress bars, and configures focus-visible & scoped input hover overrides', () => {
    const theme = createAppTheme('light')
    expect(theme.motion.reducedMotion).toBe('system')

    const baselineOverride = theme.components?.MuiCssBaseline?.styleOverrides
    const baselineStyles =
      typeof baselineOverride === 'function' ? baselineOverride(theme) : baselineOverride
    const reducedMotionStyles = (baselineStyles as Record<string, Record<string, unknown>>)?.[
      '@media (prefers-reduced-motion: reduce)'
    ]
    expect(Object.keys(reducedMotionStyles ?? {}).join(' ')).not.toContain('MuiLinearProgress-bar')

    expect(theme.components?.MuiCheckbox?.styleOverrides?.root).toBeDefined()
    expect(theme.components?.MuiRadio?.styleOverrides?.root).toBeDefined()
    expect(theme.components?.MuiSwitch?.styleOverrides?.switchBase).toBeDefined()

    const menuItemOverride = theme.components?.MuiMenuItem?.styleOverrides?.root
    const menuItemStyles =
      typeof menuItemOverride === 'function'
        ? menuItemOverride({ theme, ownerState: {} })
        : menuItemOverride
    expect(Object.keys(menuItemStyles as Record<string, unknown>)).toContain(
      '&.Mui-focusVisible, &:focus-visible',
    )

    const inputOverride = theme.components?.MuiOutlinedInput?.styleOverrides?.root
    const inputStyles =
      typeof inputOverride === 'function'
        ? inputOverride({ theme, ownerState: {} })
        : inputOverride
    const inputKeys = Object.keys(inputStyles as Record<string, unknown>)
    expect(
      inputKeys.some((k) =>
        k.includes(':hover:not(.Mui-focused):not(.Mui-error):not(.Mui-disabled)'),
      ),
    ).toBe(true)
    expect(
      (inputStyles as Record<string, Record<string, unknown>>)?.['& .MuiOutlinedInput-input'],
    ).toBeDefined()

    expect(theme.components?.MuiStack?.defaultProps?.useFlexGap).toBe(true)
    expect(
      (baselineStyles as Record<string, Record<string, unknown>>)?.['html, body']?.touchAction,
    ).toBe('pan-x pan-y')

    for (const mode of ['light', 'dark'] as const) {
      const modeTheme = createAppTheme(mode)
      const labelOverride = modeTheme.components?.MuiInputLabel?.styleOverrides?.outlined
      const labelStyles =
        typeof labelOverride === 'function'
          ? labelOverride({ theme: modeTheme, ownerState: {} })
          : labelOverride
      expect(
        (labelStyles as Record<string, Record<string, unknown>>)?.['&.MuiInputLabel-shrink']?.backgroundColor,
      ).toBe(modeTheme.palette.background.paper)
    }

    expect(theme.components?.MuiSkeleton?.styleOverrides?.root).toEqual(
      expect.objectContaining({
        '@media (prefers-reduced-motion: reduce)': expect.objectContaining({
          animation: 'none',
        }),
      }),
    )
    expect(theme.components?.MuiCollapse?.styleOverrides?.root).toEqual(
      expect.objectContaining({
        '@media (prefers-reduced-motion: reduce)': expect.objectContaining({
          transitionDuration: '0ms !important',
        }),
      }),
    )
  })

  it('defaults to light when localStorage is empty and matchMedia is absent', () => {
    vi.stubGlobal('matchMedia', undefined)
    expect(resolveInitialThemeMode()).toBe('light')
  })

  it('initializes to dark when localStorage is empty and prefers-color-scheme is dark', () => {
    vi.stubGlobal('matchMedia', vi.fn().mockReturnValue({ matches: true }))
    expect(resolveInitialThemeMode()).toBe('dark')
  })

  it('prefers stored localStorage value over prefers-color-scheme', () => {
    window.localStorage.setItem(THEME_MODE_STORAGE_KEY, 'light')
    vi.stubGlobal('matchMedia', vi.fn().mockReturnValue({ matches: true }))
    expect(resolveInitialThemeMode()).toBe('light')
  })

  it('falls back gracefully when localStorage throws', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('Storage disabled')
    })
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('Storage disabled')
    })
    vi.stubGlobal('matchMedia', undefined)

    expect(resolveInitialThemeMode()).toBe('light')

    render(
      <ThemeModeProvider>
        <ThemeInspector />
        <AppearanceSettings />
      </ThemeModeProvider>,
    )

    expect(screen.getByTestId('mui-mode').textContent).toBe('light')
    fireEvent.click(screen.getByRole('button', { name: 'Dark mode' }))
    expect(screen.getByTestId('mui-mode').textContent).toBe('dark')
  })

  it('toggles Light/Dark in AppearanceSettings, syncs theme-color & status bar, and persists across remounts', () => {
    vi.stubGlobal('matchMedia', undefined)

    const { unmount } = render(
      <ThemeModeProvider>
        <ThemeInspector />
        <AppearanceSettings />
      </ThemeModeProvider>,
    )

    const themeMeta = document.querySelector('meta[name="theme-color"]')
    const statusMeta = document.querySelector('meta[name="apple-mobile-web-app-status-bar-style"]')
    expect(screen.getByTestId('mui-mode').textContent).toBe('light')
    expect(themeMeta?.getAttribute('content')).toBe(LIGHT_THEME_COLOR)
    expect(statusMeta?.getAttribute('content')).toBe('default')
    expect(document.documentElement.style.colorScheme).toBe('light')
    expect(document.documentElement.style.backgroundColor).toBeTruthy()
    expect(LIGHT_CANVAS_COLOR).toBe('#F7F4EE')
    expect(DARK_CANVAS_COLOR).toBe('#141210')

    fireEvent.click(screen.getByRole('button', { name: 'Dark mode' }))

    expect(screen.getByTestId('mui-mode').textContent).toBe('dark')
    expect(screen.getByTestId('context-mode').textContent).toBe('dark')
    expect(screen.getByTestId('context-preference').textContent).toBe('dark')
    expect(window.localStorage.getItem(THEME_MODE_STORAGE_KEY)).toBe('dark')
    expect(themeMeta?.getAttribute('content')).toBe(DARK_THEME_COLOR)
    expect(statusMeta?.getAttribute('content')).toBe('black-translucent')
    expect(document.documentElement.style.colorScheme).toBe('dark')

    unmount()

    render(
      <ThemeModeProvider>
        <ThemeInspector />
      </ThemeModeProvider>,
    )

    expect(screen.getByTestId('mui-mode').textContent).toBe('dark')
    expect(themeMeta?.getAttribute('content')).toBe(DARK_THEME_COLOR)
    expect(statusMeta?.getAttribute('content')).toBe('black-translucent')
  })

  it('supports System preference, clears manual override, and reacts live to matchMedia changes', () => {
    const mm = createMockMatchMedia(false)
    vi.stubGlobal('matchMedia', mm.matchMedia)

    render(
      <ThemeModeProvider>
        <ThemeInspector />
        <AppearanceSettings />
      </ThemeModeProvider>,
    )

    expect(screen.getByTestId('context-preference').textContent).toBe('system')
    expect(screen.getByTestId('context-mode').textContent).toBe('light')
    expect(screen.getByText('Following system setting (currently Light).')).toBeTruthy()

    act(() => {
      mm.emit(true)
    })
    expect(screen.getByTestId('context-mode').textContent).toBe('dark')
    expect(screen.getByText('Following system setting (currently Dark).')).toBeTruthy()
    expect(document.querySelector('meta[name="theme-color"]')?.getAttribute('content')).toBe(DARK_THEME_COLOR)
    expect(
      document.querySelector('meta[name="apple-mobile-web-app-status-bar-style"]')?.getAttribute('content'),
    ).toBe('black-translucent')

    fireEvent.click(screen.getByRole('button', { name: 'Light mode' }))
    expect(screen.getByTestId('context-preference').textContent).toBe('light')
    expect(window.localStorage.getItem(THEME_MODE_STORAGE_KEY)).toBe('light')

    act(() => {
      mm.emit(false)
    })
    expect(screen.getByTestId('context-mode').textContent).toBe('light')

    fireEvent.click(screen.getByRole('button', { name: 'System mode' }))
    expect(screen.getByTestId('context-preference').textContent).toBe('system')
    expect(window.localStorage.getItem(THEME_MODE_STORAGE_KEY)).toBeNull()

    act(() => {
      mm.emit(true)
    })
    expect(screen.getByTestId('context-mode').textContent).toBe('dark')
  })
})
