import { alpha, createTheme } from '@mui/material/styles'

export type ThemeMode = 'light' | 'dark'

export const LIGHT_THEME_COLOR = '#FFFFFF'
export const DARK_THEME_COLOR = '#111827'

export function getThemeColor(mode: ThemeMode): string {
  return mode === 'dark' ? DARK_THEME_COLOR : LIGHT_THEME_COLOR
}

export function createAppTheme(mode: ThemeMode) {
  const isDark = mode === 'dark'

  const palette = isDark
    ? {
        mode: 'dark' as const,
        primary: {
          main: '#60A5FA',
          dark: '#3B82F6',
          light: '#93C5FD',
          contrastText: '#0B1120',
        },
        secondary: {
          main: '#94A3B8',
          contrastText: '#0B1120',
        },
        error: {
          main: '#F87171',
          dark: '#EF4444',
          light: '#FCA5A5',
          contrastText: '#0B1120',
        },
        warning: {
          main: '#FBBF24',
          dark: '#F59E0B',
          light: '#FCD34D',
          contrastText: '#0B1120',
        },
        info: {
          main: '#60A5FA',
          dark: '#3B82F6',
          light: '#93C5FD',
          contrastText: '#0B1120',
        },
        success: {
          main: '#4ADE80',
          dark: '#22C55E',
          light: '#86EFAC',
          contrastText: '#0B1120',
        },
        background: {
          default: '#0B1120',
          paper: '#111827',
        },
        text: {
          primary: '#F8FAFC',
          secondary: '#94A3B8',
        },
        divider: 'rgba(148, 163, 184, 0.2)',
      }
    : {
        mode: 'light' as const,
        primary: {
          main: '#1E40AF',
          dark: '#1E3A8A',
          light: '#3B82F6',
          contrastText: '#FFFFFF',
        },
        secondary: {
          main: '#475569',
          contrastText: '#FFFFFF',
        },
        error: {
          main: '#DC2626',
          dark: '#B91C1C',
          light: '#EF4444',
          contrastText: '#FFFFFF',
        },
        warning: {
          main: '#B45309',
          dark: '#92400E',
          light: '#D97706',
          contrastText: '#FFFFFF',
        },
        info: {
          main: '#1D4ED8',
          dark: '#1E40AF',
          light: '#3B82F6',
          contrastText: '#FFFFFF',
        },
        success: {
          main: '#15803D',
          dark: '#166534',
          light: '#16A34A',
          contrastText: '#FFFFFF',
        },
        background: {
          default: '#F8FAFC',
          paper: '#FFFFFF',
        },
        text: {
          primary: '#0F172A',
          secondary: '#475569',
        },
        divider: '#E2E8F0',
      }

  return createTheme({
    palette,
    shape: {
      borderRadius: 10,
    },
    typography: {
      fontFamily: '"Inter", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif',
      h4: {
        fontSize: '1.5rem',
        fontWeight: 650,
        letterSpacing: '-0.02em',
        lineHeight: 1.3,
      },
      h5: {
        fontSize: '1.15rem',
        fontWeight: 600,
        letterSpacing: '-0.015em',
        lineHeight: 1.35,
      },
      h6: {
        fontSize: '1rem',
        fontWeight: 600,
        lineHeight: 1.4,
      },
      body1: {
        fontSize: '0.95rem',
        lineHeight: 1.6,
      },
      body2: {
        fontSize: '0.875rem',
        lineHeight: 1.5,
      },
      button: {
        textTransform: 'none',
        fontWeight: 550,
      },
    },
    components: {
      MuiCssBaseline: {
        styleOverrides: (theme) => ({
          '::selection': {
            backgroundColor: alpha(theme.palette.primary.main, isDark ? 0.32 : 0.18),
            color: theme.palette.text.primary,
          },
          'input, textarea': {
            caretColor: theme.palette.primary.main,
          },
        }),
      },
      MuiButton: {
        defaultProps: {
          disableElevation: true,
        },
        styleOverrides: {
          root: ({ theme }) => ({
            borderRadius: 8,
            paddingInline: 16,
            '&:focus-visible': {
              outline: `2px solid ${theme.palette.primary.main}`,
              outlineOffset: 2,
            },
          }),
        },
      },
      MuiIconButton: {
        styleOverrides: {
          root: ({ theme }) => ({
            borderRadius: 8,
            '&:focus-visible': {
              outline: `2px solid ${theme.palette.primary.main}`,
              outlineOffset: 2,
            },
          }),
        },
      },
      MuiToggleButton: {
        styleOverrides: {
          root: ({ theme }) => ({
            borderRadius: 8,
            textTransform: 'none',
            fontWeight: 550,
            minHeight: 44,
            borderColor: theme.palette.divider,
            '&:focus-visible': {
              outline: `2px solid ${theme.palette.primary.main}`,
              outlineOffset: 2,
            },
          }),
        },
      },
      MuiPaper: {
        defaultProps: {
          elevation: 0,
        },
      },
      MuiCard: {
        defaultProps: {
          elevation: 0,
          variant: 'outlined',
        },
        styleOverrides: {
          root: ({ theme }) => ({
            borderColor: theme.palette.divider,
            borderRadius: 12,
          }),
        },
      },
      MuiTextField: {
        defaultProps: {
          variant: 'outlined',
          size: 'small',
        },
      },
      MuiOutlinedInput: {
        styleOverrides: {
          root: ({ theme }) => ({
            backgroundColor: theme.palette.background.paper,
            borderRadius: 8,
            '& .MuiOutlinedInput-notchedOutline': {
              borderColor: theme.palette.divider,
            },
            '&:hover .MuiOutlinedInput-notchedOutline': {
              borderColor: alpha(theme.palette.text.primary, 0.35),
            },
          }),
        },
      },
      MuiChip: {
        styleOverrides: {
          root: ({ theme }) => ({
            borderRadius: 8,
            '&:focus-visible': {
              outline: `2px solid ${theme.palette.primary.main}`,
              outlineOffset: 2,
            },
          }),
        },
      },
      MuiAlert: {
        styleOverrides: {
          root: {
            borderRadius: 10,
          },
        },
      },
    },
  })
}

export const workspaceTheme = createAppTheme('light')
