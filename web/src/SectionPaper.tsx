import { Paper } from '@mui/material'
import type { PaperProps } from '@mui/material'

export function SectionPaper({ sx, variant = 'outlined', ...props }: PaperProps) {
  return (
    <Paper
      variant={variant}
      {...props}
      sx={[
        {
          p: { xs: 2.5, sm: 3.5 },
          borderRadius: 4,
        },
        ...(Array.isArray(sx) ? sx : sx ? [sx] : []),
      ]}
    />
  )
}
