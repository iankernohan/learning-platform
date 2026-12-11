import { useState } from 'react'
import { Alert, Box, Button, Chip, MenuItem, Paper, Stack, TextField, Typography } from '@mui/material'
import {
  deactivateRetrievalItem,
  generateRetrievalItems,
  listRetrievalItems,
  reactivateRetrievalItem,
  updateRetrievalItem,
} from './retrievalItems'
import type { RetrievalItem, RetrievalItemUpdate } from './retrievalItems'
import { formatNextRecallStatus } from './fsrsScheduleFormat'
import { ProviderTransmissionNotice } from './ProviderTransmissionNotice'

const exerciseTypes = ['Recall', 'Explanation', 'Application']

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
  const [busyItemId, setBusyItemId] = useState<string | null>(null)
  const [editingItemId, setEditingItemId] = useState<string | null>(null)
  const [draft, setDraft] = useState<RetrievalItemUpdate | null>(null)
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

  function edit(item: RetrievalItem) {
    setEditingItemId(item.id)
    setDraft({
      prompt: item.prompt,
      exerciseType: item.exerciseType,
      referenceAnswer: item.referenceAnswer,
      evaluationRubric: item.evaluationRubric,
    })
    setError('')
    setNotice('')
  }

  function cancelEdit() {
    setEditingItemId(null)
    setDraft(null)
  }

  async function refreshAfterChange() {
    try {
      setItems(await listRetrievalItems(token, sourceId))
    } catch (reason) {
      setError(`The change was saved, but the retrieval items could not be refreshed. ${message(reason)}`)
    }
  }

  async function save(itemId: string) {
    if (!draft) return
    setBusyItemId(itemId)
    setError('')
    setNotice('')
    try {
      await updateRetrievalItem(token, itemId, draft)
    } catch (reason) {
      setError(message(reason))
      setBusyItemId(null)
      return
    }

    setEditingItemId(null)
    setDraft(null)
    await refreshAfterChange()
    setNotice('Retrieval item updated.')
    setBusyItemId(null)
  }

  async function setActive(item: RetrievalItem, isActive: boolean) {
    setBusyItemId(item.id)
    setError('')
    setNotice('')
    try {
      if (isActive) await reactivateRetrievalItem(token, item.id)
      else await deactivateRetrievalItem(token, item.id)
      await refreshAfterChange()
      setNotice(isActive ? 'Retrieval item reactivated.' : 'Retrieval item deactivated.')
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusyItemId(null)
    }
  }

  return (
    <Stack spacing={2}>
      <Stack spacing={1}>
        <Typography component="h3" variant="h6">Source-linked retrieval items</Typography>
        <ProviderTransmissionNotice workflow="retrieval" />
      </Stack>
      {error && <Alert severity="error">{error}</Alert>}
      {notice && <Alert severity="success">{notice}</Alert>}
      <Stack spacing={1}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25}>
          <Button
            variant="contained"
            disabled={busy || loading || busyItemId !== null || editingItemId !== null || approvedConceptCount === 0}
            onClick={() => void generate()}
            sx={{ minHeight: 44 }}
          >
            {busy ? 'Generating retrieval items…' : 'Generate retrieval items'}
          </Button>
          <Button
            variant="outlined"
            disabled={loading || busy || busyItemId !== null || editingItemId !== null}
            onClick={() => void loadItems()}
            sx={{ minHeight: 44 }}
          >
            {loading ? 'Loading retrieval items…' : 'Load existing retrieval items'}
          </Button>
        </Stack>
        {approvedConceptCount === 0 && (
          <Typography variant="body2" color="text.secondary">
            Accept at least one concept before generating retrieval items.
          </Typography>
        )}
      </Stack>
      {loading && <Typography role="status" variant="body2" color="text.secondary">Loading retrieval items…</Typography>}
      {!loading && hasLoaded && !error && items.length === 0 && (
        <Typography variant="body2" color="text.secondary">
          No retrieval items have been generated for this source yet.
        </Typography>
      )}
      {!loading && hasLoaded && error && (
        <Box>
          <Button variant="outlined" onClick={() => void loadItems()} sx={{ minHeight: 44 }}>
            Retry loading retrieval items
          </Button>
        </Box>
      )}
      {items.length > 0 && (
        <Stack component="ul" spacing={1.5} sx={{ listStyle: 'none', m: 0, p: 0 }}>
          {items.map((item) => (
            <Paper
              component="li"
              variant="outlined"
              key={item.id}
              sx={{ p: { xs: 2, sm: 2.5 }, borderRadius: 2, bgcolor: 'background.paper' }}
            >
              <Stack component="article" spacing={1.5}>
                <Stack direction="row" spacing={1} useFlexGap sx={{ alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap' }}>
                  <Stack direction="row" spacing={1} useFlexGap sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                    <Chip size="small" variant="outlined" label={item.exerciseType} />
                    <Chip
                      size="small"
                      label={item.isActive ? 'Active' : 'Inactive'}
                      color={item.isActive ? 'success' : 'default'}
                      variant="outlined"
                    />
                    {item.schedule && (
                      <Chip
                        size="small"
                        variant="outlined"
                        color={item.schedule.state === 'New' ? 'primary' : 'default'}
                        label={item.schedule.state}
                      />
                    )}
                  </Stack>
                  {item.schedule && (
                    <Typography variant="caption" color="text.secondary">
                      {formatNextRecallStatus(item.schedule.due)}
                    </Typography>
                  )}
                </Stack>
                {editingItemId === item.id && draft ? (
                  <Stack spacing={1.5}>
                    <TextField
                      label="Prompt"
                      multiline
                      minRows={2}
                      fullWidth
                      value={draft.prompt}
                      disabled={busyItemId === item.id}
                      onChange={(event) => setDraft({ ...draft, prompt: event.target.value })}
                    />
                    <TextField
                      select
                      label="Exercise type"
                      fullWidth
                      value={draft.exerciseType}
                      disabled={busyItemId === item.id}
                      onChange={(event) => setDraft({ ...draft, exerciseType: event.target.value })}
                    >
                      {(item.relationship ? ['Connection'] : exerciseTypes)
                        .map((type) => <MenuItem key={type} value={type}>{type}</MenuItem>)}
                    </TextField>
                    <TextField
                      label="Reference answer"
                      multiline
                      minRows={2}
                      fullWidth
                      value={draft.referenceAnswer}
                      disabled={busyItemId === item.id}
                      onChange={(event) => setDraft({ ...draft, referenceAnswer: event.target.value })}
                    />
                    <TextField
                      label="Evaluation rubric"
                      multiline
                      minRows={2}
                      fullWidth
                      value={draft.evaluationRubric}
                      disabled={busyItemId === item.id}
                      onChange={(event) => setDraft({ ...draft, evaluationRubric: event.target.value })}
                    />
                    <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
                      <Button
                        variant="contained"
                        disabled={busyItemId === item.id}
                        onClick={() => void save(item.id)}
                        sx={{ minHeight: 44 }}
                      >
                        {busyItemId === item.id ? 'Saving…' : 'Save'}
                      </Button>
                      <Button
                        variant="outlined"
                        disabled={busyItemId === item.id}
                        onClick={cancelEdit}
                        sx={{ minHeight: 44 }}
                      >
                        Cancel
                      </Button>
                    </Stack>
                  </Stack>
                ) : (
                  <Stack spacing={1}>
                    <Typography variant="subtitle1" sx={{ fontWeight: 600, whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
                      {item.prompt}
                    </Typography>
                    <Typography variant="body2" color="text.secondary" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
                      Reference answer: {item.referenceAnswer}
                    </Typography>
                    <Typography variant="body2" color="text.secondary" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
                      Evaluation rubric: {item.evaluationRubric}
                    </Typography>
                    <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ pt: 0.5 }}>
                      <Button
                        size="small"
                        variant="outlined"
                        disabled={busy || loading || busyItemId !== null || editingItemId !== null}
                        onClick={() => edit(item)}
                        sx={{ minHeight: 44 }}
                      >
                        Edit
                      </Button>
                      {item.isActive ? (
                        <Button
                          size="small"
                          variant="outlined"
                          color="warning"
                          disabled={busy || loading || busyItemId !== null || editingItemId !== null}
                          onClick={() => void setActive(item, false)}
                          sx={{ minHeight: 44 }}
                        >
                          Deactivate
                        </Button>
                      ) : (
                        <Button
                          size="small"
                          variant="outlined"
                          color="primary"
                          disabled={busy || loading || busyItemId !== null || editingItemId !== null}
                          onClick={() => void setActive(item, true)}
                          sx={{ minHeight: 44 }}
                        >
                          Reactivate
                        </Button>
                      )}
                    </Stack>
                  </Stack>
                )}
                {(item.concepts.length > 0 || item.relationship) && (
                  <Stack
                    spacing={0.5}
                    sx={{
                      p: 1.25,
                      borderRadius: 1.5,
                      bgcolor: 'background.default',
                      border: 1,
                      borderColor: 'divider',
                    }}
                  >
                    {item.concepts.map((concept) => (
                      <Typography key={concept.conceptId} variant="caption" color="text.secondary" sx={{ overflowWrap: 'anywhere' }}>
                        Approved source evidence: {concept.evidence}
                      </Typography>
                    ))}
                    {item.relationship && (
                      <Typography variant="caption" color="text.secondary" sx={{ overflowWrap: 'anywhere' }}>
                        Approved relationship evidence: {item.relationship.evidence}
                      </Typography>
                    )}
                  </Stack>
                )}
              </Stack>
            </Paper>
          ))}
        </Stack>
      )}
    </Stack>
  )
}
