import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { CssBaseline, ThemeProvider } from '@mui/material'
import { createAppTheme } from './theme'
import type { ThemeMode } from './theme'
import {
  ThemeModeContext,
  resolveInitialThemeMode,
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
  const [mode, setModeState] = useState<ThemeMode>(() => initialMode ?? resolveInitialThemeMode())

  const setMode = useCallback((nextMode: ThemeMode) => {
    setModeState(nextMode)
    writeStoredThemeMode(nextMode)
  }, [])

  const toggleMode = useCallback(() => {
    setModeState((current) => {
      const next: ThemeMode = current === 'light' ? 'dark' : 'light'
      writeStoredThemeMode(next)
      return next
    })
  }, [])

  useEffect(() => {
    syncDocumentTheme(mode)
  }, [mode])

  const theme = useMemo(() => createAppTheme(mode), [mode])
  const value = useMemo<ThemeModeContextValue>(
    () => ({ mode, setMode, toggleMode }),
    [mode, setMode, toggleMode],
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
