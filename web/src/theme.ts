import { alpha, createTheme } from '@mui/material/styles'
import type { Theme } from '@mui/material/styles'

export type ThemeMode = 'light' | 'dark'
export type ThemePreference = ThemeMode | 'system'

declare module '@mui/material/styles' {
  interface Palette {
    surface: {
      subtle: string
    }
    interactiveBorder: {
      main: string
      hover: string
    }
  }
  interface PaletteOptions {
    surface?: {
      subtle: string
    }
    interactiveBorder?: {
      main: string
      hover: string
    }
  }
}

export const LIGHT_THEME_COLOR = '#FFFDF9'
export const DARK_THEME_COLOR = '#1C1917'
export const LIGHT_CANVAS_COLOR = '#F7F4EE'
export const DARK_CANVAS_COLOR = '#141210'

export const WORKSPACE_FONT_FAMILY =
  '"Source Sans 3", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif'

export function getThemeColor(mode: ThemeMode): string {
  return mode === 'dark' ? DARK_THEME_COLOR : LIGHT_THEME_COLOR
}

export function getCanvasColor(mode: ThemeMode): string {
  return mode === 'dark' ? DARK_CANVAS_COLOR : LIGHT_CANVAS_COLOR
}

function focusVisibleOutline(theme: Theme) {
  return {
    outline: `2px solid ${theme.palette.primary.main}`,
    outlineOffset: 2,
  }
}

