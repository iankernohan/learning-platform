import { useState } from 'react'
import { Alert, Box, Button, Chip, MenuItem, Stack, TextField, Typography } from '@mui/material'
import {
  deactivateRetrievalItem,
  generateRetrievalItems,
  listRetrievalItems,
  reactivateRetrievalItem,
  updateRetrievalItem,
} from './retrievalItems'
import type { RetrievalItem, RetrievalItemUpdate } from './retrievalItems'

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
          disabled={busy || loading || busyItemId !== null || editingItemId !== null || approvedConceptCount === 0}
          onClick={() => void generate()}
        >
          {busy ? 'Generating retrieval items…' : 'Generate retrieval items'}
        </Button>
        <Button
          disabled={loading || busy || busyItemId !== null || editingItemId !== null}
          onClick={() => void loadItems()}
        >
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
                <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                  <Typography variant="subtitle2">{item.exerciseType}</Typography>
                  <Chip size="small" label={item.isActive ? 'Active' : 'Inactive'} />
                </Stack>
                {editingItemId === item.id && draft ? (
                  <>
                    <TextField
                      label="Prompt"
                      multiline
                      value={draft.prompt}
                      disabled={busyItemId === item.id}
                      onChange={(event) => setDraft({ ...draft, prompt: event.target.value })}
                    />
                    <TextField
                      select
                      label="Exercise type"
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
                      value={draft.referenceAnswer}
                      disabled={busyItemId === item.id}
                      onChange={(event) => setDraft({ ...draft, referenceAnswer: event.target.value })}
                    />
                    <TextField
                      label="Evaluation rubric"
                      multiline
                      value={draft.evaluationRubric}
                      disabled={busyItemId === item.id}
                      onChange={(event) => setDraft({ ...draft, evaluationRubric: event.target.value })}
                    />
                    <Stack direction="row" spacing={1}>
                      <Button disabled={busyItemId === item.id} onClick={() => void save(item.id)}>
                        {busyItemId === item.id ? 'Saving…' : 'Save'}
                      </Button>
                      <Button disabled={busyItemId === item.id} onClick={cancelEdit}>Cancel</Button>
                    </Stack>
                  </>
                ) : (
                  <>
                    <Typography sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{item.prompt}</Typography>
                    <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
                      Reference answer: {item.referenceAnswer}
                    </Typography>
                    <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
                      Evaluation rubric: {item.evaluationRubric}
                    </Typography>
                    <Stack direction="row" spacing={1}>
                      <Button
                        disabled={busy || loading || busyItemId !== null || editingItemId !== null}
                        onClick={() => edit(item)}
                      >
                        Edit
                      </Button>
                      {item.isActive ? (
                        <Button
                          disabled={busy || loading || busyItemId !== null || editingItemId !== null}
                          onClick={() => void setActive(item, false)}
                        >
                          Deactivate
                        </Button>
                      ) : (
                        <Button
                          disabled={busy || loading || busyItemId !== null || editingItemId !== null}
                          onClick={() => void setActive(item, true)}
                        >
                          Reactivate
                        </Button>
                      )}
                    </Stack>
                  </>
                )}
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
