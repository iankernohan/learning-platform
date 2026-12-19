import { useCallback, useEffect, useRef, useState } from 'react'
import type { FormEvent, KeyboardEvent as ReactKeyboardEvent } from 'react'
import {
  Alert,
  Box,
  Button,
  Chip,
  Collapse,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  FormControl,
  LinearProgress,
  Paper,
  Radio,
  RadioGroup,
  Skeleton,
  Stack,
  TextField,
  Typography,
  useMediaQuery,
} from '@mui/material'
import { alpha, useTheme } from '@mui/material/styles'
import {
  confirmReviewRating,
  endReviewSession,
  getReviewHistory,
  readReviewDraft,
  removeReviewDraft,
  startOrResumeReview,
  submitReviewAnswer,
  writeReviewDraft,
} from './reviewSessions'
import type {
  AnswerCompleteness,
  AnswerCorrectness,
  AnswerRelevance,
  ConceptualUnderstanding,
  CurrentItemSchedule,
  ReviewHistoryItem,
  ReviewRating,
  ReviewSession,
} from './reviewSessions'
import {
  formatConfirmedScheduleMessage,
  formatIntervalShort,
  formatRelativeRecallTime,
  formatScheduleDate,
  formatScheduleDateAutoYear,
} from './fsrsScheduleFormat'
import {
  deactivateRetrievalItem,
  getRetrievalItem,
  reactivateRetrievalItem,
  updateRetrievalItem,
} from './retrievalItems'
import type { RetrievalItem } from './retrievalItems'

function formatFutureNextRecall(nextDueAt: string | null | undefined): string {
  if (!nextDueAt) return ''
  const relative = formatRelativeRecallTime(nextDueAt)
  if (!relative || relative === 'now') return ''
  return `Next recall ${relative} (${formatScheduleDateAutoYear(nextDueAt)}).`
}

function isValidReviewSession(value: unknown): value is ReviewSession {
  return Boolean(
    value &&
    typeof value === 'object' &&
    'id' in value &&
    'progress' in value &&
    (value as ReviewSession).progress !== null &&
    typeof (value as ReviewSession).progress === 'object',
  )
}

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

function formatCorrectnessLabel(value: AnswerCorrectness): string {
  switch (value) {
    case 'Correct':
      return 'Correct'
    case 'PartiallyCorrect':
      return 'Partially correct'
    case 'Incorrect':
      return 'Incorrect'
  }
}

function formatCompletenessLabel(value: AnswerCompleteness): string {
  switch (value) {
    case 'Complete':
      return 'Complete'
    case 'Partial':
      return 'Partial'
    case 'Incomplete':
      return 'Incomplete'
  }
}

function formatUnderstandingLabel(value: ConceptualUnderstanding): string {
  switch (value) {
    case 'Demonstrated':
      return 'Demonstrated'
    case 'Partial':
      return 'Partial'
    case 'NotDemonstrated':
      return 'Not demonstrated'
    case 'Misunderstood':
      return 'Misunderstood'
  }
}

function formatRelevanceLabel(value: AnswerRelevance): string {
  switch (value) {
    case 'Relevant':
      return 'Relevant'
    case 'PartiallyRelevant':
      return 'Partially relevant'
    case 'Irrelevant':
      return 'Off-topic'
  }
}

function getVerdictPresentation(correctness: AnswerCorrectness): {
  label: string
  tone: 'success' | 'warning' | 'error'
} {
  switch (correctness) {
    case 'Correct':
      return { label: 'Solid recall', tone: 'success' }
    case 'PartiallyCorrect':
      return { label: 'Partially recalled', tone: 'warning' }
    case 'Incorrect':
      return { label: 'Needs another pass', tone: 'error' }
  }
}

function getRatingChipColor(rating: ReviewRating): 'error' | 'warning' | 'primary' | 'success' {
  switch (rating) {
    case 'Again':
      return 'error'
    case 'Hard':
      return 'warning'
    case 'Good':
      return 'primary'
    case 'Easy':
      return 'success'
  }
}

function formatScheduleContext(schedule: CurrentItemSchedule | null | undefined, isNew: boolean): string {
  if (!schedule) return ''
  const parts: string[] = []
  if (schedule.lastReview) {
    parts.push(`Last reviewed ${formatScheduleDateAutoYear(schedule.lastReview)}`)
  }
  if (!isNew && schedule.due) {
    const dueMs = new Date(schedule.due).getTime()
    if (!Number.isNaN(dueMs)) {
      const overdueHours = (Date.now() - dueMs) / 3_600_000
      if (overdueHours >= 24) {
        const overdueDays = Math.floor(overdueHours / 24)
        parts.push(`Overdue by ${overdueDays}d`)
      }
    }
  }
  return parts.join(' · ')
}

function formatSessionRatingSummary(ratings: ReviewRating[]): string {
  if (ratings.length === 0) return ''
  const order: ReviewRating[] = ['Easy', 'Good', 'Hard', 'Again']
  const counts = new Map<ReviewRating, number>()
  for (const r of ratings) {
    counts.set(r, (counts.get(r) ?? 0) + 1)
  }
  return order
    .filter((r) => (counts.get(r) ?? 0) > 0)
    .map((r) => `${counts.get(r)} ${r}`)
    .join(', ')
}

