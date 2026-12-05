import { useCallback, useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import {
  Alert,
  Box,
  Button,
  FormControl,
  FormControlLabel,
  Radio,
  RadioGroup,
  Stack,
  TextField,
  Typography,
} from '@mui/material'
import { A2uiReview } from './A2uiReview'
import { validateA2uiReview } from './a2uiReviewProtocol'
import type { A2uiReviewSurface } from './a2uiReviewProtocol'
import {
  confirmReviewRating,
  getReviewHistory,
  startOrResumeReview,
  submitReviewAnswer,
} from './reviewSessions'
import type { ReviewHistoryItem, ReviewRating, ReviewSession } from './reviewSessions'
import { ProviderTransmissionNotice } from './ProviderTransmissionNotice'

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

const ratings: ReviewRating[] = ['Again', 'Hard', 'Good', 'Easy']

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
  const [a2uiSurface, setA2uiSurface] = useState<A2uiReviewSurface | null>(null)
  const [a2uiRevision, setA2uiRevision] = useState(0)
  const [answer, setAnswer] = useState('')
  const [rating, setRating] = useState<ReviewRating | ''>('')
  const [history, setHistory] = useState<ReviewHistoryItem[]>([])
  const [loading, setLoading] = useState(autoStart)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [historyError, setHistoryError] = useState('')
  const onSessionCompleteRef = useRef(onSessionComplete)

  useEffect(() => {
    onSessionCompleteRef.current = onSessionComplete
  }, [onSessionComplete])

  const current = session?.currentItem ?? null
  const evaluation = current?.evaluation ?? null
  const awaitingFollowUp = Boolean(evaluation?.followUpQuestion && !current?.followUpAnswer)
  const readyToConfirm = Boolean(evaluation && !awaitingFollowUp)

  const applySession = useCallback((next: ReviewSession | null) => {
    setSession(next)
    setA2uiSurface(next ? validateA2uiReview(next.a2ui) : null)
    setA2uiRevision((revision) => revision + 1)
    const item = next?.currentItem
    const needsFollowUp = Boolean(item?.evaluation?.followUpQuestion && !item.followUpAnswer)
    setAnswer(needsFollowUp ? item?.followUpAnswer ?? '' : item?.answer ?? '')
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
    } catch (reason) {
      setHistoryError(message(reason))
    }
  }

  return (
    <Stack spacing={2.5}>
      <Box>
        <Typography component="h2" variant="h5">Daily review</Typography>
        <ProviderTransmissionNotice workflow="evaluation" />
      </Box>
      {error && <Alert severity="error">{error}</Alert>}
      {!session && <Box>
        <Button variant="contained" onClick={() => void loadSession()} disabled={loading}>
          {loading ? 'Loading review…' : 'Start or resume review'}
        </Button>
      </Box>}
      {session && a2uiSurface && <A2uiReview
        key={a2uiRevision}
        surface={a2uiSurface}
        disabled={busy}
        onSubmitAnswer={(submittedAnswer) => void sendAnswer(submittedAnswer)}
        onConfirmRating={(selectedRating) => void confirmRating(selectedRating)}
      />}
      {session && !a2uiSurface && <Box>
        <Typography role="status">
          {session.progress.completedItems} of {session.progress.totalItems} items complete
        </Typography>
        {!current && <Typography sx={{ mt: 2 }}>Review session complete. No due items remain.</Typography>}
        {current && <Stack spacing={2} sx={{ mt: 2 }}>
          <Typography variant="subtitle2">
            Question {session.progress.currentItemNumber} · {current.exerciseType}
          </Typography>
          <Typography component="h3" variant="h6">{current.prompt}</Typography>
          {evaluation && current.answer && (
            <Typography sx={{ whiteSpace: 'pre-wrap' }}>Your answer: {current.answer}</Typography>
          )}
          {evaluation && current.followUpAnswer && (
            <Typography sx={{ whiteSpace: 'pre-wrap' }}>Your follow-up: {current.followUpAnswer}</Typography>
          )}
          {!readyToConfirm && <Box component="form" onSubmit={(event: FormEvent) => void submitAnswer(event)}>
            <Stack spacing={2}>
              {awaitingFollowUp && <Typography>{evaluation?.followUpQuestion}</Typography>}
              <TextField
                label={awaitingFollowUp ? 'Follow-up answer' : 'Your answer'}
                multiline
                minRows={3}
                disabled={busy}
                value={answer}
                onChange={(event) => setAnswer(event.target.value)}
              />
              <Box>
                <Button type="submit" variant="contained" disabled={busy || !answer.trim()}>
                  {busy ? 'Evaluating…' : awaitingFollowUp ? 'Submit follow-up' : 'Submit answer'}
                </Button>
              </Box>
            </Stack>
          </Box>}
          {evaluation && <Stack spacing={1}>
            <Alert severity="info">{evaluation.feedback}</Alert>
            {evaluation.completeness && evaluation.conceptualUnderstanding && evaluation.relevance && (
              <Typography variant="body2">
                Correctness: {evaluation.correctness} · Completeness: {evaluation.completeness}
                {' · '}Conceptual understanding: {evaluation.conceptualUnderstanding}
                {' · '}Relevance: {evaluation.relevance}
              </Typography>
            )}
            {evaluation.omissions.map((finding, index) => (
              <Typography key={`omission-${index}`}>Omission: {finding.description}</Typography>
            ))}
            {evaluation.misconceptions.map((finding, index) => (
              <Typography key={`misconception-${index}`}>Misconception: {finding.description}</Typography>
            ))}
            <Typography variant="body2">
              Grounded in: {evaluation.evidenceUsed.join(' · ')}
            </Typography>
          </Stack>}
          {readyToConfirm && evaluation && <Stack spacing={1}>
            <Typography>
              Suggested recall rating (advisory): <strong>{evaluation.suggestedRating}</strong>
            </Typography>
            <FormControl>
              <Typography component="legend">Confirm or change your recall rating</Typography>
              <RadioGroup
                row
                aria-label="Final rating"
                value={rating}
                onChange={(event) => setRating(event.target.value as ReviewRating)}
              >
                {ratings.map((option) => (
                  <FormControlLabel key={option} value={option} control={<Radio />} label={option} />
                ))}
              </RadioGroup>
            </FormControl>
            <Box>
              <Button variant="contained" disabled={busy || !rating} onClick={() => void confirmRating()}>
                {busy ? 'Saving review…' : 'Confirm rating'}
              </Button>
            </Box>
          </Stack>}
        </Stack>}
      </Box>}
      <Box>
        <Button onClick={() => void showHistory()}>Show review history</Button>
        {historyError && <Alert severity="error">{historyError}</Alert>}
        {history.length > 0 && <Stack component="ul" spacing={1}>
          {history.map((item) => (
            <Box component="li" key={item.id}>
              <Typography>{item.prompt} — {item.confirmedRating}</Typography>
              <Typography variant="body2">{item.evaluation.feedback}</Typography>
            </Box>
          ))}
        </Stack>}
        {history.length === 0 && !historyError && session && (
          <Typography>No completed reviews yet.</Typography>
        )}
      </Box>
    </Stack>
  )
}
