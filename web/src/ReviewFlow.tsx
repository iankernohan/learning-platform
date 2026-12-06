import { useCallback, useEffect, useRef, useState } from 'react'
import type { FormEvent, KeyboardEvent as ReactKeyboardEvent } from 'react'
import {
  Alert,
  Box,
  Button,
  Chip,
  Collapse,
  FormControl,
  FormControlLabel,
  LinearProgress,
  Paper,
  Radio,
  RadioGroup,
  Stack,
  TextField,
  Typography,
} from '@mui/material'
import { alpha } from '@mui/material/styles'
import {
  confirmReviewRating,
  getReviewHistory,
  startOrResumeReview,
  submitReviewAnswer,
} from './reviewSessions'
import type { ReviewHistoryItem, ReviewRating, ReviewSession } from './reviewSessions'
import {
  deactivateRetrievalItem,
  getRetrievalItem,
  reactivateRetrievalItem,
  updateRetrievalItem,
} from './retrievalItems'
import type { RetrievalItem } from './retrievalItems'
import { ProviderTransmissionNotice } from './ProviderTransmissionNotice'

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

interface RatingOption {
  value: ReviewRating
  shortcut: string
  description: string
}

const ratingOptions: RatingOption[] = [
  { value: 'Again', shortcut: '1', description: 'Failed recall' },
  { value: 'Hard', shortcut: '2', description: 'Recalled with significant difficulty' },
  { value: 'Good', shortcut: '3', description: 'Recalled with reasonable effort' },
  { value: 'Easy', shortcut: '4', description: 'Recalled effortlessly' },
]

