import { Box, Stack, ToggleButton, ToggleButtonGroup, Typography } from '@mui/material'
import { useThemeMode } from './themeModeContext'
import type { ThemeMode } from './theme'

export function AppearanceSettings() {
  const { mode, setMode } = useThemeMode()

  function handleModeChange(_event: React.MouseEvent<HTMLElement>, nextMode: ThemeMode | null) {
    if (nextMode === 'light' || nextMode === 'dark') {
      setMode(nextMode)
    }
  }

  return (
    <Box component="section" aria-labelledby="appearance-settings-heading">
      <Stack spacing={2}>
        <Box>
          <Typography id="appearance-settings-heading" component="h2" variant="h5">
            Appearance
          </Typography>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
            Choose how the workspace looks on this device.
          </Typography>
        </Box>
        <ToggleButtonGroup
          exclusive
          value={mode}
          onChange={handleModeChange}
          aria-label="Color mode"
          color="primary"
          sx={{
            alignSelf: 'flex-start',
            '& .MuiToggleButton-root': {
              px: 2.5,
              minWidth: 100,
              minHeight: 44,
            },
          }}
        >
          <ToggleButton value="light" aria-label="Light mode">
            Light
          </ToggleButton>
          <ToggleButton value="dark" aria-label="Dark mode">
            Dark
          </ToggleButton>
        </ToggleButtonGroup>
      </Stack>
    </Box>
  )
}
