import { lazy, memo, Suspense, useEffect, useId, useMemo, useRef, useState } from 'react'
import type { ClipboardEvent, FormEvent, KeyboardEvent } from 'react'
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Chip,
  Collapse,
  Dialog,
  DialogContent,
  IconButton,
  LinearProgress,
  Popover,
  Skeleton,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
  useMediaQuery,
} from '@mui/material'
import { alpha, useTheme } from '@mui/material/styles'
import {
  flushPendingCaptureDraft,
  readCaptureDraft,
  removeCaptureDraft,
  scheduleCaptureDraftWrite,
} from './captureDraft'
import type { CaptureDraft } from './captureDraft'
import { isSupportedImageFile } from './imagePreprocessor'
import type { MergeNotesMode } from './ImageVerificationView'
import { getImageTextExtractionStatus } from './imageTextExtraction'
import type { ImageTextExtractionStatus } from './imageTextExtraction'
import { ProviderTransmissionNotice } from './ProviderTransmissionNotice'
import { SectionPaper } from './SectionPaper'
import { captureAndProcessSource } from './sources'
import type { LearningSource } from './sources'

const LazyImageExtractionFlow = lazy(() =>
  import('./ImageExtractionFlow').then((module) => ({ default: module.ImageExtractionFlow })),
)
const LazySourceMarkdownPreview = lazy(() =>
  import('./SourceMarkdownPreview').then((module) => ({ default: module.SourceMarkdownPreview })),
)

const INTERACTIVE_CHIP_SX = {
  minHeight: { xs: 44, sm: 32 },
  '& .MuiChip-deleteIcon': {
    boxSizing: 'border-box',
    fontSize: 18,
    width: { xs: 44, sm: 24 },
    height: { xs: 44, sm: 24 },
    p: { xs: '13px', sm: '3px' },
    mr: { xs: 0, sm: 0.25 },
  },
} as const

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

function isAbortError(error: unknown): boolean {
  return (
    (error instanceof DOMException && error.name === 'AbortError') ||
    (error instanceof Error && error.name === 'AbortError')
  )
}

function countWords(text: string): number {
  const trimmed = text.trim()
  if (!trimmed) return 0
  return trimmed.split(/\s+/).filter((token) => /[\p{L}\p{N}]/u.test(token)).length
}

function parseTagList(raw: string): string[] {
  return raw
    .split(',')
    .map((tag) => tag.trim())
    .filter(Boolean)
}

function mergeUniqueTags(existing: string[], incoming: string[]): string[] {
  const seen = new Set<string>()
  const merged: string[] = []
  for (const raw of [...existing, ...incoming]) {
    for (const part of parseTagList(raw)) {
      if (!seen.has(part)) {
        seen.add(part)
        merged.push(part)
      }
    }
  }
  return merged
}

function CheckCircleIcon() {
  return (
    <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <circle cx="12" cy="12" r="10" />
      <path d="m9 12 2 2 4-4" />
    </svg>
  )
}

function CloseIcon() {
  return (
    <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M18 6 6 18" />
      <path d="m6 6 12 12" />
    </svg>
  )
}

function CameraIcon() {
  return (
    <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M14.5 4h-5L7 7H4a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V9a2 2 0 0 0-2-2h-3l-2.5-3z" />
      <circle cx="12" cy="13" r="3" />
    </svg>
  )
}

function InfoIcon() {
  return (
    <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <circle cx="12" cy="12" r="10" />
      <path d="M12 16v-4" />
      <path d="M12 8h.01" />
    </svg>
  )
}

function ChevronDownIcon({ rotated }: { rotated: boolean }) {
  return (
    <svg
      width="15"
      height="15"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      style={{
        transform: rotated ? 'rotate(180deg)' : 'rotate(0deg)',
        transition: 'transform 150ms ease',
      }}
    >
      <path d="m6 9 6 6 6-6" />
    </svg>
  )
}