export function ReviewFlow({
  token,
  autoStart = false,
  conceptId = null,
  onSessionComplete,
}: {
  token: string
  autoStart?: boolean
  conceptId?: string | null
  onSessionComplete?: () => void
}) {
  const [initialToken] = useState(token)
  const [session, setSession] = useState<ReviewSession | null>(null)
  const [answer, setAnswer] = useState('')
  const [rating, setRating] = useState<ReviewRating | ''>('')
  const [evidenceOpen, setEvidenceOpen] = useState(false)
  const [followUpSkipped, setFollowUpSkipped] = useState(false)
  const [history, setHistory] = useState<ReviewHistoryItem[]>([])
  const [historyLoaded, setHistoryLoaded] = useState(false)
  const [loading, setLoading] = useState(autoStart)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [historyError, setHistoryError] = useState('')
  const [itemEditorOpen, setItemEditorOpen] = useState(false)
  const [editingItem, setEditingItem] = useState<RetrievalItem | null>(null)
  const [itemDraft, setItemDraft] = useState({
    prompt: '',
    exerciseType: 'Recall',
    referenceAnswer: '',
    evaluationRubric: '',
  })
  const [itemLoading, setItemLoading] = useState(false)
  const [itemBusy, setItemBusy] = useState(false)
  const [itemError, setItemError] = useState('')
  const [itemNotice, setItemNotice] = useState('')
  const onSessionCompleteRef = useRef(onSessionComplete)

  useEffect(() => {
    onSessionCompleteRef.current = onSessionComplete
  }, [onSessionComplete])

  const current = session?.currentItem ?? null
  const evaluation = current?.evaluation ?? null
  const awaitingFollowUp = Boolean(evaluation?.followUpQuestion && !followUpSkipped)
  const readyToConfirm = Boolean(evaluation && !awaitingFollowUp)

  const applySession = useCallback((next: ReviewSession | null) => {
    setSession((prev) => {
      if (prev?.currentItem?.sessionItemId !== next?.currentItem?.sessionItemId) {
        setEvidenceOpen(false)
      }
      return next
    })
    setFollowUpSkipped(false)
    const item = next?.currentItem
    const needsFollowUp = Boolean(item?.evaluation?.followUpQuestion)
    setAnswer(needsFollowUp ? '' : item?.answer ?? '')
    setRating(needsFollowUp ? '' : item?.evaluation?.suggestedRating ?? '')
    if (next && !next.currentItem) {
      onSessionCompleteRef.current?.()
    }
  }, [])

  const loadSession = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      applySession(await startOrResumeReview(token, conceptId))
    } catch (reason) {
      setError(message(reason))
    } finally {
      setLoading(false)
    }
  }, [applySession, conceptId, token])

  useEffect(() => {
    if (!autoStart) return
    let active = true
    startOrResumeReview(initialToken, conceptId)
      .then((next) => {
        if (active) applySession(next)
      })
      .catch((reason: unknown) => {
        if (active) setError(message(reason))
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => { active = false }
  }, [autoStart, applySession, conceptId, initialToken])

  useEffect(() => {
    if (!readyToConfirm || busy) return

    function handleKeyDown(event: KeyboardEvent) {
      if (event.metaKey || event.ctrlKey || event.altKey) return
      const target = event.target as HTMLElement | null
      if (target) {
        const tag = target.tagName
        const isRadio = tag === 'INPUT' && (target as HTMLInputElement).type === 'radio'
        if ((tag === 'TEXTAREA' || tag === 'SELECT' || (tag === 'INPUT' && !isRadio) || target.isContentEditable)) {
          return
        }
      }
      const matched = ratingOptions.find((option) => option.shortcut === event.key)
      if (matched) {
        event.preventDefault()
        setRating(matched.value)
      }
    }

    window.addEventListener('keydown', handleKeyDown)
    return () => window.removeEventListener('keydown', handleKeyDown)
  }, [readyToConfirm, busy])

  async function sendAnswer(submittedAnswer: string) {
    if (!session || !current || !submittedAnswer.trim()) {
      setError('Enter an answer before submitting.')
      return
    }
    setBusy(true)
    setError('')
    try {
      applySession(await submitReviewAnswer(
        token,
        session.id,
        current.sessionItemId,
        submittedAnswer,
        awaitingFollowUp,
      ))
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  async function submitAnswer(event: FormEvent) {
    event.preventDefault()
    await sendAnswer(answer)
  }

  function handleComposerKeyDown(event: ReactKeyboardEvent<HTMLDivElement>) {
    if ((event.metaKey || event.ctrlKey) && event.key === 'Enter') {
      event.preventDefault()
      if (!busy && answer.trim()) {
        void sendAnswer(answer)
      }
    }
  }

  async function confirmRating(selectedRating = rating) {
    if (!session || !current || !selectedRating) return
    setBusy(true)
    setError('')
    try {
      applySession(await confirmReviewRating(token, session.id, current.sessionItemId, selectedRating))
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  async function showHistory() {
    setHistoryError('')
    try {
      setHistory((await getReviewHistory(token)).items)
      setHistoryLoaded(true)
    } catch (reason) {
      setHistoryError(message(reason))
    }
  }

  async function openItemEditor(retrievalItemId: string) {
    setItemEditorOpen(true)
    setItemLoading(true)
    setItemError('')
    setItemNotice('')
    try {
      const loaded = await getRetrievalItem(token, retrievalItemId)
      setEditingItem(loaded)
      setItemDraft({
        prompt: loaded.prompt,
        exerciseType: loaded.exerciseType,
        referenceAnswer: loaded.referenceAnswer,
        evaluationRubric: loaded.evaluationRubric,
      })
    } catch (reason) {
      setEditingItem(null)
      setItemError(message(reason))
    } finally {
      setItemLoading(false)
    }
  }

  async function saveItemEdit() {
    if (!editingItem) return
    setItemBusy(true)
    setItemError('')
    setItemNotice('')
    try {
      await updateRetrievalItem(token, editingItem.id, itemDraft)
      setEditingItem((prev) => (prev ? { ...prev, ...itemDraft } : prev))
      setItemNotice('Retrieval item updated.')
    } catch (reason) {
      setItemError(message(reason))
    } finally {
      setItemBusy(false)
    }
  }

  async function toggleItemActive() {
    if (!editingItem) return
    setItemBusy(true)
    setItemError('')
    setItemNotice('')
    try {
      if (editingItem.isActive) {
        await deactivateRetrievalItem(token, editingItem.id)
        setEditingItem((prev) => (prev ? { ...prev, isActive: false } : prev))
        setItemNotice('Retrieval item deactivated.')
      } else {
        await reactivateRetrievalItem(token, editingItem.id)
        setEditingItem((prev) => (prev ? { ...prev, isActive: true } : prev))
        setItemNotice('Retrieval item reactivated.')
      }
    } catch (reason) {
      setItemError(message(reason))
    } finally {
      setItemBusy(false)
    }
  }

  const progressPercent = session && session.progress.totalItems > 0
    ? Math.round((session.progress.completedItems / session.progress.totalItems) * 100)
    : 0

  return (
    <Stack spacing={2.5} sx={{ maxWidth: 760 }}>
      <Stack spacing={1}>
        <Stack direction="row" sx={{ alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap', gap: 1 }}>
          <Typography component="h2" variant="h5">Daily review</Typography>
          {session && (
            <Typography role="status" variant="body2" color="text.secondary" sx={{ fontWeight: 500 }}>
              {session.progress.completedItems} of {session.progress.totalItems} items complete
            </Typography>
          )}
        </Stack>
        {session && session.progress.totalItems > 0 && (
          <LinearProgress
            variant="determinate"
            value={progressPercent}
            aria-label="Session progress"
            sx={{ height: 6, borderRadius: 3, bgcolor: 'divider' }}
          />
        )}
        <ProviderTransmissionNotice workflow="evaluation" />
      </Stack>

      {error && <Alert severity="error">{error}</Alert>}

      {!session && (
        <Paper variant="outlined" sx={{ p: 3, borderRadius: 3 }}>
          <Stack spacing={1.5} sx={{ alignItems: 'flex-start' }}>
            <Typography variant="body1">
              Practice due concepts through active recall, grounded feedback, and spaced repetition.
            </Typography>
            <Button variant="contained" onClick={() => void loadSession()} disabled={loading}>
              {loading ? 'Loading review…' : 'Start or resume review'}
            </Button>
          </Stack>
        </Paper>
      )}

      {session && !current && (
        <Paper variant="outlined" sx={{ p: 3, borderRadius: 3 }}>
          <Stack spacing={1}>
            <Typography component="h3" variant="h6">Session complete</Typography>
            <Typography variant="body1" color="text.secondary">
              Review session complete. No due items remain.
            </Typography>
            <Typography variant="body2" color="text.secondary">
              Completed {session.progress.completedItems} {session.progress.completedItems === 1 ? 'item' : 'items'} in this session.
            </Typography>
          </Stack>
        </Paper>
      )}

      {session && current && (
        <Stack spacing={2}>
          {/* Tutor question bubble */}
          <Paper variant="outlined" sx={{ p: 2.5, borderRadius: 3, bgcolor: 'background.paper' }}>
            <Stack spacing={1}>
              <Stack direction="row" spacing={1} sx={{ alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap' }}>
                <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                  <Typography variant="subtitle2" color="text.secondary">
                    Question {session.progress.currentItemNumber} · {current.exerciseType}
                  </Typography>
                  {current.isNew && <Chip size="small" label="New" variant="outlined" />}
                </Stack>
                <Button
                  size="small"
                  variant="text"
                  disabled={busy || itemLoading}
                  onClick={() => void openItemEditor(current.retrievalItemId)}
                >
                  Edit / deactivate item
                </Button>
              </Stack>
              <Typography component="h3" variant="h6" sx={{ lineHeight: 1.45 }}>
                {current.prompt}
              </Typography>
            </Stack>
          </Paper>

          {/* Learner initial answer bubble */}
          {evaluation && current.answer && (
            <Box sx={{ display: 'flex', justifyContent: 'flex-end' }}>
              <Paper
                variant="outlined"
                sx={{
                  p: 2,
                  borderRadius: 3,
                  maxWidth: '88%',
                  bgcolor: (theme) =>
                    theme.palette.mode === 'dark'
                      ? alpha(theme.palette.common.white, 0.05)
                      : alpha(theme.palette.text.primary, 0.04),
                  borderColor: 'divider',
                }}
              >
                <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5, fontWeight: 600 }}>
                  Your answer
                </Typography>
                <Typography variant="body1" sx={{ whiteSpace: 'pre-wrap' }}>
                  {current.answer}
                </Typography>
              </Paper>
            </Box>
          )}

          {/* Tutor grounded evaluation bubble */}
          {evaluation && (
            <Paper variant="outlined" sx={{ p: 2.5, borderRadius: 3, bgcolor: 'background.paper' }}>
              <Stack spacing={1.5}>
                <Alert severity="info" sx={{ '& .MuiAlert-message': { width: '100%' } }}>
                  {evaluation.feedback}
                </Alert>

                {evaluation.completeness && evaluation.conceptualUnderstanding && evaluation.relevance && (
                  <Typography variant="body2" color="text.secondary">
                    Correctness: {evaluation.correctness} · Completeness: {evaluation.completeness}
                    {' · '}Conceptual understanding: {evaluation.conceptualUnderstanding}
                    {' · '}Relevance: {evaluation.relevance}
                  </Typography>
                )}

                {evaluation.omissions.length > 0 && (
                  <Stack spacing={0.5}>
                    {evaluation.omissions.map((finding, index) => (
                      <Typography key={`omission-${index}`} variant="body2">
                        Omission: {finding.description}
                      </Typography>
                    ))}
                  </Stack>
                )}

                {evaluation.misconceptions.length > 0 && (
                  <Stack spacing={0.5}>
                    {evaluation.misconceptions.map((finding, index) => (
                      <Box key={`misconception-${index}`}>
                        {finding.learnerAnswerQuote && (
                          <Typography variant="body2" color="text.secondary">
                            You wrote: “{finding.learnerAnswerQuote}”.
                          </Typography>
                        )}
                        <Typography variant="body2">
                          Approved-material correction: {finding.description}
                        </Typography>
                      </Box>
                    ))}
                  </Stack>
                )}

                {evaluation.evidenceUsed.length > 0 && (
                  <Box>
                    <Button
                      size="small"
                      variant="text"
                      aria-expanded={evidenceOpen}
                      onClick={() => setEvidenceOpen((open) => !open)}
                      sx={{ px: 0.5 }}
                    >
                      {evidenceOpen
                        ? 'Hide source evidence'
                        : `Source evidence (${evaluation.evidenceUsed.length})`}
                    </Button>
                    <Collapse in={evidenceOpen}>
                      <Stack
                        spacing={0.75}
                        sx={{
                          mt: 1,
                          p: 1.5,
                          borderRadius: 2,
                          bgcolor: 'background.default',
                          border: '1px solid',
                          borderColor: 'divider',
                        }}
                      >
                        <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 600 }}>
                          Grounded in approved source excerpts
                        </Typography>
                        {evaluation.evidenceUsed.map((excerpt, index) => (
                          <Typography key={`evidence-${index}`} variant="body2" color="text.secondary">
                            “{excerpt}”
                          </Typography>
                        ))}
                      </Stack>
                    </Collapse>
                  </Box>
                )}
              </Stack>
            </Paper>
          )}

          {/* Prior follow-up turns transcript */}
          {evaluation && current.followUpTurns && current.followUpTurns.length > 0 ? (
            current.followUpTurns.map((turn, index) => (
              <Stack key={`follow-up-turn-${index}`} spacing={1.5}>
                {turn.question && (
                  <Paper variant="outlined" sx={{ p: 2.5, borderRadius: 3, bgcolor: 'background.paper' }}>
                    <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5, fontWeight: 600 }}>
                      Follow-up question {current.followUpTurns!.length > 1 || evaluation.followUpQuestion ? index + 1 : ''}
                    </Typography>
                    <Typography variant="body1">{turn.question}</Typography>
                  </Paper>
                )}
                <Box sx={{ display: 'flex', justifyContent: 'flex-end' }}>
                  <Paper
                    variant="outlined"
                    sx={{
                      p: 2,
                      borderRadius: 3,
                      maxWidth: '88%',
                      bgcolor: (theme) =>
                      theme.palette.mode === 'dark'
                        ? alpha(theme.palette.common.white, 0.05)
                        : alpha(theme.palette.text.primary, 0.04),
                      borderColor: 'divider',
                    }}
                  >
                    <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5, fontWeight: 600 }}>
                      Your follow-up
                    </Typography>
                    <Typography variant="body1" sx={{ whiteSpace: 'pre-wrap' }}>
                      {turn.answer}
                    </Typography>
                  </Paper>
                </Box>
              </Stack>
            ))
          ) : (
            evaluation && current.followUpAnswer && (
              <Box sx={{ display: 'flex', justifyContent: 'flex-end' }}>
                <Paper
                  variant="outlined"
                  sx={{
                    p: 2,
                    borderRadius: 3,
                    maxWidth: '88%',
                    bgcolor: (theme) =>
                      theme.palette.mode === 'dark'
                        ? alpha(theme.palette.common.white, 0.05)
                        : alpha(theme.palette.text.primary, 0.04),
                    borderColor: 'divider',
                  }}
                >
                  <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5, fontWeight: 600 }}>
                    Your follow-up
                  </Typography>
                  <Typography variant="body1" sx={{ whiteSpace: 'pre-wrap' }}>
                    {current.followUpAnswer}
                  </Typography>
                </Paper>
              </Box>
            )
          )}

          {/* Current optional conversational follow-up question */}
          {evaluation?.followUpQuestion && !followUpSkipped && (
            <Paper variant="outlined" sx={{ p: 2.5, borderRadius: 3, bgcolor: 'background.paper' }}>
              <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5, fontWeight: 600 }}>
                Follow-up question
              </Typography>
              <Typography variant="body1">{evaluation.followUpQuestion}</Typography>
            </Paper>
          )}

          {/* Answer / follow-up composer */}
          {!readyToConfirm && (
            <Paper variant="outlined" sx={{ p: 2.5, borderRadius: 3, bgcolor: 'background.paper' }}>
              <Box component="form" onSubmit={(event: FormEvent) => void submitAnswer(event)}>
                <Stack spacing={1.5}>
                  <TextField
                    label={awaitingFollowUp ? 'Follow-up answer' : 'Your answer'}
                    multiline
                    minRows={3}
                    fullWidth
                    disabled={busy}
                    value={answer}
                    onChange={(event) => setAnswer(event.target.value)}
                    onKeyDown={handleComposerKeyDown}
                  />
                  <Stack direction="row" sx={{ alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap', gap: 1 }}>
                    <Typography variant="caption" color="text.secondary">
                      Press Ctrl+Enter or Cmd+Enter to submit
                    </Typography>
                    <Stack direction="row" spacing={1}>
                      {awaitingFollowUp && (
                        <Button
                          type="button"
                          variant="text"
                          disabled={busy}
                          onClick={() => {
                            setFollowUpSkipped(true)
                            setRating(evaluation?.suggestedRating ?? '')
                          }}
                        >
                          Skip follow-up
                        </Button>
                      )}
                      <Button type="submit" variant="contained" disabled={busy || !answer.trim()}>
                        {busy ? 'Evaluating…' : awaitingFollowUp ? 'Submit follow-up' : 'Submit answer'}
                      </Button>
                    </Stack>
                  </Stack>
                </Stack>
              </Box>
            </Paper>
          )}

          {/* FSRS recall rating confirmation */}
          {readyToConfirm && evaluation && (
            <Paper variant="outlined" sx={{ p: 2.5, borderRadius: 3, bgcolor: 'background.paper' }}>
              <Stack spacing={2}>
                <Typography variant="body2">
                  Suggested recall rating (advisory): <strong>{evaluation.suggestedRating}</strong>
                </Typography>
                <FormControl component="fieldset">
                  <Typography component="legend" variant="subtitle2" sx={{ mb: 1 }}>
                    Confirm or change your recall rating (keys 1–4)
                  </Typography>
                  <RadioGroup
                    aria-label="Final rating"
                    value={rating}
                    onChange={(event) => setRating(event.target.value as ReviewRating)}
                    sx={{
                      display: 'grid',
                      gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' },
                      gap: 1,
                    }}
                  >
                    {ratingOptions.map((option) => {
                      const selected = rating === option.value
                      return (
                        <Paper
                          key={option.value}
                          variant="outlined"
                          onClick={() => {
                            if (!busy) setRating(option.value)
                          }}
                          sx={{
                            p: 1.25,
                            borderRadius: 2,
                            display: 'flex',
                            flexDirection: 'column',
                            gap: 0.25,
                            cursor: busy ? 'default' : 'pointer',
                            borderColor: selected ? 'primary.main' : 'divider',
                            bgcolor: selected
                              ? (theme) =>
                                  alpha(
                                    theme.palette.primary.main,
                                    theme.palette.mode === 'dark' ? 0.14 : 0.06,
                                  )
                              : 'background.paper',
                          }}
                        >
                          <Stack direction="row" spacing={1} sx={{ alignItems: 'center', justifyContent: 'space-between' }}>
                            <FormControlLabel
                              value={option.value}
                              disabled={busy}
                              control={<Radio size="small" sx={{ p: 0.25, mr: 0.75 }} />}
                              label={option.value}
                              sx={{
                                m: 0,
                                '& .MuiFormControlLabel-label': {
                                  fontWeight: 600,
                                  fontSize: '0.875rem',
                                },
                              }}
                            />
                            <Chip
                              size="small"
                              label={option.shortcut}
                              variant="outlined"
                              sx={{ height: 20, fontSize: '0.7rem' }}
                            />
                          </Stack>
                          <Typography variant="caption" color="text.secondary" sx={{ pl: 3.25 }}>
                            {option.description}
                          </Typography>
                        </Paper>
                      )
                    })}
                  </RadioGroup>
                </FormControl>
                <Box>
                  <Button variant="contained" disabled={busy || !rating} onClick={() => void confirmRating()}>
                    {busy ? 'Saving review…' : 'Confirm rating'}
                  </Button>
                </Box>
              </Stack>
            </Paper>
          )}
        </Stack>
      )}

      {itemEditorOpen && (
        <Paper variant="outlined" sx={{ p: 2.5, borderRadius: 3, bgcolor: 'background.paper' }}>
          <Stack spacing={1.5}>
            <Stack direction="row" spacing={1} sx={{ alignItems: 'center', justifyContent: 'space-between' }}>
              <Typography component="h3" variant="subtitle1" sx={{ fontWeight: 600 }}>
                Edit or deactivate retrieval item
              </Typography>
              <Button size="small" onClick={() => setItemEditorOpen(false)}>Close item editor</Button>
            </Stack>
            {itemLoading && <Typography role="status" variant="body2">Loading retrieval item…</Typography>}
            {itemError && <Alert severity="error">{itemError}</Alert>}
            {itemNotice && <Alert severity="success">{itemNotice}</Alert>}
            {editingItem && !itemLoading && (
              <>
                <TextField
                  label="Item prompt"
                  size="small"
                  multiline
                  minRows={2}
                  disabled={itemBusy}
                  value={itemDraft.prompt}
                  onChange={(event) => setItemDraft((prev) => ({ ...prev, prompt: event.target.value }))}
                />
                <TextField
                  label="Reference answer"
                  size="small"
                  multiline
                  minRows={2}
                  disabled={itemBusy}
                  value={itemDraft.referenceAnswer}
                  onChange={(event) => setItemDraft((prev) => ({ ...prev, referenceAnswer: event.target.value }))}
                />
                <TextField
                  label="Evaluation rubric"
                  size="small"
                  multiline
                  minRows={2}
                  disabled={itemBusy}
                  value={itemDraft.evaluationRubric}
                  onChange={(event) => setItemDraft((prev) => ({ ...prev, evaluationRubric: event.target.value }))}
                />
                <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
                  <Button size="small" variant="contained" disabled={itemBusy} onClick={() => void saveItemEdit()}>
                    Save item
                  </Button>
                  <Button
                    size="small"
                    variant="outlined"
                    color={editingItem.isActive ? 'warning' : 'primary'}
                    disabled={itemBusy}
                    onClick={() => void toggleItemActive()}
                  >
                    {editingItem.isActive ? 'Deactivate item' : 'Reactivate item'}
                  </Button>
                </Stack>
              </>
            )}
          </Stack>
        </Paper>
      )}

      <Box>
        <Button size="small" onClick={() => void showHistory()}>
          Show review history
        </Button>
        {historyError && <Alert severity="error" sx={{ mt: 1 }}>{historyError}</Alert>}
        {history.length > 0 && (
          <Stack component="ul" spacing={1} sx={{ mt: 1.5, pl: 2 }}>
            {history.map((item) => (
              <Box component="li" key={item.id}>
                <Stack direction="row" spacing={1} sx={{ alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap' }}>
                  <Typography variant="body2" sx={{ fontWeight: 600 }}>
                    {item.prompt} — {item.confirmedRating}
                  </Typography>
                  <Button size="small" variant="text" onClick={() => void openItemEditor(item.retrievalItemId)}>
                    Edit / deactivate
                  </Button>
                </Stack>
                <Typography variant="body2" color="text.secondary">
                  {item.evaluation.feedback}
                </Typography>
              </Box>
            ))}
          </Stack>
        )}
        {historyLoaded && history.length === 0 && !historyError && (
          <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>
            No completed reviews yet.
          </Typography>
        )}
      </Box>
    </Stack>
  )
}
