import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { CssBaseline, ThemeProvider } from '@mui/material'
import { createAppTheme } from './theme'
import type { ThemeMode, ThemePreference } from './theme'
import {
  ThemeModeContext,
  clearStoredThemeMode,
  readStoredThemeMode,
  resolveSystemThemeMode,
  syncDocumentTheme,
  writeStoredThemeMode,
} from './themeModeContext'
import type { ThemeModeContextValue } from './themeModeContext'

export function ThemeModeProvider({
  children,
  initialMode,
}: {
  children: ReactNode
  initialMode?: ThemeMode
}) {
  const [preference, setPreferenceState] = useState<ThemePreference>(
    () => initialMode ?? readStoredThemeMode() ?? 'system',
  )
  const [systemMode, setSystemMode] = useState<ThemeMode>(() => resolveSystemThemeMode())

  useEffect(() => {
    if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
      return undefined
    }

    let mediaQuery: MediaQueryList | null = null
    try {
      mediaQuery = window.matchMedia('(prefers-color-scheme: dark)')
    } catch {
      return undefined
    }
    if (!mediaQuery) return undefined

    const handleChange = (event: MediaQueryListEvent) => {
      setSystemMode(event.matches ? 'dark' : 'light')
    }

    if (typeof mediaQuery.addEventListener === 'function') {
      mediaQuery.addEventListener('change', handleChange)
      return () => mediaQuery?.removeEventListener('change', handleChange)
    }

    if (typeof mediaQuery.addListener === 'function') {
      mediaQuery.addListener(handleChange)
      return () => mediaQuery?.removeListener(handleChange)
    }

    return undefined
  }, [])

  const mode: ThemeMode = preference === 'system' ? systemMode : preference

  const setPreference = useCallback((nextPreference: ThemePreference) => {
    setPreferenceState(nextPreference)
    if (nextPreference === 'system') {
      clearStoredThemeMode()
      setSystemMode(resolveSystemThemeMode())
    } else {
      writeStoredThemeMode(nextPreference)
    }
  }, [])

  const setMode = useCallback((nextMode: ThemeMode) => {
    setPreferenceState(nextMode)
    writeStoredThemeMode(nextMode)
  }, [])

  const toggleMode = useCallback(() => {
    const next: ThemeMode = mode === 'light' ? 'dark' : 'light'
    setPreferenceState(next)
    writeStoredThemeMode(next)
  }, [mode])

  useEffect(() => {
    syncDocumentTheme(mode)
  }, [mode])

  const theme = useMemo(() => createAppTheme(mode), [mode])
  const value = useMemo<ThemeModeContextValue>(
    () => ({ mode, preference, setMode, setPreference, toggleMode }),
    [mode, preference, setMode, setPreference, toggleMode],
  )

  return (
    <ThemeModeContext.Provider value={value}>
      <ThemeProvider theme={theme}>
        <CssBaseline />
        {children}
      </ThemeProvider>
    </ThemeModeContext.Provider>
  )
}