export const CaptureCard = memo(function CaptureCard({
  token,
  userId,
  isVisible = true,
  consentGranted = null,
  subjectSuggestions = [],
  topicSuggestions = [],
  onOpenConsent,
  onSourceCaptured,
  onSourceProcessed,
  onOpenSources,
  onReviewSource,
  onPracticeNow,
}: {
  token: string
  userId?: string | null
  isVisible?: boolean
  consentGranted?: boolean | null
  subjectSuggestions?: string[]
  topicSuggestions?: string[]
  onOpenConsent?: () => void
  onSourceCaptured?: (source: LearningSource) => void
  onSourceProcessed?: () => void
  onOpenSources?: () => void
  onReviewSource?: (source: LearningSource) => void
  onPracticeNow?: () => void
}) {
  const theme = useTheme()
  const isMobile = useMediaQuery(theme.breakpoints.down('md'), { noSsr: true })
  const optionalDetailsId = useId()
  const photoDialogId = useId()
  const howItWorksId = useId()

  const initialDraft = useMemo(() => (userId ? readCaptureDraft(userId) : null), [userId])

  const [saving, setSaving] = useState(false)
  const [formError, setFormError] = useState('')
  const [textError, setTextError] = useState('')
  const [success, setSuccess] = useState('')
  const [fallbackNotice, setFallbackNotice] = useState('')
  const [fallbackConsentRequired, setFallbackConsentRequired] = useState(false)
  const [fallbackMayBeSaved, setFallbackMayBeSaved] = useState(false)
  const [lastSavedSource, setLastSavedSource] = useState<LearningSource | null>(null)
  const [generatedItemsCount, setGeneratedItemsCount] = useState(0)
  const [savedNeedsReviewCount, setSavedNeedsReviewCount] = useState(0)
  const [showOptionalDetails, setShowOptionalDetails] = useState(
    () => Boolean(initialDraft && (initialDraft.subject || initialDraft.topic || initialDraft.source || initialDraft.tags)),
  )
  const [extractionStatus, setExtractionStatus] = useState<ImageTextExtractionStatus | null>(null)
  const [showImageExtraction, setShowImageExtraction] = useState(false)
  const [pendingPhotoFiles, setPendingPhotoFiles] = useState<File[] | undefined>(undefined)
  const [editorMode, setEditorMode] = useState<'write' | 'preview'>('write')
  const [draftRestored, setDraftRestored] = useState(() => Boolean(initialDraft))
  const [replacedPreviousText, setReplacedPreviousText] = useState<string | null>(null)
  const [clearedDraft, setClearedDraft] = useState<CaptureDraft | null>(null)
  const [howItWorksAnchor, setHowItWorksAnchor] = useState<HTMLElement | null>(null)

  const [originalText, setOriginalText] = useState(() => initialDraft?.originalText ?? '')
  const [subject, setSubject] = useState(() => initialDraft?.subject ?? '')
  const [topic, setTopic] = useState(() => initialDraft?.topic ?? '')
  const [source, setSource] = useState(() => initialDraft?.source ?? '')
  const [tagList, setTagList] = useState<string[]>(() => parseTagList(initialDraft?.tags ?? ''))
  const [tagInputValue, setTagInputValue] = useState('')

  const originalTextInputRef = useRef<HTMLInputElement | HTMLTextAreaElement | null>(null)
  const submitAbortRef = useRef<AbortController | null>(null)
  const latestOriginalTextRef = useRef(originalText)
  const photoFlowRequestCloseRef = useRef<(() => void) | null>(null)
  const hasMountedDraftEffectRef = useRef(false)
  const skipNextDraftWriteRef = useRef(false)

  const effectiveTags = useMemo(
    () => mergeUniqueTags(tagList, parseTagList(tagInputValue)),
    [tagList, tagInputValue],
  )
  const serializedTags = useMemo(() => effectiveTags.join(', '), [effectiveTags])

  // Keep latest text ref up to date and debounce user-scoped draft persistence.
  useEffect(() => {
    latestOriginalTextRef.current = originalText
    if (!hasMountedDraftEffectRef.current) {
      hasMountedDraftEffectRef.current = true
      return
    }
    if (skipNextDraftWriteRef.current) {
      skipNextDraftWriteRef.current = false
      return
    }
    if (!userId) return
    scheduleCaptureDraftWrite({ originalText, subject, topic, source, tags: serializedTags }, userId)
  }, [originalText, subject, topic, source, serializedTags, userId])

  // Flush any pending debounced draft write synchronously on pagehide, visibilitychange (hidden), and unmount.
  // Scoped to userId so sign-out or account switches (which already cancelled pending drafts) never resurrect them.
  useEffect(() => {
    if (typeof window === 'undefined') return
    const scopedUserId = userId ?? null
    function handleFlush() {
      flushPendingCaptureDraft(scopedUserId)
    }
    function handleVisibilityChange() {
      if (document.visibilityState === 'hidden') {
        handleFlush()
      }
    }
    window.addEventListener('pagehide', handleFlush)
    window.addEventListener('beforeunload', handleFlush)
    document.addEventListener('visibilitychange', handleVisibilityChange)
    return () => {
      window.removeEventListener('pagehide', handleFlush)
      window.removeEventListener('beforeunload', handleFlush)
      document.removeEventListener('visibilitychange', handleVisibilityChange)
      flushPendingCaptureDraft(scopedUserId)
    }
  }, [userId])

  // Flush pending draft synchronously when switching away from Capture while mounted.
  useEffect(() => {
    if (!isVisible && userId) {
      flushPendingCaptureDraft(userId)
    }
  }, [isVisible, userId])

  useEffect(() => {
    return () => {
      submitAbortRef.current?.abort()
    }
  }, [])

  // Warn before unloading when unsaved study notes exist
  useEffect(() => {
    if (typeof window === 'undefined') return
    if (!originalText.trim() || saving) return
    function handleBeforeUnload(event: BeforeUnloadEvent) {
      event.preventDefault()
      event.returnValue = ''
    }
    window.addEventListener('beforeunload', handleBeforeUnload)
    return () => window.removeEventListener('beforeunload', handleBeforeUnload)
  }, [originalText, saving])

  useEffect(() => {
    const controller = new AbortController()
    let active = true

    getImageTextExtractionStatus(token, controller.signal)
      .then((status) => {
        if (active) {
          setExtractionStatus(status.enabled ? status : null)
        }
      })
      .catch(() => {
        if (active) {
          setExtractionStatus(null)
        }
      })

    return () => {
      active = false
      controller.abort()
    }
  }, [token])

  function clearUndoBanners() {
    if (clearedDraft !== null) setClearedDraft(null)
  }

  function handleNotesChange(nextValue: string) {
    setOriginalText(nextValue)
    if (textError && nextValue.trim()) {
      setTextError('')
    }
    if (nextValue.trim()) {
      if (success) setSuccess('')
      if (fallbackNotice) {
        setFallbackNotice('')
        setFallbackConsentRequired(false)
        setFallbackMayBeSaved(false)
      }
      if (replacedPreviousText !== null) setReplacedPreviousText(null)
      clearUndoBanners()
    }
    if (draftRestored) {
      setDraftRestored(false)
    }
  }

  function handleClearDraft() {
    const snapshot: CaptureDraft = {
      originalText,
      subject,
      topic,
      source,
      tags: serializedTags,
    }
    const hadContent = Boolean(
      snapshot.originalText.trim() ||
      snapshot.subject.trim() ||
      snapshot.topic.trim() ||
      snapshot.source.trim() ||
      snapshot.tags.trim(),
    )
    const willMutateDraft = Boolean(originalText || subject || topic || source || serializedTags)
    setClearedDraft(hadContent ? snapshot : null)
    if (willMutateDraft) {
      skipNextDraftWriteRef.current = true
    }
    setOriginalText('')
    setSubject('')
    setTopic('')
    setSource('')
    setTagList([])
    setTagInputValue('')
    setTextError('')
    setFormError('')
    setDraftRestored(false)
    setReplacedPreviousText(null)
    if (userId) {
      removeCaptureDraft(userId)
    }
    requestAnimationFrame(() => {
      originalTextInputRef.current?.focus()
    })
  }

  function handleUndoClearDraft() {
    if (!clearedDraft) return
    setOriginalText(clearedDraft.originalText)
    setSubject(clearedDraft.subject)
    setTopic(clearedDraft.topic)
    setSource(clearedDraft.source)
    setTagList(parseTagList(clearedDraft.tags))
    setTagInputValue('')
    setClearedDraft(null)
    setTextError('')
    requestAnimationFrame(() => {
      originalTextInputRef.current?.focus()
    })
  }

  function commitPendingTagInput() {
    if (!tagInputValue.trim()) return
    const next = mergeUniqueTags(tagList, parseTagList(tagInputValue))
    setTagList(next)
    setTagInputValue('')
  }

  function handleMergeExtractedNotes(markdown: string, mode: MergeNotesMode) {
    const previousText = latestOriginalTextRef.current
    const hasPrevious = previousText.trim().length > 0
    const nextText = mode === 'append' && hasPrevious
      ? `${previousText.trimEnd()}\n\n${markdown}`
      : markdown

    setReplacedPreviousText(mode === 'replace' && hasPrevious ? previousText : null)
    setClearedDraft(null)
    setOriginalText(nextText)
    setTextError('')
    setEditorMode('write')
    setPendingPhotoFiles(undefined)
    setShowImageExtraction(false)
    requestAnimationFrame(() => {
      originalTextInputRef.current?.focus()
    })
  }

  function handleClosePhotoDialog() {
    setPendingPhotoFiles(undefined)
    setShowImageExtraction(false)
    requestAnimationFrame(() => {
      originalTextInputRef.current?.focus()
    })
  }

  function handleCardPaste(event: ClipboardEvent<HTMLFormElement>) {
    if (!isVisible || !extractionStatus?.enabled || saving || showImageExtraction) return
    const files: File[] = []
    if (event.clipboardData?.files?.length) {
      files.push(...Array.from(event.clipboardData.files))
    } else if (event.clipboardData?.items?.length) {
      for (const item of Array.from(event.clipboardData.items)) {
        if (item.kind === 'file') {
          const file = item.getAsFile()
          if (file) files.push(file)
        }
      }
    }
    const imageFiles = files.filter((file) => isSupportedImageFile(file))
    if (imageFiles.length > 0) {
      event.preventDefault()
      setPendingPhotoFiles(imageFiles)
      setShowImageExtraction(true)
    }
  }

  function handleStopWaiting() {
    submitAbortRef.current?.abort()
  }

  async function runSubmit() {
    setFormError('')
    setTextError('')
    setSuccess('')
    setFallbackNotice('')
    setFallbackConsentRequired(false)
    setFallbackMayBeSaved(false)
    setGeneratedItemsCount(0)
    setSavedNeedsReviewCount(0)
    setReplacedPreviousText(null)
    setClearedDraft(null)

    if (!originalText.trim()) {
      setTextError('Study note must not be empty.')
      setEditorMode('write')
      requestAnimationFrame(() => {
        originalTextInputRef.current?.focus()
      })
      return
    }

    const controller = new AbortController()
    submitAbortRef.current = controller
    setSaving(true)
    try {
      const submittedTags = mergeUniqueTags(tagList, parseTagList(tagInputValue))
      const result = await captureAndProcessSource(
        token,
        {
          originalText,
          subject: subject || null,
          topic: topic || null,
          source: source || null,
          tags: submittedTags.length > 0 ? submittedTags : null,
        },
        { signal: controller.signal },
      )
      setLastSavedSource(result.source)
      onSourceCaptured?.(result.source)
      skipNextDraftWriteRef.current = true
      setOriginalText('')
      setSubject('')
      setTopic('')
      setSource('')
      setTagList([])
      setTagInputValue('')
      setDraftRestored(false)
      setEditorMode('write')
      if (userId) {
        removeCaptureDraft(userId)
      }

      if (result.extracted) {
        const parts = ['Source saved and knowledge extracted.']
        if (result.itemsGenerated > 0) {
          setGeneratedItemsCount(result.itemsGenerated)
          parts.push(
            `Generated ${result.itemsGenerated} recall ${result.itemsGenerated === 1 ? 'item' : 'items'} · first recall scheduled in 24 hours.`,
          )
          onSourceProcessed?.()
        }
        if (result.needsReviewCount > 0) {
          setSavedNeedsReviewCount(result.needsReviewCount)
          parts.push(`${result.needsReviewCount} ${result.needsReviewCount === 1 ? 'concept needs' : 'concepts need'} review.`)
        }
        setSuccess(parts.join(' '))
        if (result.aiUnavailable) {
          setFallbackNotice('Retrieval item generation is currently unavailable; you can generate items later from Inspect extracted concepts.')
        } else if (result.consentRequired) {
          setFallbackConsentRequired(true)
          setFallbackNotice('Retrieval item generation was skipped because external AI consent has not been granted.')
        } else if (result.processingError) {
          setFallbackNotice(`Retrieval item generation could not be completed: ${result.processingError}`)
        }
      } else if (result.consentRequired) {
        setFallbackConsentRequired(true)
        setFallbackNotice('Source saved. Automatic AI processing was skipped because external AI consent has not been granted.')
      } else if (result.aiUnavailable) {
        setFallbackNotice('Source saved. AI processing is currently unavailable; you can process this source later.')
      } else if (result.processingError) {
        setFallbackNotice(`Source saved, but automatic processing could not be completed: ${result.processingError}`)
      } else {
        setSuccess('Source saved.')
      }
    } catch (error) {
      if (isAbortError(error)) {
        setFallbackMayBeSaved(true)
        setFallbackNotice(
          'Stopped waiting for processing. Your note may already have been saved in Sources — check Sources before saving again to avoid duplicates.',
        )
        onSourceProcessed?.()
      } else {
        setFormError(message(error))
      }
    } finally {
      if (submitAbortRef.current === controller) {
        submitAbortRef.current = null
      }
      setSaving(false)
    }
  }

  function handleSubmit(event: FormEvent) {
    event.preventDefault()
    if (!saving) {
      void runSubmit()
    }
  }

  function handleKeyDown(event: KeyboardEvent<HTMLElement>) {
    if ((event.metaKey || event.ctrlKey) && event.key === 'Enter' && isVisible && !saving && !showImageExtraction) {
      event.preventDefault()
      void runSubmit()
      return
    }
    if (event.key === 'Enter' && !event.metaKey && !event.ctrlKey && !event.nativeEvent.isComposing) {
      const target = event.target as HTMLElement | null
      if (target?.tagName === 'INPUT') {
        event.preventDefault()
      }
    }
  }

  const hasDraftContent = Boolean(
    originalText.trim() ||
    subject.trim() ||
    topic.trim() ||
    source.trim() ||
    effectiveTags.length > 0,
  )

  const filledMetadataEntries = useMemo(() => {
    const entries: Array<{ label: string; value: string }> = []
    if (subject.trim()) entries.push({ label: 'Subject', value: subject.trim() })
    if (topic.trim()) entries.push({ label: 'Topic', value: topic.trim() })
    if (source.trim()) entries.push({ label: 'Reference', value: source.trim() })
    if (effectiveTags.length > 0) {
      entries.push({
        label: 'Tags',
        value: effectiveTags.length === 1 ? effectiveTags[0] : `${effectiveTags.length} tags`,
      })
    }
    return entries
  }, [subject, topic, source, effectiveTags])

  const wordCount = useMemo(() => countWords(originalText), [originalText])
  const charCount = originalText.length
  const aiPausedByConsent = consentGranted === false
  const submitLabel = aiPausedByConsent
    ? saving
      ? 'Saving note…'
      : 'Save notes'
    : saving
      ? 'Saving & processing…'
      : 'Save & process'

  const howItWorksOpen = Boolean(howItWorksAnchor)

  return (
    <SectionPaper>
      <Box
        component="form"
        autoComplete="off"
        onSubmit={handleSubmit}
        onPaste={handleCardPaste}
        onKeyDown={handleKeyDown}
      >
        <Stack spacing={2}>
          <Stack
            direction={{ xs: 'column', sm: 'row' }}
            spacing={{ xs: 0.5, sm: 1.5 }}
            sx={{ justifyContent: 'space-between', alignItems: 'flex-start' }}
          >
            <Box sx={{ flex: 1, minWidth: 0 }}>
              <Typography component="h1" variant="h4">Capture learning notes</Typography>
              <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5, maxWidth: '68ch' }}>
                Write or paste study notes (Markdown supported). Your original notes stay untouched while key concepts are extracted for first recall in 24 hours.
              </Typography>
            </Box>
            <Button
              type="button"
              size="small"
              variant="text"
              color="secondary"
              startIcon={<InfoIcon />}
              aria-expanded={howItWorksOpen}
              aria-controls={howItWorksOpen ? howItWorksId : undefined}
              sx={{
                minHeight: 44,
                px: 1,
                ml: { xs: -1, sm: 0 },
                mr: { xs: 0, sm: -1 },
                flexShrink: 0,
                color: 'text.secondary',
              }}
              onClick={(event) => setHowItWorksAnchor(event.currentTarget)}
            >
              How capture works
            </Button>
          </Stack>

          <Popover
            id={howItWorksId}
            open={isVisible && howItWorksOpen}
            anchorEl={howItWorksAnchor}
            onClose={() => setHowItWorksAnchor(null)}
            anchorOrigin={{ vertical: 'bottom', horizontal: isMobile ? 'left' : 'right' }}
            transformOrigin={{ vertical: 'top', horizontal: isMobile ? 'left' : 'right' }}
          >
            <Box sx={{ p: 2.25, maxWidth: 340 }}>
              <Typography variant="subtitle2" sx={{ fontWeight: 600, mb: 1 }}>
                From study notes to long-term recall
              </Typography>
              <Stack component="ol" spacing={0.75} sx={{ m: 0, pl: 2.25, typography: 'body2', color: 'text.secondary' }}>
                <li>
                  <strong style={{ color: 'inherit' }}>Saved verbatim:</strong> Your original submission is preserved untouched in Sources.
                </li>
                <li>
                  <strong style={{ color: 'inherit' }}>Structured automatically:</strong> Key concepts, relationships, and recall exercises are extracted when AI consent is enabled.
                </li>
                <li>
                  <strong style={{ color: 'inherit' }}>24-hour FSRS delay:</strong> New items wait 24 hours before their first scheduled recall so you practice after sleep, with optional early practice anytime.
                </li>
              </Stack>
            </Box>
          </Popover>

          {draftRestored && (
            <Alert
              severity="info"
              action={(
                <Button size="small" color="inherit" sx={{ minHeight: 44 }} onClick={handleClearDraft}>
                  Clear draft
                </Button>
              )}
            >
              Restored your unsaved draft from this session.
            </Alert>
          )}

          {replacedPreviousText !== null && (
            <Alert
              severity="info"
              action={(
                <Button
                  size="small"
                  color="inherit"
                  sx={{ minHeight: 44 }}
                  onClick={() => {
                    setOriginalText(replacedPreviousText)
                    setReplacedPreviousText(null)
                    requestAnimationFrame(() => originalTextInputRef.current?.focus())
                  }}
                >
                  Undo replace
                </Button>
              )}
            >
              Replaced your previous notes with extracted pages.
            </Alert>
          )}

          {clearedDraft !== null && (
            <Alert
              severity="info"
              action={(
                <Button
                  size="small"
                  color="inherit"
                  sx={{ minHeight: 44 }}
                  onClick={handleUndoClearDraft}
                >
                  Undo
                </Button>
              )}
            >
              Cleared your study note draft.
            </Alert>
          )}

          {formError && <Alert severity="error">{formError}</Alert>}

          {success && (
            <Box
              role="status"
              aria-live="polite"
              sx={{
                p: 2,
                borderRadius: 3,
                border: 1,
                borderColor: (t) => alpha(t.palette.success.main, 0.4),
                bgcolor: (t) => alpha(t.palette.success.main, t.palette.mode === 'dark' ? 0.1 : 0.06),
              }}
            >
              <Stack spacing={1.5}>
                <Stack direction="row" spacing={1.25} sx={{ alignItems: 'flex-start', justifyContent: 'space-between' }}>
                  <Stack direction="row" spacing={1.25} sx={{ alignItems: 'flex-start', minWidth: 0 }}>
                    <Box sx={{ color: 'success.main', pt: '1px', flexShrink: 0 }}>
                      <CheckCircleIcon />
                    </Box>
                    <Typography variant="body2" color="text.primary" sx={{ fontWeight: 500 }}>
                      {success}
                    </Typography>
                  </Stack>
                  <IconButton
                    type="button"
                    size="small"
                    aria-label="Dismiss confirmation"
                    onClick={() => setSuccess('')}
                    sx={{ minHeight: 44, minWidth: 44, mt: -1, mr: -1, color: 'text.secondary' }}
                  >
                    <CloseIcon />
                  </IconButton>
                </Stack>
                {((generatedItemsCount > 0 && onPracticeNow) || (lastSavedSource && onReviewSource)) && (
                  <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 1 }}>
                    {lastSavedSource && onReviewSource && (
                      <Button
                        type="button"
                        size="small"
                        variant={savedNeedsReviewCount > 0 ? 'contained' : 'outlined'}
                        color={savedNeedsReviewCount > 0 ? 'primary' : 'secondary'}
                        sx={{ minHeight: 44 }}
                        onClick={() => onReviewSource(lastSavedSource)}
                      >
                        Inspect extracted concepts
                      </Button>
                    )}
                    {generatedItemsCount > 0 && onPracticeNow && (
                      <Button
                        type="button"
                        size="small"
                        variant="text"
                        color="primary"
                        sx={{ minHeight: 44 }}
                        onClick={onPracticeNow}
                      >
                        Practice early
                      </Button>
                    )}
                  </Stack>
                )}
              </Stack>
            </Box>
          )}

          {fallbackNotice && (
            <Alert
              severity={fallbackConsentRequired || fallbackMayBeSaved ? 'warning' : 'info'}
              action={
                (fallbackConsentRequired && onOpenConsent) || ((lastSavedSource || fallbackMayBeSaved) && onOpenSources) ? (
                  <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                    {fallbackConsentRequired && onOpenConsent && (
                      <Button size="small" color="inherit" sx={{ minHeight: 44 }} onClick={onOpenConsent}>
                        Review &amp; grant consent
                      </Button>
                    )}
                    {(lastSavedSource || fallbackMayBeSaved) && onOpenSources && (
                      <Button size="small" color="inherit" sx={{ minHeight: 44 }} onClick={onOpenSources}>
                        {fallbackMayBeSaved ? 'Check Sources' : 'View in Sources'}
                      </Button>
                    )}
                  </Stack>
                ) : undefined
              }
            >
              {fallbackNotice}
            </Alert>
          )}

          <Stack
            direction="row"
            spacing={1}
            sx={{ justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 1 }}
          >
            <ToggleButtonGroup
              exclusive
              size="small"
              value={editorMode}
              aria-label="Study note editor mode"
              onChange={(_event, nextMode: 'write' | 'preview' | null) => {
                if (nextMode) setEditorMode(nextMode)
              }}
            >
              <ToggleButton value="write" disabled={saving} sx={{ minHeight: 44, px: 1.75 }}>
                Write
              </ToggleButton>
              <ToggleButton value="preview" disabled={saving} sx={{ minHeight: 44, px: 1.75 }}>
                Preview
              </ToggleButton>
            </ToggleButtonGroup>

            {extractionStatus?.enabled && (
              <Button
                type="button"
                size="small"
                variant="outlined"
                color="secondary"
                disabled={saving}
                aria-expanded={showImageExtraction}
                aria-controls={showImageExtraction ? photoDialogId : undefined}
                startIcon={<CameraIcon />}
                sx={{ minHeight: 44 }}
                onClick={() => {
                  setPendingPhotoFiles(undefined)
                  setShowImageExtraction(true)
                }}
              >
                Extract from photos
              </Button>
            )}
          </Stack>

          {editorMode === 'write' ? (
            <TextField
              label="Study note"
              placeholder="Paste or write your study note here (Markdown supported)…"
              multiline
              minRows={6}
              maxRows={18}
              fullWidth
              disabled={saving}
              error={Boolean(textError)}
              helperText={textError || undefined}
              inputRef={originalTextInputRef}
              value={originalText}
              onChange={(event) => handleNotesChange(event.target.value)}
            />
          ) : (
            <Box
              role="region"
              aria-label="Study note Markdown preview"
              sx={{
                minHeight: 164,
                maxHeight: 440,
                overflow: 'auto',
                p: 2,
                border: 1,
                borderColor: 'divider',
                borderRadius: 2,
                bgcolor: 'surface.subtle',
              }}
            >
              {originalText.trim() ? (
                <Suspense
                  fallback={(
                    <Stack spacing={1} role="status" aria-label="Loading Markdown preview">
                      <Skeleton variant="text" width="45%" height={24} />
                      <Skeleton variant="text" width="90%" height={20} />
                      <Skeleton variant="text" width="75%" height={20} />
                    </Stack>
                  )}
                >
                  <LazySourceMarkdownPreview
                    markdown={originalText}
                    component="div"
                    variant="body1"
                    clampLines={false}
                  />
                </Suspense>
              ) : (
                <Typography variant="body2" color="text.secondary">
                  Nothing to preview yet. Switch to Write to enter your study note.
                </Typography>
              )}
            </Box>
          )}

          {charCount > 0 && (
            <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 1, mt: -1 }}>
              <Typography variant="caption" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                {wordCount} {wordCount === 1 ? 'word' : 'words'} · {charCount} {charCount === 1 ? 'character' : 'characters'}
              </Typography>
              {extractionStatus?.enabled && (
                <Typography variant="caption" color="text.secondary" sx={{ display: { xs: 'none', sm: 'inline' } }}>
                  Tip: paste a screenshot anywhere here to extract text.
                </Typography>
              )}
            </Stack>
          )}

          <Collapse id={optionalDetailsId} in={showOptionalDetails} unmountOnExit={false}>
            <Stack spacing={1.5} sx={{ pt: 0.5 }}>
              <Box
                sx={{
                  display: 'grid',
                  gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' },
                  gap: 2,
                }}
              >
                <Autocomplete
                  freeSolo
                  options={subjectSuggestions}
                  inputValue={subject}
                  onInputChange={(_event, nextValue) => {
                    setSubject(nextValue)
                    clearUndoBanners()
                  }}
                  disabled={saving}
                  renderInput={(params) => (
                    <TextField
                      {...params}
                      label="Subject"
                      placeholder="e.g., Distributed Systems"
                    />
                  )}
                />
                <Autocomplete
                  freeSolo
                  options={topicSuggestions}
                  inputValue={topic}
                  onInputChange={(_event, nextValue) => {
                    setTopic(nextValue)
                    clearUndoBanners()
                  }}
                  disabled={saving}
                  renderInput={(params) => (
                    <TextField
                      {...params}
                      label="Topic"
                      placeholder="e.g., Raft consensus"
                    />
                  )}
                />
                <TextField
                  label="Reference"
                  placeholder="Book, URL, or lecture (e.g., DDIA Ch. 9)"
                  disabled={saving}
                  value={source}
                  onChange={(event) => {
                    setSource(event.target.value)
                    clearUndoBanners()
                  }}
                />
                <Autocomplete<string, true, false, true>
                  multiple
                  freeSolo
                  options={[]}
                  value={tagList}
                  inputValue={tagInputValue}
                  disabled={saving}
                  onChange={(_event, nextValue) => {
                    setTagList(mergeUniqueTags([], nextValue))
                    setTagInputValue('')
                    clearUndoBanners()
                  }}
                  onInputChange={(_event, nextInput, reason) => {
                    if (reason === 'reset') {
                      setTagInputValue('')
                      return
                    }
                    setTagInputValue(nextInput)
                    clearUndoBanners()
                  }}
                  renderValue={(values, getItemProps) =>
                    values.map((option, index) => {
                      const { key, ...itemProps } = getItemProps({ index })
                      return (
                        <Chip
                          key={key}
                          size="small"
                          variant="outlined"
                          label={option}
                          data-touch-target="interactive-chip"
                          sx={INTERACTIVE_CHIP_SX}
                          {...itemProps}
                        />
                      )
                    })
                  }
                  renderInput={(params) => (
                    <TextField
                      {...params}
                      label="Tags"
                      placeholder={tagList.length === 0 ? 'e.g., consensus, exam-1 (press Enter)' : 'Add tag…'}
                      onBlur={commitPendingTagInput}
                    />
                  )}
                />
              </Box>
            </Stack>
          </Collapse>

          {!showOptionalDetails && filledMetadataEntries.length > 0 && (
            <Stack direction="row" spacing={0.75} sx={{ flexWrap: 'wrap', gap: 0.75 }} aria-label="Active optional details">
              {filledMetadataEntries.map((entry) => (
                <Chip
                  key={entry.label}
                  size="small"
                  variant="outlined"
                  label={`${entry.label}: ${entry.value}`}
                  data-touch-target="interactive-chip"
                  sx={INTERACTIVE_CHIP_SX}
                  onClick={() => setShowOptionalDetails(true)}
                />
              ))}
            </Stack>
          )}

          {aiPausedByConsent && (
            <Box
              sx={{
                px: 1.75,
                py: 1.25,
                borderRadius: 2,
                border: 1,
                borderColor: 'divider',
                bgcolor: 'surface.subtle',
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'space-between',
                flexWrap: 'wrap',
                gap: 1,
              }}
            >
              <Typography variant="body2" color="text.secondary">
                External AI processing is paused — notes will save without automatic extraction.
              </Typography>
              {onOpenConsent && (
                <Button
                  type="button"
                  size="small"
                  variant="outlined"
                  color="primary"
                  sx={{ minHeight: 44 }}
                  onClick={onOpenConsent}
                >
                  Review &amp; grant consent
                </Button>
              )}
            </Box>
          )}

          {saving && (
            <Box
              role="status"
              aria-live="polite"
              sx={{
                p: 1.75,
                borderRadius: 2,
                border: 1,
                borderColor: 'divider',
                bgcolor: 'surface.subtle',
              }}
            >
              <Stack spacing={1.25}>
                <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap', gap: 1 }}>
                  <Typography variant="body2" color="text.primary" sx={{ fontWeight: 500 }}>
                    {aiPausedByConsent
                      ? 'Saving your study note…'
                      : 'Saving your study note, extracting concepts, and scheduling recall items… Usually takes 5–20 seconds.'}
                  </Typography>
                  <Button
                    type="button"
                    size="small"
                    variant="outlined"
                    color="secondary"
                    sx={{ minHeight: 44 }}
                    onClick={handleStopWaiting}
                  >
                    Stop waiting
                  </Button>
                </Stack>
                <LinearProgress aria-label="Saving and processing progress" />
              </Stack>
            </Box>
          )}

          <Stack
            direction={{ xs: 'column-reverse', sm: 'row' }}
            spacing={1.25}
            sx={{ justifyContent: 'space-between', alignItems: { xs: 'stretch', sm: 'center' } }}
          >
            <Stack
              direction="row"
              spacing={1}
              sx={{
                alignItems: 'center',
                justifyContent: { xs: 'space-between', sm: 'flex-start' },
                flexWrap: 'wrap',
              }}
            >
              <Button
                type="button"
                size="small"
                variant="text"
                color="secondary"
                startIcon={<ChevronDownIcon rotated={showOptionalDetails} />}
                disabled={saving}
                aria-expanded={showOptionalDetails}
                aria-controls={optionalDetailsId}
                sx={{ minHeight: 44, px: 1, ml: -1, color: 'text.secondary' }}
                onClick={() => setShowOptionalDetails((show) => !show)}
              >
                {showOptionalDetails
                  ? 'Hide optional details'
                  : filledMetadataEntries.length > 0
                    ? `Optional details (${filledMetadataEntries.length} set)`
                    : 'Add optional details'}
              </Button>
              {hasDraftContent && (
                <Button
                  type="button"
                  size="small"
                  variant="text"
                  color="secondary"
                  disabled={saving}
                  sx={{ minHeight: 44, px: 1, mr: { xs: -1, sm: 0 }, color: 'text.secondary' }}
                  onClick={handleClearDraft}
                >
                  Clear
                </Button>
              )}
            </Stack>

            <Stack
              direction={{ xs: 'column', sm: 'row' }}
              spacing={1.25}
              sx={{ alignItems: { xs: 'stretch', sm: 'center' } }}
            >
              <Typography
                variant="caption"
                color="text.secondary"
                sx={{ display: { xs: 'none', sm: 'inline' }, fontSize: '0.75rem' }}
              >
                Ctrl/⌘+Enter
              </Typography>
              <Button
                type="submit"
                variant="contained"
                disabled={saving}
                sx={{ minHeight: 44, width: { xs: '100%', sm: 'auto' } }}
              >
                {submitLabel}
              </Button>
            </Stack>
          </Stack>

          <ProviderTransmissionNotice
            workflow="extraction"
            compact={consentGranted === true}
            onOpenSettings={onOpenConsent}
          />
        </Stack>
      </Box>

      {extractionStatus?.enabled && (
        <Dialog
          id={photoDialogId}
          open={isVisible && showImageExtraction}
          fullScreen={isMobile}
          maxWidth="md"
          fullWidth
          aria-labelledby="image-extraction-dialog-title"
          onClose={(_event, reason) => {
            if (reason === 'backdropClick') return
            if (reason === 'escapeKeyDown') {
              if (photoFlowRequestCloseRef.current) {
                photoFlowRequestCloseRef.current()
              } else {
                handleClosePhotoDialog()
              }
              return
            }
            handleClosePhotoDialog()
          }}
        >
          <DialogContent
            sx={{
              px: { xs: 2.5, sm: 3.5 },
              pt: { xs: 'max(20px, calc(12px + env(safe-area-inset-top, 0px)))', sm: 3 },
              pb: { xs: 'max(24px, calc(16px + env(safe-area-inset-bottom, 0px)))', sm: 3.5 },
            }}
          >
            <Suspense
              fallback={(
                <Stack spacing={2.5} role="status" aria-label="Loading photo extraction">
                  <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', justifyContent: 'space-between' }}>
                    <Typography id="image-extraction-dialog-title" component="h2" variant="h6">
                      Extract notes from photos
                    </Typography>
                    <IconButton
                      type="button"
                      aria-label="Close"
                      onClick={handleClosePhotoDialog}
                      sx={{
                        minWidth: 44,
                        minHeight: 44,
                        flexShrink: 0,
                        color: 'text.primary',
                        bgcolor: 'surface.subtle',
                        border: 1,
                        borderColor: 'interactiveBorder.main',
                        '&:hover': { borderColor: 'interactiveBorder.hover' },
                      }}
                    >
                      <CloseIcon />
                    </IconButton>
                  </Stack>
                  <Skeleton variant="rounded" height={180} sx={{ borderRadius: 3 }} />
                  <Skeleton variant="rounded" height={44} width={160} sx={{ borderRadius: 2 }} />
                </Stack>
              )}
            >
              <LazyImageExtractionFlow
                token={token}
                status={extractionStatus}
                subject={subject}
                topic={topic}
                hasExistingNotes={Boolean(originalText.trim())}
                initialFiles={pendingPhotoFiles}
                inDialog
                requestCloseRef={photoFlowRequestCloseRef}
                onGrantConsent={onOpenConsent}
                onClose={handleClosePhotoDialog}
                onMergeNotes={handleMergeExtractedNotes}
              />
            </Suspense>
          </DialogContent>
        </Dialog>
      )}
    </SectionPaper>
  )
})