export function createAppTheme(mode: ThemeMode) {
  const isDark = mode === 'dark'

  const palette = isDark
    ? {
        mode: 'dark' as const,
        primary: {
          main: '#93A8FF',
          dark: '#758DF8',
          light: '#B4C2FF',
          contrastText: '#141210',
        },
        secondary: {
          main: '#A8A29E',
          contrastText: '#141210',
        },
        error: {
          main: '#F87171',
          dark: '#EF4444',
          light: '#FCA5A5',
          contrastText: '#141210',
        },
        warning: {
          main: '#FBBF24',
          dark: '#F59E0B',
          light: '#FCD34D',
          contrastText: '#141210',
        },
        info: {
          main: '#7FA8F8',
          dark: '#5A8DF4',
          light: '#A8C5FA',
          contrastText: '#141210',
        },
        success: {
          main: '#4ADE80',
          dark: '#22C55E',
          light: '#86EFAC',
          contrastText: '#141210',
        },
        background: {
          default: DARK_CANVAS_COLOR,
          paper: DARK_THEME_COLOR,
        },
        surface: {
          subtle: '#26221E',
        },
        interactiveBorder: {
          main: '#7A7267',
          hover: '#A8A29E',
        },
        text: {
          primary: '#F5F2EB',
          secondary: '#B5ADA3',
        },
        divider: 'rgba(214, 206, 194, 0.16)',
      }
    : {
        mode: 'light' as const,
        primary: {
          main: '#3730A3',
          dark: '#312E81',
          light: '#4F46E5',
          contrastText: '#FFFFFF',
        },
        secondary: {
          main: '#57534E',
          contrastText: '#FFFFFF',
        },
        error: {
          main: '#B91C1C',
          dark: '#991B1B',
          light: '#DC2626',
          contrastText: '#FFFFFF',
        },
        warning: {
          main: '#A14908',
          dark: '#92400E',
          light: '#D97706',
          contrastText: '#FFFFFF',
        },
        info: {
          main: '#1E40AF',
          dark: '#1E3A8A',
          light: '#3B82F6',
          contrastText: '#FFFFFF',
        },
        success: {
          main: '#166534',
          dark: '#14532D',
          light: '#15803D',
          contrastText: '#FFFFFF',
        },
        background: {
          default: LIGHT_CANVAS_COLOR,
          paper: LIGHT_THEME_COLOR,
        },
        surface: {
          subtle: '#F0EBE2',
        },
        interactiveBorder: {
          main: '#857B6E',
          hover: '#57534E',
        },
        text: {
          primary: '#1C1917',
          secondary: '#57534E',
        },
        divider: '#E4DDD2',
      }

  return createTheme({
    palette,
    motion: {
      reducedMotion: 'system',
    },
    shape: {
      // Base 4px unit keeps numeric sx borderRadius concentric:
      // 1 = 4px (inline), 2 = 8px (controls/insets/BrandMark), 3 = 12px (cards), 4 = 16px (sections).
      borderRadius: 4,
    },
    typography: {
      fontFamily: WORKSPACE_FONT_FAMILY,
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
          'html, body': {
            touchAction: 'pan-x pan-y',
            overscrollBehaviorX: 'none',
          },
          '::selection': {
            backgroundColor: alpha(theme.palette.primary.main, isDark ? 0.32 : 0.18),
            color: theme.palette.text.primary,
          },
          'input, textarea': {
            caretColor: theme.palette.primary.main,
          },
          '@media (prefers-reduced-motion: reduce)': {
            html: {
              scrollBehavior: 'auto',
            },
            '.MuiSkeleton-root, .MuiSkeleton-root::after': {
              animation: 'none',
            },
          },
        }),
      },
      MuiStack: {
        defaultProps: {
          useFlexGap: true,
        },
      },
      MuiButton: {
        defaultProps: {
          disableElevation: true,
        },
        styleOverrides: {
          root: ({ theme }) => ({
            borderRadius: 8,
            paddingInline: 16,
            '&:focus-visible': focusVisibleOutline(theme),
            '@media (prefers-reduced-motion: reduce)': {
              transitionDuration: '0ms',
            },
          }),
        },
      },
      MuiIconButton: {
        styleOverrides: {
          root: ({ theme }) => ({
            borderRadius: 8,
            '&:focus-visible': focusVisibleOutline(theme),
            '@media (prefers-reduced-motion: reduce)': {
              transitionDuration: '0ms',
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
            borderColor: theme.palette.interactiveBorder.main,
            '&:hover': {
              borderColor: theme.palette.interactiveBorder.hover,
            },
            '&:focus-visible': focusVisibleOutline(theme),
            '@media (prefers-reduced-motion: reduce)': {
              transitionDuration: '0ms',
            },
          }),
        },
      },
      MuiCheckbox: {
        styleOverrides: {
          root: ({ theme }) => ({
            borderRadius: 8,
            '&.Mui-focusVisible, &:focus-visible': focusVisibleOutline(theme),
          }),
        },
      },
      MuiRadio: {
        styleOverrides: {
          root: ({ theme }) => ({
            '&.Mui-focusVisible, &:focus-visible': focusVisibleOutline(theme),
          }),
        },
      },
      MuiSwitch: {
        styleOverrides: {
          switchBase: ({ theme }) => ({
            '&.Mui-focusVisible, &:focus-visible': focusVisibleOutline(theme),
          }),
        },
      },
      MuiMenuItem: {
        styleOverrides: {
          root: ({ theme }) => ({
            '&.Mui-focusVisible, &:focus-visible': {
              ...focusVisibleOutline(theme),
              outlineOffset: -2,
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
      MuiInputLabel: {
        styleOverrides: {
          outlined: ({ theme }) => ({
            '&.MuiInputLabel-shrink': {
              backgroundColor: theme.palette.background.paper,
              paddingInline: 6,
              marginLeft: -4,
              borderRadius: 4,
            },
          }),
        },
      },
      MuiOutlinedInput: {
        styleOverrides: {
          root: ({ theme }) => ({
            backgroundColor: theme.palette.background.paper,
            borderRadius: 8,
            '& .MuiOutlinedInput-notchedOutline': {
              borderColor: theme.palette.interactiveBorder.main,
              '& legend': {
                transition: 'none',
              },
            },
            '&:hover:not(.Mui-focused):not(.Mui-error):not(.Mui-disabled) .MuiOutlinedInput-notchedOutline': {
              borderColor: theme.palette.interactiveBorder.hover,
            },
            '& .MuiOutlinedInput-input': {
              [theme.breakpoints.down('md')]: {
                fontSize: '1rem',
              },
            },
          }),
        },
      },
      MuiChip: {
        styleOverrides: {
          root: ({ theme }) => ({
            borderRadius: 8,
            '&:focus-visible': focusVisibleOutline(theme),
          }),
        },
      },
      MuiAlert: {
        styleOverrides: {
          root: {
            borderRadius: 8,
          },
        },
      },
      MuiSkeleton: {
        styleOverrides: {
          root: {
            '@media (prefers-reduced-motion: reduce)': {
              animation: 'none',
              '&::after': {
                animation: 'none',
              },
            },
          },
        },
      },
      MuiCollapse: {
        styleOverrides: {
          root: {
            '@media (prefers-reduced-motion: reduce)': {
              transitionDuration: '0ms !important',
            },
          },
        },
      },
    },
  })
}

export const workspaceTheme = createAppTheme('light')
