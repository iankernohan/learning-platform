import { useCallback, useEffect, useRef, useState } from 'react'
import { Alert, Box, Button, Chip, Collapse, MenuItem, Skeleton, Stack, TextField, Typography } from '@mui/material'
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
  showTransmissionNotice = true,
  onKnowledgeChanged,
}: {
  token: string
  sourceId: string
  approvedConceptCount: number
  showTransmissionNotice?: boolean
  onKnowledgeChanged?: () => void
}) {
  const [items, setItems] = useState<RetrievalItem[]>([])
  const [loadedSourceId, setLoadedSourceId] = useState<string | null>(null)
  const [reloading, setReloading] = useState(false)
  const [busy, setBusy] = useState(false)
  const [busyItemId, setBusyItemId] = useState<string | null>(null)
  const [editState, setEditState] = useState<{
    sourceId: string
    itemId: string
    draft: RetrievalItemUpdate
  } | null>(null)
  const [confirmDeactivateState, setConfirmDeactivateState] = useState<{
    sourceId: string
    itemId: string
  } | null>(null)
  const [revealedState, setRevealedState] = useState<{
    sourceId: string
    ids: Record<string, boolean>
  }>({ sourceId, ids: {} })
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  const editingItemId = editState?.sourceId === sourceId ? editState.itemId : null
  const draft = editState?.sourceId === sourceId ? editState.draft : null
  const confirmDeactivateItemId = confirmDeactivateState?.sourceId === sourceId
    ? confirmDeactivateState.itemId
    : null
  const revealedIds = revealedState.sourceId === sourceId ? revealedState.ids : {}

  const latestTokenRef = useRef(token)
  useEffect(() => {
    latestTokenRef.current = token
  }, [token])

  const hasLoaded = loadedSourceId === sourceId
  const loading = !hasLoaded || reloading

  const loadItems = useCallback(async () => {
    setReloading(true)
    setError('')
    try {
      setItems(await listRetrievalItems(latestTokenRef.current, sourceId))
      setLoadedSourceId(sourceId)
    } catch (reason) {
      setError(message(reason))
      setLoadedSourceId(sourceId)
    } finally {
      setReloading(false)
    }
  }, [sourceId])

  useEffect(() => {
    let active = true
    listRetrievalItems(latestTokenRef.current, sourceId)
      .then((loaded) => {
        if (active) {
          setItems(loaded)
          setError('')
          setLoadedSourceId(sourceId)
        }
      })
      .catch((reason: unknown) => {
        if (active) {
          setError(message(reason))
          setLoadedSourceId(sourceId)
        }
      })
    return () => {
      active = false
    }
  }, [sourceId])

  async function generate() {
    setBusy(true)
    setError('')
    setNotice('')
    setConfirmDeactivateState(null)
    try {
      setItems(await generateRetrievalItems(token, sourceId))
      setLoadedSourceId(sourceId)
      setNotice('Retrieval items generated.')
      onKnowledgeChanged?.()
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  function edit(item: RetrievalItem) {
    setConfirmDeactivateState(null)
    setEditState({
      sourceId,
      itemId: item.id,
      draft: {
        prompt: item.prompt,
        exerciseType: item.exerciseType,
        referenceAnswer: item.referenceAnswer,
        evaluationRubric: item.evaluationRubric,
      },
    })
    setError('')
    setNotice('')
  }

  function updateDraft(nextDraft: RetrievalItemUpdate) {
    setEditState((current) =>
      current && current.sourceId === sourceId
        ? { ...current, draft: nextDraft }
        : current,
    )
  }

  function cancelEdit() {
    setEditState(null)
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

    setEditState(null)
    await refreshAfterChange()
    setNotice('Retrieval item updated.')
    onKnowledgeChanged?.()
    setBusyItemId(null)
  }

  async function setActive(item: RetrievalItem, isActive: boolean) {
    setConfirmDeactivateState(null)
    setBusyItemId(item.id)
    setError('')
    setNotice('')
    try {
      if (isActive) await reactivateRetrievalItem(token, item.id)
      else await deactivateRetrievalItem(token, item.id)
      await refreshAfterChange()
      setNotice(isActive ? 'Retrieval item reactivated.' : 'Retrieval item deactivated.')
      onKnowledgeChanged?.()
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusyItemId(null)
    }
  }

  return (
    <Stack spacing={2}>
      <Typography component="h3" variant="h6">Source-linked retrieval items</Typography>
      {error && (
        <Alert
          severity="error"
          action={
            hasLoaded && items.length === 0 ? (
              <Button
                color="inherit"
                size="small"
                disabled={loading}
                onClick={() => void loadItems()}
                sx={{ minHeight: 44, whiteSpace: 'nowrap' }}
              >
                Retry loading retrieval items
              </Button>
            ) : undefined
          }
          sx={{ alignItems: 'center' }}
        >
          {error}
        </Alert>
      )}
      {notice && <Alert severity="success" role="status">{notice}</Alert>}
      <Stack spacing={1}>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25} useFlexGap>
          <Button
            variant={items.length === 0 ? 'contained' : 'outlined'}
            disabled={busy || loading || busyItemId !== null || editingItemId !== null || approvedConceptCount === 0}
            onClick={() => void generate()}
            sx={{ minHeight: 44 }}
          >
            {busy ? 'Generating retrieval items…' : 'Generate retrieval items'}
          </Button>
        </Stack>
        {approvedConceptCount === 0 && (
          <Typography variant="body2" color="text.secondary">
            Accept at least one concept before generating retrieval items.
          </Typography>
        )}
      </Stack>
      {loading && (
        <Stack spacing={1.25} role="status" aria-label="Loading retrieval items">
          <Typography variant="body2" color="text.secondary">Loading retrieval items…</Typography>
          <Skeleton variant="rounded" height={88} sx={{ borderRadius: 2 }} />
        </Stack>
      )}
      {!loading && hasLoaded && !error && items.length === 0 && (
        <Typography variant="body2" color="text.secondary">
          No retrieval items have been generated for this source yet.
        </Typography>
      )}
      {items.length > 0 && (
        <Stack component="ul" spacing={0} sx={{ listStyle: 'none', m: 0, p: 0 }}>
          {items.map((item) => {
            const isRevealed = Boolean(revealedIds[item.id])
            const detailsId = `retrieval-item-details-${item.id}`
            const isConfirmingDeactivate = confirmDeactivateItemId === item.id
            const hasEvidence = item.concepts.length > 0 || Boolean(item.relationship)

            return (
              <Box
                component="li"
                key={item.id}
                sx={{
                  py: 2,
                  borderTop: 1,
                  borderColor: 'divider',
                }}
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
                      <Typography variant="body2" color="text.secondary">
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
                        onChange={(event) => updateDraft({ ...draft, prompt: event.target.value })}
                      />
                      <TextField
                        select
                        label="Exercise type"
                        fullWidth
                        value={draft.exerciseType}
                        disabled={busyItemId === item.id}
                        onChange={(event) => updateDraft({ ...draft, exerciseType: event.target.value })}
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
                        onChange={(event) => updateDraft({ ...draft, referenceAnswer: event.target.value })}
                      />
                      <TextField
                        label="Evaluation rubric"
                        multiline
                        minRows={2}
                        fullWidth
                        value={draft.evaluationRubric}
                        disabled={busyItemId === item.id}
                        onChange={(event) => updateDraft({ ...draft, evaluationRubric: event.target.value })}
                      />
                      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} useFlexGap>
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
                      <Typography variant="subtitle1" sx={{ fontWeight: 600, whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', maxWidth: '72ch' }}>
                        {item.prompt}
                      </Typography>
                      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} useFlexGap sx={{ pt: 0.5, flexWrap: 'wrap' }}>
                        <Button
                          size="small"
                          variant="text"
                          aria-expanded={isRevealed}
                          aria-controls={detailsId}
                          onClick={() => setRevealedState((current) => {
                            const ids = current.sourceId === sourceId ? current.ids : {}
                            return { sourceId, ids: { ...ids, [item.id]: !ids[item.id] } }
                          })}
                          sx={{ minHeight: 44 }}
                        >
                          {isRevealed ? 'Hide answer & rubric' : 'Show answer & rubric'}
                        </Button>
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
                            disabled={busy || loading || busyItemId !== null || editingItemId !== null || isConfirmingDeactivate}
                            onClick={() => setConfirmDeactivateState({ sourceId, itemId: item.id })}
                            sx={{ minHeight: 44 }}
                          >
                            Deactivate
                          </Button>
                        ) : (
                          <Button
                            size="small"
                            variant="outlined"
                            color="success"
                            disabled={busy || loading || busyItemId !== null || editingItemId !== null}
                            onClick={() => void setActive(item, true)}
                            sx={{ minHeight: 44 }}
                          >
                            Reactivate
                          </Button>
                        )}
                      </Stack>
                      {isConfirmingDeactivate && item.isActive && (
                        <Alert severity="warning">
                          <Stack spacing={1}>
                            <Typography variant="body2">
                              Deactivating pauses future FSRS recalls for this question. Your past review history is preserved, and you can reactivate it anytime.
                            </Typography>
                            <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
                              <Button
                                size="small"
                                variant="contained"
                                color="warning"
                                disabled={busyItemId === item.id}
                                onClick={() => void setActive(item, false)}
                                sx={{ minHeight: 44 }}
                              >
                                Confirm deactivate
                              </Button>
                              <Button
                                size="small"
                                variant="text"
                                disabled={busyItemId === item.id}
                                onClick={() => setConfirmDeactivateState(null)}
                                sx={{ minHeight: 44 }}
                              >
                                Cancel
                              </Button>
                            </Stack>
                          </Stack>
                        </Alert>
                      )}
                      <Collapse id={detailsId} in={isRevealed} unmountOnExit>
                        <Stack spacing={1} sx={{ pt: 0.5 }}>
                          <Typography variant="body2" color="text.secondary" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', maxWidth: '72ch' }}>
                            Reference answer: {item.referenceAnswer}
                          </Typography>
                          <Typography variant="body2" color="text.secondary" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', maxWidth: '72ch' }}>
                            Evaluation rubric: {item.evaluationRubric}
                          </Typography>
                          {hasEvidence && (
                            <Box
                              sx={{
                                p: 1.5,
                                borderRadius: 2,
                                bgcolor: 'surface.subtle',
                              }}
                            >
                              <Stack spacing={0.5}>
                                {item.concepts.map((concept) => (
                                  <Typography
                                    key={`${item.id}-${concept.conceptId}`}
                                    variant="body2"
                                    color="text.secondary"
                                    sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', maxWidth: '72ch' }}
                                  >
                                    Approved source evidence: {concept.evidence}
                                  </Typography>
                                ))}
                                {item.relationship && (
                                  <Typography
                                    variant="body2"
                                    color="text.secondary"
                                    sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', maxWidth: '72ch' }}
                                  >
                                    Approved relationship evidence: {item.relationship.evidence}
                                  </Typography>
                                )}
                              </Stack>
                            </Box>
                          )}
                        </Stack>
                      </Collapse>
                    </Stack>
                  )}
                  {editingItemId === item.id && hasEvidence && (
                    <Box
                      sx={{
                        p: 1.5,
                        borderRadius: 2,
                        bgcolor: 'surface.subtle',
                      }}
                    >
                      <Stack spacing={0.5}>
                        {item.concepts.map((concept) => (
                          <Typography
                            key={`${item.id}-${concept.conceptId}`}
                            variant="body2"
                            color="text.secondary"
                            sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', maxWidth: '72ch' }}
                          >
                            Approved source evidence: {concept.evidence}
                          </Typography>
                        ))}
                        {item.relationship && (
                          <Typography
                            variant="body2"
                            color="text.secondary"
                            sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', maxWidth: '72ch' }}
                          >
                            Approved relationship evidence: {item.relationship.evidence}
                          </Typography>
                        )}
                      </Stack>
                    </Box>
                  )}
                </Stack>
              </Box>
            )
          })}
        </Stack>
      )}
      {showTransmissionNotice && <ProviderTransmissionNotice workflow="retrieval" />}
    </Stack>
  )
}
