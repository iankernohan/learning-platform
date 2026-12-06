import { createContext, useContext } from 'react'
import { getThemeColor } from './theme'
import type { ThemeMode } from './theme'

export const THEME_MODE_STORAGE_KEY = 'learning-platform.theme-mode'

export interface ThemeModeContextValue {
  mode: ThemeMode
  setMode: (mode: ThemeMode) => void
  toggleMode: () => void
}

export const ThemeModeContext = createContext<ThemeModeContextValue | null>(null)

export function readStoredThemeMode(): ThemeMode | null {
  if (typeof window === 'undefined') return null
  try {
    const stored = window.localStorage.getItem(THEME_MODE_STORAGE_KEY)
    if (stored === 'light' || stored === 'dark') return stored
  } catch {
    // Ignore storage access failures (e.g., private mode or restricted environments).
  }
  return null
}

export function writeStoredThemeMode(mode: ThemeMode): void {
  if (typeof window === 'undefined') return
  try {
    window.localStorage.setItem(THEME_MODE_STORAGE_KEY, mode)
  } catch {
    // Ignore storage write failures.
  }
}

export function resolveInitialThemeMode(): ThemeMode {
  const stored = readStoredThemeMode()
  if (stored) return stored

  if (typeof window !== 'undefined' && typeof window.matchMedia === 'function') {
    try {
      if (window.matchMedia('(prefers-color-scheme: dark)').matches) {
        return 'dark'
      }
    } catch {
      // Ignore matchMedia failures and fall back to light mode.
    }
  }

  return 'light'
}

export function syncDocumentTheme(mode: ThemeMode): void {
  if (typeof document === 'undefined') return

  document.documentElement.style.colorScheme = mode

  const themeColor = getThemeColor(mode)
  let meta = document.querySelector('meta[name="theme-color"]')
  if (!meta) {
    meta = document.createElement('meta')
    meta.setAttribute('name', 'theme-color')
    document.head.appendChild(meta)
  }
  meta.setAttribute('content', themeColor)
}

export function useThemeMode(): ThemeModeContextValue {
  const context = useContext(ThemeModeContext)
  if (!context) {
    throw new Error('useThemeMode must be used within a ThemeModeProvider')
  }
  return context
}
