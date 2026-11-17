import { useState } from 'react'
import { Alert, Box, Button, Stack, Typography } from '@mui/material'
import { generateRetrievalItems, listRetrievalItems } from './retrievalItems'
import type { RetrievalItem } from './retrievalItems'

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

export function RetrievalItems({
  token,
  sourceId,
  approvedConceptCount,
}: {
  token: string
  sourceId: string
  approvedConceptCount: number
}) {
  const [items, setItems] = useState<RetrievalItem[]>([])
  const [hasLoaded, setHasLoaded] = useState(false)
  const [loading, setLoading] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  async function loadItems() {
    setLoading(true)
    setError('')
    try {
      setItems(await listRetrievalItems(token, sourceId))
      setHasLoaded(true)
    } catch (reason) {
      setError(message(reason))
      setHasLoaded(true)
    } finally {
      setLoading(false)
    }
  }

  async function generate() {
    setBusy(true)
    setError('')
    setNotice('')
    try {
      setItems(await generateRetrievalItems(token, sourceId))
      setHasLoaded(true)
      setNotice('Retrieval items generated.')
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Stack spacing={2} sx={{ mt: 2 }}>
      <Box>
        <Typography component="h3" variant="h6">Source-linked retrieval items</Typography>
        <Typography variant="body2">
          If enabled, generation sends only accepted concept and relationship text and evidence to the configured provider—not the original source or internal IDs. Provider use remains unavailable by default pending explicit approval of the transmitted fields, user notice, provider terms and region, spend, and request/token limits.
        </Typography>
      </Box>
      {error && <Alert severity="error">{error}</Alert>}
      {notice && <Alert severity="success">{notice}</Alert>}
      <Box>
        <Button
          variant="contained"
          disabled={busy || loading || approvedConceptCount === 0}
          onClick={() => void generate()}
        >
          {busy ? 'Generating retrieval items…' : 'Generate retrieval items'}
        </Button>
        <Button disabled={loading || busy} onClick={() => void loadItems()}>
          {loading ? 'Loading retrieval items…' : 'Load existing retrieval items'}
        </Button>
        {approvedConceptCount === 0 && (
          <Typography variant="body2">Accept at least one concept before generating retrieval items.</Typography>
        )}
      </Box>
      {loading && <Typography role="status">Loading retrieval items…</Typography>}
      {!loading && hasLoaded && !error && items.length === 0 && (
        <Typography>No retrieval items have been generated for this source yet.</Typography>
      )}
      {!loading && hasLoaded && error && (
        <Button onClick={() => void loadItems()}>Retry loading retrieval items</Button>
      )}
      {items.length > 0 && (
        <Stack component="ul" spacing={2} sx={{ pl: 2 }}>
          {items.map((item) => (
            <Box component="li" key={item.id}>
              <Stack component="article" spacing={1}>
                <Typography variant="subtitle2">{item.exerciseType}</Typography>
                <Typography>{item.prompt}</Typography>
                <Typography variant="body2">Reference answer: {item.referenceAnswer}</Typography>
                <Typography variant="body2">Evaluation rubric: {item.evaluationRubric}</Typography>
                {item.concepts.map((concept) => (
                  <Typography key={concept.conceptId} variant="body2">
                    Approved source evidence: {concept.evidence}
                  </Typography>
                ))}
                {item.relationship && (
                  <Typography variant="body2">
                    Approved relationship evidence: {item.relationship.evidence}
                  </Typography>
                )}
              </Stack>
            </Box>
          ))}
        </Stack>
      )}
    </Stack>
  )
}
