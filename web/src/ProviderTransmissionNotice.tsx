import { Typography } from '@mui/material'

const DEFAULT_PROVIDER = 'the configured AI provider (OpenAI)'

function buildDisclosure(
  workflow: 'extraction' | 'imageExtraction' | 'retrieval',
  providerLabel: string,
): string {
  switch (workflow) {
    case 'extraction':
      return `Processing may send only your study note text to ${providerLabel}; source metadata and internal IDs are omitted.`
    case 'imageExtraction':
      return `Selected note photos (with location and camera metadata removed) and an optional Subject/Topic hint are sent temporarily to ${providerLabel} for transcription (provider storage disabled) and are never stored by this app.`
    case 'retrieval':
      return `Generation may send accepted concept and connection text and supporting evidence to ${providerLabel} using temporary aliases; the original source and database IDs are omitted.`
  }
}

export function ProviderTransmissionNotice({
  workflow,
  providerLabel = DEFAULT_PROVIDER,
}: {
  workflow: 'extraction' | 'imageExtraction' | 'retrieval'
  providerLabel?: string
}) {
  return (
    <Typography
      variant="caption"
      color="text.secondary"
      component="p"
      sx={{ m: 0, lineHeight: 1.5 }}
    >
      {buildDisclosure(workflow, providerLabel)} The server blocks this workflow unless you have current consent and provider configuration is available.
    </Typography>
  )
}
