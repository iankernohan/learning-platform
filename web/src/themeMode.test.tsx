// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { useTheme } from '@mui/material/styles'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { AppearanceSettings } from './AppearanceSettings'
import { DARK_THEME_COLOR, LIGHT_THEME_COLOR, createAppTheme } from './theme'
import { ThemeModeProvider } from './themeMode'
import {
  THEME_MODE_STORAGE_KEY,
  resolveInitialThemeMode,
  useThemeMode,
} from './themeModeContext'

function ThemeInspector() {
  const theme = useTheme()
  const { mode, toggleMode } = useThemeMode()
  return (
    <div>
      <span data-testid="mui-mode">{theme.palette.mode}</span>
      <span data-testid="context-mode">{mode}</span>
      <button type="button" onClick={toggleMode}>
        Toggle theme
      </button>
    </div>
  )
}

describe('themeMode', () => {
  beforeEach(() => {
    window.localStorage.clear()
    const meta = document.querySelector('meta[name="theme-color"]')
    if (meta) {
      meta.setAttribute('content', '#FFFFFF')
    }
    document.documentElement.style.colorScheme = ''
  })

  afterEach(() => {
    cleanup()
    vi.restoreAllMocks()
    vi.unstubAllGlobals()
  })

  it('creates distinct light and dark MUI themes with expected palette modes and WCAG AA error contrast', () => {
    const light = createAppTheme('light')
    const dark = createAppTheme('dark')
    expect(light.palette.mode).toBe('light')
    expect(dark.palette.mode).toBe('dark')
    expect(light.palette.background.default).not.toBe(dark.palette.background.default)
    expect(light.palette.background.paper).not.toBe(dark.palette.background.paper)

    const luminance = (hex: string) => {
      const normalized = hex.replace('#', '')
      const [r, g, b] = [0, 2, 4].map((offset) => {
        const channel = parseInt(normalized.slice(offset, offset + 2), 16) / 255
        return channel <= 0.03928 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4
      })
      return 0.2126 * r + 0.7152 * g + 0.0722 * b
    }
    const contrast = (a: string, b: string) => {
      const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x)
      return (hi + 0.05) / (lo + 0.05)
    }

    expect(contrast(light.palette.error.main, light.palette.error.contrastText)).toBeGreaterThanOrEqual(4.5)
    expect(contrast(light.palette.error.main, light.palette.background.paper)).toBeGreaterThanOrEqual(4.5)
    expect(contrast(dark.palette.error.main, dark.palette.error.contrastText)).toBeGreaterThanOrEqual(4.5)
    expect(contrast(dark.palette.error.main, dark.palette.background.paper)).toBeGreaterThanOrEqual(4.5)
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

  it('toggles Light/Dark in AppearanceSettings, updates meta theme-color, and persists across remounts', () => {
    vi.stubGlobal('matchMedia', undefined)

    const { unmount } = render(
      <ThemeModeProvider>
        <ThemeInspector />
        <AppearanceSettings />
      </ThemeModeProvider>,
    )

    const meta = document.querySelector('meta[name="theme-color"]')
    expect(screen.getByTestId('mui-mode').textContent).toBe('light')
    expect(meta?.getAttribute('content')).toBe(LIGHT_THEME_COLOR)
    expect(document.documentElement.style.colorScheme).toBe('light')

    fireEvent.click(screen.getByRole('button', { name: 'Dark mode' }))

    expect(screen.getByTestId('mui-mode').textContent).toBe('dark')
    expect(screen.getByTestId('context-mode').textContent).toBe('dark')
    expect(window.localStorage.getItem(THEME_MODE_STORAGE_KEY)).toBe('dark')
    expect(meta?.getAttribute('content')).toBe(DARK_THEME_COLOR)
    expect(document.documentElement.style.colorScheme).toBe('dark')

    unmount()

    render(
      <ThemeModeProvider>
        <ThemeInspector />
      </ThemeModeProvider>,
    )

    expect(screen.getByTestId('mui-mode').textContent).toBe('dark')
    expect(meta?.getAttribute('content')).toBe(DARK_THEME_COLOR)
  })
})
