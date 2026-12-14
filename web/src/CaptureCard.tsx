import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import {
  Alert,
  Box,
  Button,
  Collapse,
  Paper,
  Stack,
  TextField,
  Typography,
} from '@mui/material'
import { ImageExtractionFlow } from './ImageExtractionFlow'
import type { MergeNotesMode } from './ImageVerificationView'
import { getImageTextExtractionStatus } from './imageTextExtraction'
import type { ImageTextExtractionStatus } from './imageTextExtraction'
import { captureAndProcessSource } from './sources'
import type { LearningSource } from './sources'

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

export function CaptureCard({
  token,
  onSourceCaptured,
  onSourceProcessed,
  onOpenSources,
  onReviewSource,
  onPracticeNow,
}: {
  token: string
  onSourceCaptured?: (source: LearningSource) => void
  onSourceProcessed?: () => void
  onOpenSources?: () => void
  onReviewSource?: (source: LearningSource) => void
  onPracticeNow?: () => void
}) {
  const [saving, setSaving] = useState(false)
  const [formError, setFormError] = useState('')
  const [success, setSuccess] = useState('')
  const [fallbackNotice, setFallbackNotice] = useState('')
  const [lastSavedSource, setLastSavedSource] = useState<LearningSource | null>(null)
  const [generatedItemsCount, setGeneratedItemsCount] = useState(0)
  const [showOptionalDetails, setShowOptionalDetails] = useState(false)
  const [extractionStatus, setExtractionStatus] = useState<ImageTextExtractionStatus | null>(null)
  const [showImageExtraction, setShowImageExtraction] = useState(false)
  const [originalText, setOriginalText] = useState('')
  const [subject, setSubject] = useState('')
  const [topic, setTopic] = useState('')
  const [source, setSource] = useState('')
  const [tags, setTags] = useState('')
  const originalTextInputRef = useRef<HTMLInputElement | HTMLTextAreaElement | null>(null)

  function handleMergeExtractedNotes(markdown: string, mode: MergeNotesMode) {
    setOriginalText((current) => {
      if (mode === 'append' && current.trim()) {
        return `${current.trimEnd()}\n\n${markdown}`
      }
      return markdown
    })
    setShowImageExtraction(false)
    requestAnimationFrame(() => {
      originalTextInputRef.current?.focus()
    })
  }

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

  async function submit(event: FormEvent) {
    event.preventDefault()
    setFormError('')
    setSuccess('')
    setFallbackNotice('')
    setGeneratedItemsCount(0)
    if (!originalText.trim()) {
      setFormError('Original text must not be empty.')
      return
    }
    setSaving(true)
    try {
      const result = await captureAndProcessSource(token, {
        originalText,
        subject: subject || null,
        topic: topic || null,
        source: source || null,
        tags: tags.trim() ? tags.split(',').map((tag) => tag.trim()).filter(Boolean) : null,
      })
      setLastSavedSource(result.source)
      onSourceCaptured?.(result.source)
      setOriginalText('')
      setSubject('')
      setTopic('')
      setSource('')
      setTags('')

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
          parts.push(`${result.needsReviewCount} ${result.needsReviewCount === 1 ? 'concept needs' : 'concepts need'} review.`)
        }
        setSuccess(parts.join(' '))
        if (result.aiUnavailable) {
          setFallbackNotice('Retrieval item generation is currently unavailable; you can generate items later from Review knowledge.')
        } else if (result.consentRequired) {
          setFallbackNotice('Retrieval item generation was skipped because external AI consent has not been granted.')
        } else if (result.processingError) {
          setFallbackNotice(`Retrieval item generation could not be completed: ${result.processingError}`)
        }
      } else if (result.consentRequired) {
        setFallbackNotice('Source saved. Automatic AI processing was skipped because external AI consent has not been granted.')
      } else if (result.aiUnavailable) {
        setFallbackNotice('Source saved. AI processing is currently unavailable; you can process this source later.')
      } else if (result.processingError) {
        setFallbackNotice(`Source saved, but automatic processing could not be completed: ${result.processingError}`)
      } else {
        setSuccess('Source saved.')
      }
    } catch (error) {
      setFormError(message(error))
    } finally {
      setSaving(false)
    }
  }

  return (
    <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
      <Box component="form" autoComplete="off" onSubmit={(event: FormEvent) => void submit(event)}>
        <Stack spacing={2}>
          <Box>
            <Typography component="h2" variant="h5">Capture learning notes</Typography>
            <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
              Paste or write notes from what you are studying — including multi-page material.
            </Typography>
          </Box>
          {formError && <Alert severity="error">{formError}</Alert>}
          {success && (
            <Alert
              severity="success"
              action={
                (generatedItemsCount > 0 && onPracticeNow) || (lastSavedSource && (onReviewSource || onOpenSources)) ? (
                  <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                    {generatedItemsCount > 0 && onPracticeNow && (
                      <Button size="small" color="inherit" onClick={onPracticeNow}>
                        Practice now
                      </Button>
                    )}
                    {lastSavedSource && onReviewSource && (
                      <Button size="small" color="inherit" onClick={() => onReviewSource(lastSavedSource)}>
                        Review knowledge
                      </Button>
                    )}
                    {lastSavedSource && onOpenSources && (
                      <Button size="small" color="inherit" onClick={onOpenSources}>
                        View in Sources
                      </Button>
                    )}
                  </Stack>
                ) : undefined
              }
            >
              {success}
            </Alert>
          )}
          {fallbackNotice && (
            <Alert
              severity="info"
              action={
                lastSavedSource && onOpenSources ? (
                  <Button size="small" color="inherit" onClick={onOpenSources}>
                    View in Sources
                  </Button>
                ) : undefined
              }
            >
              {fallbackNotice}
            </Alert>
          )}
          <TextField
            label="Original text"
            placeholder="Paste or write your learning notes here…"
            multiline
            minRows={6}
            maxRows={18}
            fullWidth
            disabled={saving}
            inputRef={originalTextInputRef}
            value={originalText}
            onChange={(event) => setOriginalText(event.target.value)}
          />
          <Collapse in={showOptionalDetails} unmountOnExit={false}>
            <Box
              sx={{
                display: 'grid',
                gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' },
                gap: 2,
                pt: 0.5,
              }}
            >
              <TextField label="Subject" disabled={saving} value={subject} onChange={(event) => setSubject(event.target.value)} />
              <TextField label="Topic" disabled={saving} value={topic} onChange={(event) => setTopic(event.target.value)} />
              <TextField label="Source" disabled={saving} value={source} onChange={(event) => setSource(event.target.value)} />
              <TextField label="Tags (comma-separated)" disabled={saving} value={tags} onChange={(event) => setTags(event.target.value)} />
            </Box>
          </Collapse>
          <Stack direction="row" spacing={1.5} sx={{ justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 1 }}>
            <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap', gap: 1 }}>
              <Button
                type="button"
                size="small"
                color="secondary"
                sx={{ minHeight: 44 }}
                onClick={() => setShowOptionalDetails((show) => !show)}
              >
                {showOptionalDetails ? 'Hide optional details' : 'Add optional details'}
              </Button>
              {extractionStatus?.enabled && (
                <Button
                  type="button"
                  size="small"
                  variant="outlined"
                  color="secondary"
                  sx={{ minHeight: 44 }}
                  onClick={() => setShowImageExtraction((open) => !open)}
                >
                  Extract from photos
                </Button>
              )}
            </Stack>
            <Button type="submit" variant="contained" disabled={saving} sx={{ minHeight: 44 }}>
              {saving ? 'Saving & processing…' : 'Save & process'}
            </Button>
          </Stack>
          {showImageExtraction && extractionStatus?.enabled && (
            <ImageExtractionFlow
              token={token}
              status={extractionStatus}
              subject={subject}
              topic={topic}
              hasExistingNotes={Boolean(originalText.trim())}
              onClose={() => setShowImageExtraction(false)}
              onMergeNotes={handleMergeExtractedNotes}
            />
          )}
        </Stack>
      </Box>
    </Paper>
  )
}
