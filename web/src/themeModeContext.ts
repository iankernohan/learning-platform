import { createContext, useContext } from 'react'
import { getCanvasColor, getThemeColor } from './theme'
import type { ThemeMode, ThemePreference } from './theme'

export const THEME_MODE_STORAGE_KEY = 'learning-platform.theme-mode'

export interface ThemeModeContextValue {
  mode: ThemeMode
  preference: ThemePreference
  setMode: (mode: ThemeMode) => void
  setPreference: (preference: ThemePreference) => void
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

export function clearStoredThemeMode(): void {
  if (typeof window === 'undefined') return
  try {
    window.localStorage.removeItem(THEME_MODE_STORAGE_KEY)
  } catch {
    // Ignore storage removal failures.
  }
}

export function resolveSystemThemeMode(): ThemeMode {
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

export function resolveInitialThemeMode(): ThemeMode {
  const stored = readStoredThemeMode()
  if (stored) return stored
  return resolveSystemThemeMode()
}

function setMetaContent(name: string, content: string): void {
  let meta = document.querySelector(`meta[name="${name}"]`)
  if (!meta) {
    meta = document.createElement('meta')
    meta.setAttribute('name', name)
    document.head.appendChild(meta)
  }
  meta.setAttribute('content', content)
}

export function syncDocumentTheme(mode: ThemeMode): void {
  if (typeof document === 'undefined') return

  document.documentElement.style.colorScheme = mode
  document.documentElement.style.backgroundColor = getCanvasColor(mode)

  setMetaContent('theme-color', getThemeColor(mode))
  setMetaContent(
    'apple-mobile-web-app-status-bar-style',
    mode === 'dark' ? 'black-translucent' : 'default',
  )
}

export function useThemeMode(): ThemeModeContextValue {
  const context = useContext(ThemeModeContext)
  if (!context) {
    throw new Error('useThemeMode must be used within a ThemeModeProvider')
  }
  return context
}
