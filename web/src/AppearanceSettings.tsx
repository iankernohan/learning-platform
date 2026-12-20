import { Box, Stack, ToggleButton, ToggleButtonGroup, Typography } from '@mui/material'
import { useThemeMode } from './themeModeContext'
import type { ThemePreference } from './theme'

export function AppearanceSettings() {
  const { mode, preference, setPreference } = useThemeMode()

  function handlePreferenceChange(
    _event: React.MouseEvent<HTMLElement>,
    nextPreference: ThemePreference | null,
  ) {
    if (nextPreference === 'light' || nextPreference === 'dark' || nextPreference === 'system') {
      setPreference(nextPreference)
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
          value={preference}
          onChange={handlePreferenceChange}
          aria-label="Color mode"
          color="primary"
          sx={{
            alignSelf: 'flex-start',
            '& .MuiToggleButton-root': {
              px: 2.5,
              minWidth: 92,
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
          <ToggleButton value="system" aria-label="System mode">
            System
          </ToggleButton>
        </ToggleButtonGroup>
        {preference === 'system' && (
          <Typography variant="caption" color="text.secondary">
            Following system setting (currently {mode === 'dark' ? 'Dark' : 'Light'}).
          </Typography>
        )}
      </Stack>
    </Box>
  )
}
