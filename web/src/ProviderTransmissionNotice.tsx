import { Typography } from '@mui/material'

const disclosures = {
  extraction: 'Processing may send only the original source text to OpenAI GPT-6 Luna; source metadata and internal IDs are omitted.',
  retrieval: 'Generation may send accepted concept and connection text and supporting evidence to OpenAI GPT-6 Luna using temporary aliases; the original source and database IDs are omitted.',
  evaluation: 'Evaluation may send your active answer and the current question, reference answer, rubric, and approved evidence to OpenAI GPT-6 Luna. A follow-up also includes the earlier answer and follow-up question.',
}

export function ProviderTransmissionNotice({
  workflow,
}: {
  workflow: keyof typeof disclosures
}) {
  return (
    <Typography
      variant="caption"
      color="text.secondary"
      component="p"
      sx={{ m: 0, lineHeight: 1.5, opacity: 0.85 }}
    >
      {disclosures[workflow]} The server blocks this workflow unless you have current consent and provider configuration is available.
    </Typography>
  )
}