function getEmptyStateMessage(
  activeRetrievalItems: number | null | undefined,
  nextDueAt: string | null | undefined,
): { lead: string; detail: string; isNoItemsYet: boolean } {
  if (nextDueAt) {
    const dueMs = new Date(nextDueAt).getTime()
    if (!Number.isNaN(dueMs) && dueMs > Date.now()) {
      const relative = formatRelativeRecallTime(nextDueAt)
      const dateLabel = formatScheduleDateAutoYear(nextDueAt)
      return {
        lead: 'No items are due for recall right now.',
        detail: `All caught up · next recall ${relative} (${dateLabel}).`,
        isNoItemsYet: false,
      }
    }
  }

  if (activeRetrievalItems === 0) {
    return {
      lead: 'No active retrieval items yet.',
      detail: 'Capture learning notes or generate questions from your saved sources to start practicing.',
      isNoItemsYet: true,
    }
  }

  return {
    lead: 'No items are due for recall right now.',
    detail: 'All caught up. Check back when your next recall is scheduled, or capture new notes.',
    isNoItemsYet: false,
  }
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
  userId = null,
  autoStart = false,
  isVisible = true,
  conceptId = null,
  conceptName = null,
  includeEarlyNew = false,
  dueCount = null,
  overdueCount = null,
  upcomingNewCount = 0,
  activeRetrievalItems = null,
  nextDueAt = null,
  onActiveSessionChange,
  onStartEarlyPractice,
  onOpenCapture,
  onOpenSources,
  onOpenProgress,
  onSessionComplete,
}: {
  token: string
  userId?: string | null
  autoStart?: boolean
  isVisible?: boolean
  conceptId?: string | null
  conceptName?: string | null
  includeEarlyNew?: boolean
  dueCount?: number | null
  overdueCount?: number | null
  upcomingNewCount?: number
  activeRetrievalItems?: number | null
  nextDueAt?: string | null
  onActiveSessionChange?: (active: boolean) => void
  onStartEarlyPractice?: () => void
  onOpenCapture?: () => void
  onOpenSources?: () => void
  onOpenProgress?: () => void
  onSessionComplete?: () => void
}) {
  const theme = useTheme()
  const isMobile = useMediaQuery(theme.breakpoints.down('md'), { noSsr: true })
  const [initialToken] = useState(token)
  const [session, setSession] = useState<ReviewSession | null>(null)
  const [fellBackToAllDue, setFellBackToAllDue] = useState(false)
  const [answer, setAnswer] = useState('')
  const [skippedFollowUpDraft, setSkippedFollowUpDraft] = useState('')
  const [rating, setRating] = useState<ReviewRating | ''>('')
  const [ratingAnnouncement, setRatingAnnouncement] = useState('')
  const [evidenceOpen, setEvidenceOpen] = useState(false)
  const [rubricDetailsOpen, setRubricDetailsOpen] = useState(false)
  const [ratingHelpOpen, setRatingHelpOpen] = useState(false)
  const [followUpSkipped, setFollowUpSkipped] = useState(false)
  const [lastConfirmedNotice, setLastConfirmedNotice] = useState('')
  const [sessionRatings, setSessionRatings] = useState<ReviewRating[]>([])
  const [history, setHistory] = useState<ReviewHistoryItem[]>([])
  const [historyOpen, setHistoryOpen] = useState(false)
  const [historyLoaded, setHistoryLoaded] = useState(false)
  const [historyLoading, setHistoryLoading] = useState(false)
  const [loading, setLoading] = useState(autoStart)
  const [noDueItems, setNoDueItems] = useState(false)
  const [busy, setBusy] = useState(false)
  const [busyAction, setBusyAction] = useState<'submit' | 'confirm' | 'end' | null>(null)
  const [sessionError, setSessionError] = useState('')
  const [composerError, setComposerError] = useState('')
  const [confirmError, setConfirmError] = useState('')
  const [historyError, setHistoryError] = useState('')
  const [endDialogOpen, setEndDialogOpen] = useState(false)
  const [itemEditorOpen, setItemEditorOpen] = useState(false)
  const [editingContext, setEditingContext] = useState<'active' | 'history'>('active')
  const [spoilersRevealed, setSpoilersRevealed] = useState(false)
  const [deactivateConfirmOpen, setDeactivateConfirmOpen] = useState(false)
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
  const onActiveSessionChangeRef = useRef(onActiveSessionChange)
  const currentSessionItemIdRef = useRef<string | null>(null)
  const composerInputRef = useRef<HTMLTextAreaElement | null>(null)
  const ratingGroupRef = useRef<HTMLDivElement | null>(null)
  const summaryHeadingRef = useRef<HTMLHeadingElement | null>(null)
  const composerErrorRef = useRef<HTMLDivElement | null>(null)
  const confirmErrorRef = useRef<HTMLDivElement | null>(null)
  const hasInteractedRef = useRef(false)
  const prevPhaseRef = useRef<string>('')

  useEffect(() => {
    onSessionCompleteRef.current = onSessionComplete
  }, [onSessionComplete])

  useEffect(() => {
    onActiveSessionChangeRef.current = onActiveSessionChange
  }, [onActiveSessionChange])

  const current = session?.currentItem ?? null
  const evaluation = current?.evaluation ?? null
  const awaitingFollowUp = Boolean(evaluation?.followUpQuestion && !followUpSkipped)
  const readyToConfirm = Boolean(evaluation && !awaitingFollowUp)
  const anyDialogOpen = isVisible && (endDialogOpen || itemEditorOpen)

  useEffect(() => {
    onActiveSessionChangeRef.current?.(Boolean(session && current))
  }, [current, session])

  useEffect(() => () => {
    onActiveSessionChangeRef.current?.(false)
  }, [])

  const applySession = useCallback((next: ReviewSession | null, resetRatings = false) => {
    const validNext = next && isValidReviewSession(next) ? next : null
    const nextSessionItemId = validNext?.currentItem?.sessionItemId ?? null
    const itemChanged = currentSessionItemIdRef.current !== nextSessionItemId
    currentSessionItemIdRef.current = nextSessionItemId

    setSession(validNext)
    if (itemChanged) {
      setEvidenceOpen(false)
      setRubricDetailsOpen(false)
      setRatingHelpOpen(false)
      setSkippedFollowUpDraft('')
      setItemEditorOpen(false)
      setEditingItem(null)
      setDeactivateConfirmOpen(false)
      setSpoilersRevealed(false)
      setItemError('')
      setItemNotice('')
    }
    if (resetRatings) {
      setSessionRatings([])
    }
    setFollowUpSkipped(false)
    setComposerError('')
    setConfirmError('')
    setRatingAnnouncement('')
    const item = validNext?.currentItem
    const needsFollowUp = Boolean(item?.evaluation?.followUpQuestion)
    if (item) {
      const savedDraft = needsFollowUp
        ? readReviewDraft(item.sessionItemId, true, userId)
        : !item.evaluation && !item.answer
          ? readReviewDraft(item.sessionItemId, false, userId)
          : ''
      setAnswer(needsFollowUp ? savedDraft : item.answer ?? savedDraft)
      setRating(needsFollowUp ? '' : item.evaluation?.suggestedRating ?? '')
    } else {
      setAnswer('')
      setRating('')
    }
    if (validNext && !validNext.currentItem) {
      onSessionCompleteRef.current?.()
    }
  }, [userId])

  const loadSession = useCallback(async (fallbackToAllDue = false) => {
    hasInteractedRef.current = true
    setLoading(true)
    setSessionError('')
    setComposerError('')
    setConfirmError('')
    setLastConfirmedNotice('')
    setNoDueItems(false)
    try {
      const requestedConceptId = fellBackToAllDue ? null : conceptId
      let usedAllDueFallback = fellBackToAllDue
      let next = await startOrResumeReview(token, requestedConceptId, includeEarlyNew)
      if (!next && fallbackToAllDue && requestedConceptId) {
        next = await startOrResumeReview(token, null, includeEarlyNew)
        usedAllDueFallback = true
      }
      setFellBackToAllDue(usedAllDueFallback)
      if (next && !isValidReviewSession(next)) {
        setNoDueItems(false)
        applySession(null, true)
        return
      }
      setNoDueItems(next === null)
      applySession(next, true)
    } catch (reason) {
      setNoDueItems(false)
      setSessionError(message(reason))
    } finally {
      setLoading(false)
    }
  }, [applySession, conceptId, fellBackToAllDue, includeEarlyNew, token])

  useEffect(() => {
    if (!autoStart) return
    let active = true
    startOrResumeReview(initialToken, conceptId, includeEarlyNew)
      .then((next) => {
        if (!active) return
        if (next && !isValidReviewSession(next)) {
          setNoDueItems(false)
          applySession(null, true)
          return
        }
        setNoDueItems(next === null)
        applySession(next, true)
      })
      .catch((reason: unknown) => {
        if (!active) return
        setNoDueItems(false)
        setSessionError(message(reason))
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => { active = false }
  }, [autoStart, applySession, conceptId, includeEarlyNew, initialToken])

  // Manage focus smoothly across review phase transitions (F3)
  useEffect(() => {
    if (!isVisible || anyDialogOpen) return
    const phase = !session
      ? 'idle'
      : !current
        ? 'summary'
        : readyToConfirm
          ? `confirm:${current.sessionItemId}`
          : `compose:${current.sessionItemId}:${awaitingFollowUp ? 'followup' : 'initial'}`

    if (prevPhaseRef.current === phase) return
    const hadPrevious = prevPhaseRef.current !== ''
    prevPhaseRef.current = phase

    if (!hadPrevious && !hasInteractedRef.current) return

    if (phase.startsWith('compose:')) {
      composerInputRef.current?.focus()
    } else if (phase.startsWith('confirm:')) {
      const checkedRadio = ratingGroupRef.current?.querySelector<HTMLInputElement>('input[type="radio"]:checked')
      if (checkedRadio) {
        checkedRadio.focus()
      } else {
        ratingGroupRef.current?.focus()
      }
    } else if (phase === 'summary') {
      summaryHeadingRef.current?.focus()
    }
  }, [anyDialogOpen, awaitingFollowUp, current, isVisible, readyToConfirm, session])

  // Scroll inline error alerts into view when submit/confirm fails (F5)
  useEffect(() => {
    if (composerError) {
      composerErrorRef.current?.scrollIntoView?.({ block: 'nearest', behavior: 'smooth' })
    }
  }, [composerError])

  useEffect(() => {
    if (confirmError) {
      confirmErrorRef.current?.scrollIntoView?.({ block: 'nearest', behavior: 'smooth' })
    }
  }, [confirmError])

  const confirmRating = useCallback(async (selectedRating = rating) => {
    if (!session || !current || !selectedRating) return
    hasInteractedRef.current = true
    setBusy(true)
    setBusyAction('confirm')
    setConfirmError('')
    try {
      const next = await confirmReviewRating(token, session.id, current.sessionItemId, selectedRating)
      removeReviewDraft(current.sessionItemId, undefined, userId)
      setSessionRatings((prev) => [...prev, selectedRating])
      setLastConfirmedNotice(
        next.lastConfirmedSchedule
          ? formatConfirmedScheduleMessage(next.lastConfirmedSchedule)
          : '',
      )
      applySession(next)
      if (historyLoaded) {
        getReviewHistory(token)
          .then((res) => setHistory(res.items))
          .catch(() => {
            // Keep existing history if silent background refresh fails
          })
      }
    } catch (reason) {
      setConfirmError(message(reason))
    } finally {
      setBusy(false)
      setBusyAction(null)
    }
  }, [applySession, current, historyLoaded, rating, session, token, userId])

  // Keyboard shortcuts for rating selection (1-4) and confirmation (Enter / Ctrl+Enter) (F3)
  useEffect(() => {
    if (!isVisible || !readyToConfirm || busy || anyDialogOpen) return

    function handleKeyDown(event: KeyboardEvent) {
      const target = event.target as HTMLElement | null
      const tag = target?.tagName ?? ''
      const isRadio = tag === 'INPUT' && (target as HTMLInputElement).type === 'radio'
      const isTextField =
        tag === 'TEXTAREA' ||
        tag === 'SELECT' ||
        (tag === 'INPUT' && !isRadio) ||
        Boolean(target?.isContentEditable)

      if ((event.metaKey || event.ctrlKey) && event.key === 'Enter') {
        if (!isTextField && rating) {
          event.preventDefault()
          void confirmRating(rating)
        }
        return
      }

      if (event.metaKey || event.ctrlKey || event.altKey) return

      if (event.key === 'Enter') {
        if (isTextField || tag === 'BUTTON' || tag === 'A') return
        if (rating) {
          event.preventDefault()
          void confirmRating(rating)
        }
        return
      }

      if (isTextField) return

      const matched = ratingOptions.find((option) => option.shortcut === event.key)
      if (matched) {
        event.preventDefault()
        setRating(matched.value)
        const preview = current?.ratingPreviews?.[matched.value]
        const interval = preview ? formatIntervalShort(preview.intervalDays, preview.intervalHours) : ''
        setRatingAnnouncement(
          interval
            ? `Selected ${matched.value}. Next recall in ${interval}.`
            : `Selected ${matched.value}.`,
        )
      }
    }

    window.addEventListener('keydown', handleKeyDown)
    return () => window.removeEventListener('keydown', handleKeyDown)
  }, [anyDialogOpen, busy, confirmRating, current, isVisible, rating, readyToConfirm])

  function handleAnswerChange(nextValue: string) {
    setAnswer(nextValue)
    if (composerError) setComposerError('')
    if (current) {
      writeReviewDraft(current.sessionItemId, awaitingFollowUp, nextValue, userId)
    }
  }

  async function sendAnswer(submittedAnswer: string) {
    if (!session || !current || !submittedAnswer.trim()) {
      setComposerError('Enter an answer before submitting.')
      return
    }
    hasInteractedRef.current = true
    setBusy(true)
    setBusyAction('submit')
    setComposerError('')
    setLastConfirmedNotice('')
    try {
      const next = await submitReviewAnswer(
        token,
        session.id,
        current.sessionItemId,
        submittedAnswer,
        awaitingFollowUp,
      )
      removeReviewDraft(current.sessionItemId, awaitingFollowUp, userId)
      applySession(next)
    } catch (reason) {
      setComposerError(message(reason))
    } finally {
      setBusy(false)
      setBusyAction(null)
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

  async function handleConfirmEndSession() {
    if (!session) return
    hasInteractedRef.current = true
    setEndDialogOpen(false)
    setBusy(true)
    setBusyAction('end')
    setSessionError('')
    setLastConfirmedNotice('')
    try {
      if (current) {
        removeReviewDraft(current.sessionItemId, undefined, userId)
      }
      applySession(await endReviewSession(token, session.id))
    } catch (reason) {
      setSessionError(message(reason))
    } finally {
      setBusy(false)
      setBusyAction(null)
    }
  }

  async function loadHistory() {
    setHistoryOpen(true)
    setHistoryError('')
    setHistoryLoading(true)
    try {
      setHistory((await getReviewHistory(token)).items)
      setHistoryLoaded(true)
    } catch (reason) {
      setHistoryError(message(reason))
    } finally {
      setHistoryLoading(false)
    }
  }

  async function toggleHistory() {
    if (historyOpen) {
      setHistoryOpen(false)
      return
    }
    await loadHistory()
  }

  async function openItemEditor(retrievalItemId: string, context: 'active' | 'history') {
    setEditingContext(context)
    setSpoilersRevealed(context === 'history' || Boolean(evaluation))
    setDeactivateConfirmOpen(false)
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

  function closeItemEditor() {
    setItemEditorOpen(false)
    setDeactivateConfirmOpen(false)
  }

  async function saveItemEdit() {
    if (!editingItem) return
    setItemBusy(true)
    setItemError('')
    setItemNotice('')
    try {
      await updateRetrievalItem(token, editingItem.id, itemDraft)
      setEditingItem((prev) => (prev ? { ...prev, ...itemDraft } : prev))
      setSession((prev) => {
        if (!prev?.currentItem || prev.currentItem.retrievalItemId !== editingItem.id) return prev
        return {
          ...prev,
          currentItem: {
            ...prev.currentItem,
            prompt: itemDraft.prompt,
            exerciseType: itemDraft.exerciseType,
          },
        }
      })
      setHistory((prev) =>
        prev.map((entry) =>
          entry.retrievalItemId === editingItem.id
            ? { ...entry, prompt: itemDraft.prompt, exerciseType: itemDraft.exerciseType }
            : entry,
        ),
      )
      setItemNotice('Question updated.')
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
    setDeactivateConfirmOpen(false)
    try {
      if (editingItem.isActive) {
        await deactivateRetrievalItem(token, editingItem.id)
        setEditingItem((prev) => (prev ? { ...prev, isActive: false } : prev))
        setItemNotice('Question deactivated. Future recalls are paused and review history is preserved.')
      } else {
        await reactivateRetrievalItem(token, editingItem.id)
        setEditingItem((prev) => (prev ? { ...prev, isActive: true } : prev))
        setItemNotice('Question reactivated.')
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

  const selectedPreview = rating && current?.ratingPreviews ? current.ratingPreviews[rating] : null
  const selectedIntervalLabel = selectedPreview
    ? formatIntervalShort(selectedPreview.intervalDays, selectedPreview.intervalHours)
    : ''
  const confirmButtonLabel = busy && busyAction === 'confirm'
    ? 'Saving review…'
    : rating
      ? selectedIntervalLabel
        ? `Confirm ${rating} · next in ${selectedIntervalLabel}`
        : `Confirm ${rating}`
      : 'Confirm rating'

  const activeConceptId = fellBackToAllDue ? null : conceptId
  const scopeLabel = includeEarlyNew
    ? 'Early practice'
    : activeConceptId
      ? conceptName
        ? `Topic: ${conceptName}`
        : 'Topic focus'
      : null

  const scheduleContext = current ? formatScheduleContext(current.schedule, current.isNew) : ''
  const hasUnsavedDraft = Boolean(!readyToConfirm && answer.trim())
  const showHistoryControl = !(session && current)

  return (
    <Stack spacing={2.5}>
      <Stack spacing={1.25}>
        <Stack direction="row" sx={{ alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap', gap: 1 }}>
          <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
            <Typography component="h2" variant="h5">Recall review</Typography>
            {scopeLabel && (
              <Chip size="small" variant="outlined" label={scopeLabel} />
            )}
          </Stack>
          {session && current && (
            <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
              <Chip
                role="status"
                size="small"
                variant="outlined"
                label={`${session.progress.completedItems} of ${session.progress.totalItems} items complete`}
                sx={{ fontVariantNumeric: 'tabular-nums' }}
              />
              <Button
                size="small"
                variant="outlined"
                color="secondary"
                disabled={busy}
                onClick={() => setEndDialogOpen(true)}
                sx={{ minHeight: 44 }}
              >
                End session
              </Button>
            </Stack>
          )}
        </Stack>
        {session && current && session.progress.totalItems > 0 && (
          <LinearProgress
            variant="determinate"
            value={progressPercent}
            aria-label="Session progress"
            sx={{
              height: 6,
              borderRadius: 3,
              bgcolor: (t) => alpha(t.palette.text.primary, t.palette.mode === 'dark' ? 0.12 : 0.08),
            }}
          />
        )}
      </Stack>

      {sessionError && (
        <Alert
          severity="error"
          action={
            !session ? (
              <Button
                color="inherit"
                size="small"
                disabled={loading}
                onClick={() => void loadSession()}
                sx={{ minHeight: 44 }}
              >
                Retry
              </Button>
            ) : undefined
          }
        >
          {sessionError}
        </Alert>
      )}
      {lastConfirmedNotice && (
        <Alert severity="success" role="status">
          {lastConfirmedNotice}
        </Alert>
      )}

      {/* Calm initial loading state (F16) */}
      {!session && loading && (
        <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
          <Stack spacing={1.5} aria-live="polite" aria-busy="true">
            <Typography variant="body2" color="text.secondary">
              Loading your recall session…
            </Typography>
            <Skeleton variant="text" width="35%" height={24} />
            <Skeleton variant="text" width="85%" height={30} />
            <Skeleton variant="rounded" height={96} sx={{ borderRadius: 2 }} />
          </Stack>
        </Paper>
      )}

      {/* Pre-session / Caught-up landing state (F10, F21) */}
      {!session && !loading && (() => {
        const hasDueItems = dueCount !== null && dueCount > 0
        const isKnownCaughtUp = !sessionError && !hasDueItems && (noDueItems || dueCount === 0)
        const emptyState = isKnownCaughtUp
          ? getEmptyStateMessage(activeRetrievalItems, nextDueAt)
          : null

        return (
          <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
            <Stack spacing={2} sx={{ alignItems: 'flex-start' }}>
              {hasDueItems ? (
                <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                  <Typography variant="body1" sx={{ fontWeight: 600 }}>
                    {dueCount} {dueCount === 1 ? 'item' : 'items'} ready for recall
                  </Typography>
                  {overdueCount !== null && overdueCount > 0 && (
                    <Chip size="small" color="warning" variant="outlined" label={`${overdueCount} overdue`} />
                  )}
                </Stack>
              ) : (
                <Typography variant="body1">
                  Practice due concepts through active recall, grounded feedback, and spaced repetition.
                </Typography>
              )}

              {emptyState && (
                <Alert severity="info" role="status" sx={{ width: '100%' }}>
                  <Typography variant="body2" sx={{ fontWeight: 600 }}>
                    {emptyState.lead}
                  </Typography>
                  <Typography variant="body2" color="text.secondary" sx={{ mt: 0.25 }}>
                    {emptyState.detail}
                  </Typography>
                </Alert>
              )}

              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25} useFlexGap sx={{ width: { xs: '100%', sm: 'auto' }, flexWrap: 'wrap' }}>
                {emptyState?.isNoItemsYet && onOpenCapture && (
                  <Button
                    variant="contained"
                    onClick={onOpenCapture}
                    sx={{ minHeight: 44 }}
                  >
                    Go to Capture
                  </Button>
                )}
                {emptyState?.isNoItemsYet && onOpenSources && (
                  <Button
                    variant="outlined"
                    onClick={onOpenSources}
                    sx={{ minHeight: 44 }}
                  >
                    Open Sources
                  </Button>
                )}
                {emptyState && !emptyState.isNoItemsYet && upcomingNewCount > 0 && onStartEarlyPractice && (
                  <Button
                    variant="contained"
                    onClick={onStartEarlyPractice}
                    sx={{ minHeight: 44 }}
                  >
                    Practice new items ({upcomingNewCount})
                  </Button>
                )}
                <Button
                  variant={emptyState ? 'outlined' : 'contained'}
                  onClick={() => void loadSession()}
                  disabled={loading}
                  sx={{ minHeight: 44 }}
                >
                  Start or resume review
                </Button>
              </Stack>
            </Stack>
          </Paper>
        )
      })()}

      {/* Session complete / ended summary card (F13, F17, F24) */}
      {session && !current && (() => {
        const remainingDue = session.remainingDueCount ?? 0
        const endedEarly = session.progress.completedItems < session.progress.totalItems
        const ratingSummary = sessionRatings.length === session.progress.completedItems
          ? formatSessionRatingSummary(sessionRatings)
          : ''
        const nextRecallLine = formatFutureNextRecall(nextDueAt)

        return (
          <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
            <Stack spacing={1.75} sx={{ alignItems: 'flex-start' }}>
              <Typography
                ref={summaryHeadingRef}
                tabIndex={-1}
                component="h3"
                variant="h6"
                sx={{ '&:focus': { outline: 'none' } }}
              >
                {endedEarly ? 'Session ended' : 'Session complete'}
              </Typography>
              <Typography variant="body1" color="text.secondary">
                {remainingDue > 0
                  ? `${remainingDue} due ${remainingDue === 1 ? 'item remains' : 'items remain'} for recall.`
                  : 'All caught up. No due items remain.'}
              </Typography>
              <Typography variant="body2" color="text.secondary">
                {endedEarly
                  ? `Completed ${session.progress.completedItems} of ${session.progress.totalItems} ${session.progress.totalItems === 1 ? 'item' : 'items'} in this session${ratingSummary ? ` · ${ratingSummary}` : ''}.`
                  : `Completed ${session.progress.completedItems} ${session.progress.completedItems === 1 ? 'item' : 'items'} in this session${ratingSummary ? ` · ${ratingSummary}` : ''}.`}
              </Typography>
              {remainingDue === 0 && nextRecallLine && (
                <Typography variant="body2" sx={{ fontWeight: 500, color: 'text.primary' }}>
                  {nextRecallLine}
                </Typography>
              )}
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25} useFlexGap sx={{ width: { xs: '100%', sm: 'auto' }, pt: 0.5, flexWrap: 'wrap' }}>
                {remainingDue > 0 && (
                  <Button
                    variant="contained"
                    onClick={() => void loadSession(true)}
                    disabled={loading}
                    sx={{ minHeight: 44 }}
                  >
                    {loading
                      ? 'Loading review…'
                      : activeConceptId
                        ? 'Continue with all due items'
                        : 'Continue reviewing'}
                  </Button>
                )}
                {onOpenCapture && (
                  <Button variant="outlined" onClick={onOpenCapture} sx={{ minHeight: 44 }}>
                    Capture notes
                  </Button>
                )}
                {onOpenProgress && (
                  <Button variant="outlined" color="secondary" onClick={onOpenProgress} sx={{ minHeight: 44 }}>
                    View progress
                  </Button>
                )}
              </Stack>
            </Stack>
          </Paper>
        )
      })()}

      {/* Active recall item */}
      {session && current && (
        <Stack spacing={2}>
          {/* Tutor question card (F11, F15, F17, F23) */}
          <Paper variant="outlined" sx={{ p: { xs: 2, sm: 2.5 }, borderRadius: 3, bgcolor: 'background.paper' }}>
            <Stack spacing={1.25}>
              <Stack direction="row" spacing={1} sx={{ alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap', gap: 1 }}>
                <Stack spacing={0.25}>
                  <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                    <Typography component="p" variant="subtitle2" color="text.secondary">
                      Question {session.progress.currentItemNumber} · {current.exerciseType}
                    </Typography>
                    {current.isNew && <Chip size="small" label="New" color="primary" variant="outlined" />}
                  </Stack>
                  {scheduleContext && (
                    <Typography variant="caption" color="text.secondary">
                      {scheduleContext}
                    </Typography>
                  )}
                </Stack>
                <Button
                  size="small"
                  variant="text"
                  disabled={busy || itemLoading}
                  onClick={() => void openItemEditor(current.retrievalItemId, 'active')}
                  sx={{ minHeight: 44, flexShrink: 0 }}
                >
                  Edit item
                </Button>
              </Stack>
              <Typography component="h3" variant="h6" sx={{ lineHeight: 1.45, overflowWrap: 'anywhere' }}>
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
                  p: { xs: 1.75, sm: 2 },
                  borderRadius: 3,
                  maxWidth: { xs: '94%', sm: '85%' },
                  bgcolor: (t) =>
                    t.palette.mode === 'dark'
                      ? alpha(t.palette.common.white, 0.05)
                      : alpha(t.palette.text.primary, 0.04),
                  borderColor: 'divider',
                }}
              >
                <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5, fontWeight: 600 }}>
                  Your answer
                </Typography>
                <Typography variant="body1" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
                  {current.answer}
                </Typography>
              </Paper>
            </Box>
          )}

          {/* Completed follow-up turns rendered chronologically BEFORE the latest evaluation (F1) */}
          {evaluation && current.followUpTurns && current.followUpTurns.length > 0 ? (
            current.followUpTurns.map((turn, index) => (
              <Stack key={`follow-up-turn-${index}`} spacing={1.5}>
                {turn.question && (
                  <Paper variant="outlined" sx={{ p: { xs: 2, sm: 2.5 }, borderRadius: 3, bgcolor: 'background.paper' }}>
                    <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5, fontWeight: 600 }}>
                      Follow-up question {current.followUpTurns!.length > 1 || evaluation.followUpQuestion ? index + 1 : ''}
                    </Typography>
                    <Typography variant="body1" sx={{ overflowWrap: 'anywhere' }}>{turn.question}</Typography>
                  </Paper>
                )}
                <Box sx={{ display: 'flex', justifyContent: 'flex-end' }}>
                  <Paper
                    variant="outlined"
                    sx={{
                      p: { xs: 1.75, sm: 2 },
                      borderRadius: 3,
                      maxWidth: { xs: '94%', sm: '85%' },
                      bgcolor: (t) =>
                        t.palette.mode === 'dark'
                          ? alpha(t.palette.common.white, 0.05)
                          : alpha(t.palette.text.primary, 0.04),
                      borderColor: 'divider',
                    }}
                  >
                    <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5, fontWeight: 600 }}>
                      Your follow-up
                    </Typography>
                    <Typography variant="body1" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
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
                    p: { xs: 1.75, sm: 2 },
                    borderRadius: 3,
                    maxWidth: { xs: '94%', sm: '85%' },
                    bgcolor: (t) =>
                      t.palette.mode === 'dark'
                        ? alpha(t.palette.common.white, 0.05)
                        : alpha(t.palette.text.primary, 0.04),
                    borderColor: 'divider',
                  }}
                >
                  <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5, fontWeight: 600 }}>
                    Your follow-up
                  </Typography>
                  <Typography variant="body1" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
                    {current.followUpAnswer}
                  </Typography>
                </Paper>
              </Box>
            )
          )}

          {/* Latest tutor grounded evaluation card (F1, F7, F8, F11, F25) */}
          {evaluation && (() => {
            const verdict = getVerdictPresentation(evaluation.correctness)
            const hasRubricDetails = Boolean(
              evaluation.completeness && evaluation.conceptualUnderstanding && evaluation.relevance,
            )

            return (
              <Paper variant="outlined" sx={{ p: { xs: 2, sm: 2.5 }, borderRadius: 3, bgcolor: 'background.paper' }}>
                <Stack spacing={1.5}>
                  <Box
                    sx={{
                      p: 1.5,
                      borderRadius: 2,
                      border: 1,
                      borderColor: (t) => alpha(t.palette[verdict.tone].main, t.palette.mode === 'dark' ? 0.35 : 0.25),
                      bgcolor: (t) => alpha(t.palette[verdict.tone].main, t.palette.mode === 'dark' ? 0.12 : 0.06),
                    }}
                  >
                    <Stack spacing={0.75}>
                      <Box>
                        <Chip
                          size="small"
                          color={verdict.tone}
                          variant="outlined"
                          label={verdict.label}
                          sx={{ fontWeight: 600 }}
                        />
                      </Box>
                      <Typography variant="body1" sx={{ overflowWrap: 'anywhere' }}>
                        {evaluation.feedback}
                      </Typography>
                    </Stack>
                  </Box>

                  {evaluation.omissions.length > 0 && (
                    <Stack spacing={1}>
                      {evaluation.omissions.map((finding, index) => (
                        <Box
                          key={`omission-${index}`}
                          sx={{
                            p: 1.25,
                            borderRadius: 2,
                            border: 1,
                            borderColor: (t) => alpha(t.palette.warning.main, t.palette.mode === 'dark' ? 0.35 : 0.28),
                            bgcolor: (t) => alpha(t.palette.warning.main, t.palette.mode === 'dark' ? 0.08 : 0.05),
                          }}
                        >
                          <Typography variant="body2" sx={{ overflowWrap: 'anywhere' }}>
                            <strong>Missing detail:</strong> {finding.description}
                          </Typography>
                          {finding.evidence && (
                            <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.5, overflowWrap: 'anywhere' }}>
                              From your notes: “{finding.evidence}”
                            </Typography>
                          )}
                        </Box>
                      ))}
                    </Stack>
                  )}

                  {evaluation.misconceptions.length > 0 && (
                    <Stack spacing={1}>
                      {evaluation.misconceptions.map((finding, index) => (
                        <Box
                          key={`misconception-${index}`}
                          sx={{
                            p: 1.25,
                            borderRadius: 2,
                            border: 1,
                            borderColor: (t) => alpha(t.palette.error.main, t.palette.mode === 'dark' ? 0.35 : 0.28),
                            bgcolor: (t) => alpha(t.palette.error.main, t.palette.mode === 'dark' ? 0.08 : 0.05),
                          }}
                        >
                          {finding.learnerAnswerQuote && (
                            <Typography variant="body2" color="text.secondary" sx={{ mb: 0.25, overflowWrap: 'anywhere' }}>
                              You wrote: “{finding.learnerAnswerQuote}”.
                            </Typography>
                          )}
                          <Typography variant="body2" sx={{ overflowWrap: 'anywhere' }}>
                            <strong>From your notes:</strong> {finding.description}
                          </Typography>
                          {finding.evidence && (
                            <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.5, overflowWrap: 'anywhere' }}>
                              Source excerpt: “{finding.evidence}”
                            </Typography>
                          )}
                        </Box>
                      ))}
                    </Stack>
                  )}

                  {(hasRubricDetails || evaluation.evidenceUsed.length > 0) && (
                    <Stack spacing={1}>
                      <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
                        {evaluation.evidenceUsed.length > 0 && (
                          <Button
                            size="small"
                            variant="text"
                            aria-expanded={evidenceOpen}
                            onClick={() => setEvidenceOpen((open) => !open)}
                            sx={{ px: 1, minHeight: 44 }}
                          >
                            {evidenceOpen
                              ? 'Hide source evidence'
                              : `Source evidence (${evaluation.evidenceUsed.length})`}
                          </Button>
                        )}
                        {hasRubricDetails && (
                          <Button
                            size="small"
                            variant="text"
                            color="secondary"
                            aria-expanded={rubricDetailsOpen}
                            onClick={() => setRubricDetailsOpen((open) => !open)}
                            sx={{ px: 1, minHeight: 44 }}
                          >
                            {rubricDetailsOpen ? 'Hide evaluation details' : 'Evaluation details'}
                          </Button>
                        )}
                      </Stack>

                      {hasRubricDetails && (
                        <Collapse in={rubricDetailsOpen}>
                          <Stack direction="row" spacing={0.75} useFlexGap sx={{ flexWrap: 'wrap', pt: 0.5 }}>
                            <Chip
                              size="small"
                              variant="outlined"
                              label={`Correctness: ${formatCorrectnessLabel(evaluation.correctness)}`}
                            />
                            <Chip
                              size="small"
                              variant="outlined"
                              label={`Completeness: ${formatCompletenessLabel(evaluation.completeness!)}`}
                            />
                            <Chip
                              size="small"
                              variant="outlined"
                              label={`Conceptual understanding: ${formatUnderstandingLabel(evaluation.conceptualUnderstanding!)}`}
                            />
                            <Chip
                              size="small"
                              variant="outlined"
                              label={`Relevance: ${formatRelevanceLabel(evaluation.relevance!)}`}
                            />
                          </Stack>
                        </Collapse>
                      )}

                      {evaluation.evidenceUsed.length > 0 && (
                        <Collapse in={evidenceOpen}>
                          <Stack
                            spacing={0.75}
                            sx={{
                              p: 1.5,
                              borderRadius: 2,
                              bgcolor: 'background.default',
                              border: 1,
                              borderColor: 'divider',
                            }}
                          >
                            <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 600 }}>
                              From your saved notes
                            </Typography>
                            {evaluation.evidenceUsed.map((excerpt, index) => (
                              <Typography key={`evidence-${index}`} variant="body2" color="text.secondary" sx={{ overflowWrap: 'anywhere' }}>
                                “{excerpt}”
                              </Typography>
                            ))}
                          </Stack>
                        </Collapse>
                      )}
                    </Stack>
                  )}
                </Stack>
              </Paper>
            )
          })()}

          {/* Current optional conversational follow-up question (F20) */}
          {evaluation?.followUpQuestion && !followUpSkipped && (
            <Paper variant="outlined" sx={{ p: { xs: 2, sm: 2.5 }, borderRadius: 3, bgcolor: 'background.paper' }}>
              <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5, fontWeight: 600 }}>
                Optional follow-up · turn {(current.followUpTurns?.length ?? 0) + 1} of 2
              </Typography>
              <Typography variant="body1" sx={{ overflowWrap: 'anywhere' }}>{evaluation.followUpQuestion}</Typography>
              <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.75 }}>
                Clarify your answer, or skip straight to rating with no penalty.
              </Typography>
            </Paper>
          )}

          {/* Answer / follow-up composer (F3, F5, F9, F16, F19) */}
          {!readyToConfirm && (
            <Paper variant="outlined" sx={{ p: { xs: 2, sm: 2.5 }, borderRadius: 3, bgcolor: 'background.paper' }}>
              <Box component="form" onSubmit={(event: FormEvent) => void submitAnswer(event)}>
                <Stack spacing={1.5}>
                  <TextField
                    inputRef={composerInputRef}
                    label={awaitingFollowUp ? 'Follow-up answer' : 'Your answer'}
                    multiline
                    minRows={3}
                    fullWidth
                    disabled={busy}
                    value={answer}
                    onChange={(event) => handleAnswerChange(event.target.value)}
                    onKeyDown={handleComposerKeyDown}
                  />
                  {busy && busyAction === 'submit' && (
                    <Stack spacing={0.75} role="status" aria-live="polite">
                      <LinearProgress sx={{ height: 4, borderRadius: 2 }} />
                      <Typography variant="caption" color="text.secondary">
                        Evaluating your answer against your notes…
                      </Typography>
                    </Stack>
                  )}
                  {composerError && (
                    <Box ref={composerErrorRef}>
                      <Alert
                        severity="error"
                        action={
                          answer.trim() ? (
                            <Button
                              color="inherit"
                              size="small"
                              disabled={busy}
                              onClick={() => void sendAnswer(answer)}
                              sx={{ minHeight: 44 }}
                            >
                              Retry
                            </Button>
                          ) : undefined
                        }
                      >
                        {composerError}
                      </Alert>
                    </Box>
                  )}
                  <Stack
                    direction={{ xs: 'column-reverse', sm: 'row' }}
                    spacing={1.25}
                    sx={{
                      alignItems: { xs: 'stretch', sm: 'center' },
                      justifyContent: isMobile ? 'flex-end' : 'space-between',
                    }}
                  >
                    {!isMobile && (
                      <Typography variant="caption" color="text.secondary">
                        Press Ctrl+Enter or Cmd+Enter to submit
                      </Typography>
                    )}
                    <Stack direction={{ xs: 'column-reverse', sm: 'row' }} spacing={1}>
                      {awaitingFollowUp && (
                        <Button
                          type="button"
                          variant="text"
                          disabled={busy}
                          sx={{ minHeight: 44 }}
                          onClick={() => {
                            setSkippedFollowUpDraft(answer)
                            setFollowUpSkipped(true)
                            setComposerError('')
                            setRating(evaluation?.suggestedRating ?? '')
                          }}
                        >
                          Skip follow-up
                        </Button>
                      )}
                      <Button
                        type="submit"
                        variant="contained"
                        disabled={busy || !answer.trim()}
                        sx={{ minHeight: 44 }}
                      >
                        {busy && busyAction === 'submit'
                          ? 'Evaluating…'
                          : awaitingFollowUp
                            ? 'Submit follow-up'
                            : 'Submit answer'}
                      </Button>
                    </Stack>
                  </Stack>
                </Stack>
              </Box>
            </Paper>
          )}

          {/* FSRS recall rating confirmation (F2, F3, F5, F11, F12, F18, F19, F22, F24, F26) */}
          {readyToConfirm && evaluation && (
            <Paper variant="outlined" sx={{ p: { xs: 2, sm: 2.5 }, borderRadius: 3, bgcolor: 'background.paper' }}>
              <Box
                component="form"
                onSubmit={(event: FormEvent) => {
                  event.preventDefault()
                  void confirmRating()
                }}
              >
                <Stack spacing={2}>
                  <FormControl component="fieldset">
                    <Stack
                      direction="row"
                      spacing={1}
                      sx={{ alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap', mb: 1 }}
                    >
                      <Typography component="legend" variant="subtitle2">
                        Confirm or change your recall rating{!isMobile && ' (keys 1–4, Enter to confirm)'}
                      </Typography>
                      <Button
                        type="button"
                        size="small"
                        variant="text"
                        color="secondary"
                        aria-expanded={ratingHelpOpen}
                        onClick={() => setRatingHelpOpen((open) => !open)}
                        sx={{ minHeight: 44, px: 1 }}
                      >
                        {ratingHelpOpen ? 'Hide rating guide' : 'How ratings work'}
                      </Button>
                    </Stack>
                    <Collapse in={ratingHelpOpen}>
                      <Box
                        sx={{
                          mb: 1.5,
                          p: 1.25,
                          borderRadius: 2,
                          bgcolor: 'background.default',
                          border: 1,
                          borderColor: 'divider',
                        }}
                      >
                        <Typography variant="body2" color="text.secondary">
                          Your rating tells FSRS how easily you recalled this concept—it calibrates your next review date, not a permanent grade. Choose <strong>Again</strong> if you missed it, <strong>Hard</strong> for heavy effort, <strong>Good</strong> for solid recall, or <strong>Easy</strong> if it came effortlessly.
                        </Typography>
                      </Box>
                    </Collapse>
                    <RadioGroup
                      ref={ratingGroupRef}
                      tabIndex={-1}
                      aria-label="Final rating"
                      value={rating}
                      onChange={(event) => setRating(event.target.value as ReviewRating)}
                      sx={{
                        display: 'grid',
                        gridTemplateColumns: { xs: '1fr 1fr', sm: 'repeat(4, 1fr)' },
                        gap: 1.25,
                        '&:focus': { outline: 'none' },
                      }}
                    >
                      {ratingOptions.map((option) => {
                        const selected = rating === option.value
                        const isSuggested = evaluation.suggestedRating === option.value
                        const preview = current.ratingPreviews?.[option.value]
                        const intervalLabel = preview
                          ? formatIntervalShort(preview.intervalDays, preview.intervalHours)
                          : ''
                        const intervalId = `rating-interval-${option.value}`
                        const descId = `rating-desc-${option.value}`
                        const suggestedId = `rating-suggested-${option.value}`
                        const describedBy = [
                          intervalLabel ? intervalId : '',
                          descId,
                          isSuggested ? suggestedId : '',
                        ]
                          .filter(Boolean)
                          .join(' ')

                        return (
                          <Box
                            key={option.value}
                            component="label"
                            sx={{
                              p: { xs: 1.25, sm: 1.5 },
                              minHeight: 44,
                              borderRadius: 2,
                              border: 1,
                              display: 'flex',
                              flexDirection: 'column',
                              justifyContent: 'space-between',
                              gap: 0.75,
                              cursor: busy ? 'default' : 'pointer',
                              borderColor: selected ? 'primary.main' : 'divider',
                              boxShadow: selected
                                ? (t) => `0 0 0 1px ${t.palette.primary.main}`
                                : 'none',
                              bgcolor: selected
                                ? (t) =>
                                    alpha(
                                      t.palette.primary.main,
                                      t.palette.mode === 'dark' ? 0.16 : 0.08,
                                    )
                                : (t) =>
                                    t.palette.mode === 'dark'
                                      ? alpha(t.palette.common.white, 0.02)
                                      : alpha(t.palette.text.primary, 0.015),
                              transition: 'border-color 150ms ease-out, background-color 150ms ease-out',
                              '&:hover': busy
                                ? undefined
                                : {
                                    borderColor: selected
                                      ? 'primary.main'
                                      : (t) => alpha(t.palette.text.primary, 0.35),
                                  },
                              '&:has(:focus-visible)': {
                                outline: (t) => `2px solid ${t.palette.primary.main}`,
                                outlineOffset: 2,
                              },
                            }}
                          >
                            <Stack spacing={0.5}>
                              <Stack direction="row" spacing={0.5} sx={{ alignItems: 'center', justifyContent: 'space-between' }}>
                                <Stack direction="row" spacing={0.5} sx={{ alignItems: 'center', minWidth: 0 }}>
                                  <Radio
                                    size="small"
                                    value={option.value}
                                    disabled={busy}
                                    sx={{ p: 0.25, flexShrink: 0 }}
                                    slotProps={{
                                      input: {
                                        'aria-label': option.value,
                                        'aria-describedby': describedBy,
                                      },
                                    }}
                                  />
                                  <Typography component="span" sx={{ fontWeight: 600, fontSize: '0.875rem' }}>
                                    {option.value}
                                  </Typography>
                                </Stack>
                                {!isMobile && (
                                  <Chip
                                    aria-hidden="true"
                                    size="small"
                                    label={option.shortcut}
                                    variant="outlined"
                                    sx={{ height: 22, fontSize: '0.72rem' }}
                                  />
                                )}
                              </Stack>
                              {intervalLabel && (
                                <Typography
                                  id={intervalId}
                                  variant="caption"
                                  sx={{
                                    fontWeight: 600,
                                    fontVariantNumeric: 'tabular-nums',
                                    color: selected ? 'primary.main' : 'text.primary',
                                  }}
                                >
                                  Next recall: {intervalLabel}
                                </Typography>
                              )}
                              <Typography
                                id={descId}
                                variant="caption"
                                sx={{
                                  lineHeight: 1.35,
                                  color: selected
                                    ? (t) => alpha(t.palette.text.primary, 0.88)
                                    : 'text.secondary',
                                }}
                              >
                                {option.description}
                              </Typography>
                            </Stack>
                            {isSuggested && (
                              <Box>
                                <Chip
                                  id={suggestedId}
                                  size="small"
                                  label="Suggested"
                                  color="primary"
                                  variant={selected ? 'filled' : 'outlined'}
                                  sx={{ height: 22, fontSize: '0.72rem' }}
                                />
                              </Box>
                            )}
                          </Box>
                        )
                      })}
                    </RadioGroup>
                  </FormControl>

                  <Box
                    role="status"
                    aria-live="polite"
                    sx={{
                      position: 'absolute',
                      width: 1,
                      height: 1,
                      overflow: 'hidden',
                      clip: 'rect(0 0 0 0)',
                      whiteSpace: 'nowrap',
                    }}
                  >
                    {ratingAnnouncement}
                  </Box>

                  {confirmError && (
                    <Box ref={confirmErrorRef}>
                      <Alert
                        severity="error"
                        action={
                          rating ? (
                            <Button
                              color="inherit"
                              size="small"
                              disabled={busy}
                              onClick={() => void confirmRating(rating)}
                              sx={{ minHeight: 44 }}
                            >
                              Retry
                            </Button>
                          ) : undefined
                        }
                      >
                        {confirmError}
                      </Alert>
                    </Box>
                  )}

                  <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25} useFlexGap sx={{ alignItems: { xs: 'stretch', sm: 'center' }, flexWrap: 'wrap' }}>
                    <Button
                      type="submit"
                      variant="contained"
                      disabled={busy || !rating}
                      sx={{ minHeight: 44 }}
                    >
                      {confirmButtonLabel}
                    </Button>
                    {followUpSkipped && evaluation.followUpQuestion && (
                      <Button
                        type="button"
                        variant="text"
                        color="secondary"
                        disabled={busy}
                        sx={{ minHeight: 44 }}
                        onClick={() => {
                          setFollowUpSkipped(false)
                          setConfirmError('')
                          setAnswer(skippedFollowUpDraft)
                        }}
                      >
                        Answer follow-up instead
                      </Button>
                    )}
                  </Stack>
                </Stack>
              </Box>
            </Paper>
          )}
        </Stack>
      )}

      {/* Collapsible review history (hidden during active recall to preserve single focus — F14, F23) */}
      {showHistoryControl && (
        <Box>
          <Button
            size="small"
            variant="outlined"
            aria-expanded={historyOpen}
            disabled={historyLoading}
            onClick={() => void toggleHistory()}
            sx={{ minHeight: 44 }}
          >
            {historyLoading
              ? 'Loading review history…'
              : historyOpen
                ? 'Hide review history'
                : 'Show review history'}
          </Button>
          {historyError && (
            <Alert
              severity="error"
              sx={{ mt: 1.5 }}
              action={
                <Button
                  color="inherit"
                  size="small"
                  disabled={historyLoading}
                  onClick={() => void loadHistory()}
                  sx={{ minHeight: 44 }}
                >
                  Retry
                </Button>
              }
            >
              {historyError}
            </Alert>
          )}
          <Collapse in={historyOpen}>
            {historyLoading && history.length === 0 && (
              <Stack spacing={1} sx={{ mt: 1.5 }} role="status">
                <Skeleton variant="rounded" height={72} sx={{ borderRadius: 2 }} />
                <Skeleton variant="rounded" height={72} sx={{ borderRadius: 2 }} />
              </Stack>
            )}
            {history.length > 0 && (
              <Stack component="ul" spacing={1.25} sx={{ mt: 1.5, p: 0, listStyle: 'none' }}>
                {history.map((item) => (
                  <Paper component="li" variant="outlined" key={item.id} sx={{ p: { xs: 1.5, sm: 2 }, borderRadius: 2 }}>
                    <Stack spacing={0.75}>
                      <Stack direction="row" spacing={1} sx={{ alignItems: 'flex-start', justifyContent: 'space-between', flexWrap: 'wrap', gap: 1 }}>
                        <Stack spacing={0.5} sx={{ flex: 1, minWidth: 180 }}>
                          <Typography variant="body2" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>
                            {item.prompt}
                          </Typography>
                          <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                            <Chip
                              size="small"
                              variant="outlined"
                              color={getRatingChipColor(item.confirmedRating)}
                              label={item.confirmedRating}
                            />
                            {item.reviewedAt && (
                              <Typography variant="caption" color="text.secondary">
                                Reviewed {formatScheduleDateAutoYear(item.reviewedAt)}
                              </Typography>
                            )}
                          </Stack>
                        </Stack>
                        <Button
                          size="small"
                          variant="text"
                          onClick={() => void openItemEditor(item.retrievalItemId, 'history')}
                          sx={{ minHeight: 44, flexShrink: 0 }}
                        >
                          Edit item
                        </Button>
                      </Stack>
                      <Typography variant="body2" color="text.secondary" sx={{ overflowWrap: 'anywhere' }}>
                        {item.evaluation.feedback}
                      </Typography>
                      {(item.resultingDueAt || item.resultingState) && (
                        <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                          {item.resultingState && (
                            <Chip size="small" variant="outlined" label={item.resultingState} />
                          )}
                          {item.resultingDueAt && (
                            <Typography variant="caption" color="text.secondary">
                              Next recall: {formatScheduleDate(item.resultingDueAt, { includeYear: true })}
                            </Typography>
                          )}
                        </Stack>
                      )}
                    </Stack>
                  </Paper>
                ))}
              </Stack>
            )}
            {historyLoaded && !historyLoading && history.length === 0 && !historyError && (
              <Typography variant="body2" color="text.secondary" sx={{ mt: 1.5 }}>
                No completed reviews yet.
              </Typography>
            )}
          </Collapse>
        </Box>
      )}

      {/* End session confirmation dialog (F4) */}
      <Dialog
        open={isVisible && endDialogOpen}
        onClose={() => setEndDialogOpen(false)}
        aria-labelledby="end-session-dialog-title"
        fullWidth
        maxWidth="xs"
      >
        <DialogTitle id="end-session-dialog-title">End this recall session?</DialogTitle>
        <DialogContent>
          <Stack spacing={1.25}>
            <Typography variant="body2" color="text.secondary">
              Your completed reviews are already saved. Unreviewed items stay due for your next session.
            </Typography>
            {hasUnsavedDraft && (
              <Alert severity="warning">
                You have an unsubmitted answer draft for this question that will be discarded if you end now.
              </Alert>
            )}
          </Stack>
        </DialogContent>
        <DialogActions sx={{ px: 3, pb: 2.5, gap: 1 }}>
          <Button
            variant="outlined"
            onClick={() => setEndDialogOpen(false)}
            sx={{ minHeight: 44 }}
          >
            Keep reviewing
          </Button>
          <Button
            variant="contained"
            color="secondary"
            disabled={busy}
            onClick={() => void handleConfirmEndSession()}
            sx={{ minHeight: 44 }}
          >
            End session
          </Button>
        </DialogActions>
      </Dialog>

      {/* Spoiler-guarded item editor Dialog (F4, F6, F11) */}
      <Dialog
        open={isVisible && itemEditorOpen}
        onClose={closeItemEditor}
        aria-labelledby="item-editor-dialog-title"
        fullWidth
        maxWidth="sm"
      >
        <DialogTitle id="item-editor-dialog-title">Edit retrieval item</DialogTitle>
        <DialogContent>
          <Stack spacing={1.75} sx={{ pt: 0.75 }}>
            {editingContext === 'active' && (
              <Typography variant="body2" color="text.secondary">
                Note: items in an unfinished review session may need the session to finish before edits or deactivation can be saved.
              </Typography>
            )}
            {itemLoading && (
              <Stack spacing={1} role="status">
                <Typography variant="body2" color="text.secondary">Loading retrieval item…</Typography>
                <Skeleton variant="rounded" height={56} />
                <Skeleton variant="rounded" height={56} />
              </Stack>
            )}
            {itemError && <Alert severity="error">{itemError}</Alert>}
            {itemNotice && <Alert severity="success" role="status">{itemNotice}</Alert>}
            {editingItem && !itemLoading && (
              <>
                <TextField
                  label="Item prompt"
                  size="small"
                  fullWidth
                  multiline
                  minRows={2}
                  disabled={itemBusy}
                  value={itemDraft.prompt}
                  onChange={(event) => setItemDraft((prev) => ({ ...prev, prompt: event.target.value }))}
                />
                {!spoilersRevealed ? (
                  <Box
                    sx={{
                      p: 1.5,
                      borderRadius: 2,
                      bgcolor: 'background.default',
                      border: 1,
                      borderColor: 'divider',
                    }}
                  >
                    <Stack spacing={1} sx={{ alignItems: 'flex-start' }}>
                      <Typography variant="body2" color="text.secondary">
                        Reference answer and rubric are hidden while this question is unanswered to protect active recall.
                      </Typography>
                      <Button
                        size="small"
                        variant="outlined"
                        onClick={() => setSpoilersRevealed(true)}
                        sx={{ minHeight: 44 }}
                      >
                        Reveal reference answer &amp; rubric
                      </Button>
                    </Stack>
                  </Box>
                ) : (
                  <>
                    <TextField
                      label="Reference answer"
                      size="small"
                      fullWidth
                      multiline
                      minRows={2}
                      disabled={itemBusy}
                      value={itemDraft.referenceAnswer}
                      onChange={(event) => setItemDraft((prev) => ({ ...prev, referenceAnswer: event.target.value }))}
                    />
                    <TextField
                      label="Evaluation rubric"
                      size="small"
                      fullWidth
                      multiline
                      minRows={2}
                      disabled={itemBusy}
                      value={itemDraft.evaluationRubric}
                      onChange={(event) => setItemDraft((prev) => ({ ...prev, evaluationRubric: event.target.value }))}
                    />
                  </>
                )}

                {deactivateConfirmOpen && editingItem.isActive && (
                  <>
                    <Divider />
                    <Alert severity="warning">
                      <Stack spacing={1}>
                        <Typography variant="body2">
                          Deactivating pauses future FSRS recalls for this question. Your past review history is preserved, and you can reactivate it anytime.
                        </Typography>
                        <Stack direction="row" spacing={1}>
                          <Button
                            size="small"
                            variant="contained"
                            color="warning"
                            disabled={itemBusy}
                            onClick={() => void toggleItemActive()}
                            sx={{ minHeight: 44 }}
                          >
                            Confirm deactivate
                          </Button>
                          <Button
                            size="small"
                            variant="text"
                            disabled={itemBusy}
                            onClick={() => setDeactivateConfirmOpen(false)}
                            sx={{ minHeight: 44 }}
                          >
                            Cancel
                          </Button>
                        </Stack>
                      </Stack>
                    </Alert>
                  </>
                )}
              </>
            )}
          </Stack>
        </DialogContent>
        <DialogActions sx={{ px: 3, pb: 2.5, gap: 1, flexWrap: 'wrap', justifyContent: 'space-between' }}>
          {editingItem && !itemLoading ? (
            <Button
              size="small"
              variant="outlined"
              color={editingItem.isActive ? 'warning' : 'primary'}
              disabled={itemBusy || deactivateConfirmOpen}
              onClick={() => {
                if (editingItem.isActive) {
                  setDeactivateConfirmOpen(true)
                } else {
                  void toggleItemActive()
                }
              }}
              sx={{ minHeight: 44 }}
            >
              {editingItem.isActive ? 'Deactivate item' : 'Reactivate item'}
            </Button>
          ) : (
            <Box />
          )}
          <Stack direction="row" spacing={1}>
            <Button size="small" onClick={closeItemEditor} sx={{ minHeight: 44 }}>
              Close
            </Button>
            {editingItem && !itemLoading && (
              <Button
                size="small"
                variant="contained"
                disabled={itemBusy}
                onClick={() => void saveItemEdit()}
                sx={{ minHeight: 44 }}
              >
                Save item
              </Button>
            )}
          </Stack>
        </DialogActions>
      </Dialog>
    </Stack>
  )
}
