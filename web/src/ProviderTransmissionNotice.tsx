import { useId, useState } from 'react'
import { Box, Button, Collapse, Stack, Typography } from '@mui/material'

const DEFAULT_PROVIDER = 'the configured AI provider (OpenAI)'

type NoticeWorkflow = 'extraction' | 'imageExtraction' | 'retrieval' | 'extractionAndRetrieval'

function buildDisclosure(
  workflow: NoticeWorkflow,
  providerLabel: string,
): string {
  switch (workflow) {
    case 'extraction':
      return `Processing may send only your study note text to ${providerLabel}; source metadata and internal IDs are omitted.`
    case 'imageExtraction':
      return `Selected note photos (with location and camera metadata removed) and an optional Subject/Topic hint are sent temporarily to ${providerLabel} for transcription (provider storage disabled) and are never stored by this app.`
    case 'retrieval':
      return `Generation may send accepted concept and connection text and supporting evidence to ${providerLabel} using temporary aliases; the original source and database IDs are omitted.`
    case 'extractionAndRetrieval':
      return `${buildDisclosure('extraction', providerLabel)} ${buildDisclosure('retrieval', providerLabel)}`
  }
}

function buildCompactSummary(
  workflow: NoticeWorkflow,
  providerLabel: string,
): string {
  switch (workflow) {
    case 'extraction':
      return `AI processing sends only your study note text to ${providerLabel}.`
    case 'imageExtraction':
      return `Selected photos are sent temporarily to ${providerLabel} and never stored.`
    case 'retrieval':
      return `Generation sends accepted concept text to ${providerLabel} with temporary aliases.`
    case 'extractionAndRetrieval':
      return `AI processing sends only your study note text, and retrieval generation sends accepted concept text with temporary aliases, to ${providerLabel}.`
  }
}

export function ProviderTransmissionNotice({
  workflow,
  providerLabel = DEFAULT_PROVIDER,
  compact = false,
  onOpenSettings,
}: {
  workflow: NoticeWorkflow
  providerLabel?: string
  compact?: boolean
  onOpenSettings?: () => void
}) {
  const detailsId = useId()
  const [detailsOpen, setDetailsOpen] = useState(false)
  const fullDisclosure = `${buildDisclosure(workflow, providerLabel)} The server blocks this workflow unless you have current consent and provider configuration is available.`

  if (!compact) {
    return (
      <Typography
        variant="caption"
        color="text.secondary"
        component="p"
        sx={{ m: 0, lineHeight: 1.5 }}
      >
        {fullDisclosure}
      </Typography>
    )
  }

  return (
    <Box>
      <Stack
        direction="row"
        spacing={0.5}
        sx={{ alignItems: 'center', flexWrap: 'wrap', rowGap: 0.25 }}
      >
        <Typography
          variant="caption"
          color="text.secondary"
          component="p"
          sx={{ m: 0, lineHeight: 1.5 }}
        >
          {buildCompactSummary(workflow, providerLabel)}
        </Typography>
        <Button
          type="button"
          size="small"
          variant="text"
          color="secondary"
          aria-expanded={detailsOpen}
          aria-controls={detailsId}
          onClick={() => setDetailsOpen((open) => !open)}
          sx={{
            minHeight: { xs: 44, sm: 28 },
            minWidth: 'auto',
            px: 0.75,
            ml: { xs: -0.75, sm: 0 },
            py: 0,
            fontSize: '0.75rem',
            lineHeight: 1.4,
          }}
        >
          {detailsOpen ? 'Hide details' : 'Privacy details'}
        </Button>
        {onOpenSettings && (
          <Button
            type="button"
            size="small"
            variant="text"
            color="secondary"
            onClick={onOpenSettings}
            sx={{
              minHeight: { xs: 44, sm: 28 },
              minWidth: 'auto',
              px: 0.75,
              py: 0,
              fontSize: '0.75rem',
              lineHeight: 1.4,
            }}
          >
            Manage in Settings
          </Button>
        )}
      </Stack>
      <Collapse id={detailsId} in={detailsOpen}>
        <Typography
          variant="caption"
          color="text.secondary"
          component="p"
          sx={{ m: 0, mt: 0.5, lineHeight: 1.5 }}
        >
          {fullDisclosure}
        </Typography>
      </Collapse>
    </Box>
  )
}

