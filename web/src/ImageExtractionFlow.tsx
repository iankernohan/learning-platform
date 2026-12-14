import { useCallback, useEffect, useRef, useState } from 'react'
import type { ChangeEvent, DragEvent } from 'react'
import {
  Alert,
  Box,
  Button,
  Divider,
  LinearProgress,
  Stack,
  Typography,
} from '@mui/material'
import {
  ImagePreprocessingError,
  isSupportedImageFile,
  normalizeRotationDegrees,
  preprocessImageFile,
} from './imagePreprocessor'
import type { RotationDegrees } from './imagePreprocessor'
import {
  extractTextFromImage,
  ImageTextExtractionError,
} from './imageTextExtraction'
import type {
  ImageTextExtractionResult,
  ImageTextExtractionStatus,
} from './imageTextExtraction'
import { ProviderTransmissionNotice } from './ProviderTransmissionNotice'
import { ImageVerificationView } from './ImageVerificationView'
import type { MergeNotesMode, VerificationPage } from './ImageVerificationView'

export const MAX_EXTRACTION_CONCURRENCY = 2

export type StagedPageStatus =
  | 'staged'
  | 'preprocessing'
  | 'extracting'
  | 'done'
  | 'error'

export interface StagedImagePage {
  id: string
  file: File
  previewUrl: string
  rotationDegrees: RotationDegrees
  status: StagedPageStatus
  error?: string
  result?: ImageTextExtractionResult
  editedMarkdown?: string
  retrying?: boolean
}

export interface ExtractedPageHandoff {
  pageId: string
  pageNumber: number
  fileName: string
  previewUrl: string
  rotationDegrees: RotationDegrees
  result: ImageTextExtractionResult
}

function createObjectUrl(file: File): string {
  if (typeof URL.createObjectURL === 'function') {
    return URL.createObjectURL(file)
  }
  return ''
}

function revokeObjectUrl(url: string) {
  if (url && typeof URL.revokeObjectURL === 'function') {
    URL.revokeObjectURL(url)
  }
}

function formatError(error: unknown): string {
  if (error instanceof ImagePreprocessingError || error instanceof ImageTextExtractionError) {
    return error.message
  }
  if (error instanceof Error && error.message.trim()) {
    return error.message
  }
  return 'Could not extract text from this page. Please try again.'
}

export function ImageExtractionFlow({
  token,
  status,
  subject,
  topic,
  hasExistingNotes = false,
  onClose,
  onExtracted,
  onMergeNotes,
}: {
  token: string
  status: ImageTextExtractionStatus
  subject?: string
  topic?: string
  hasExistingNotes?: boolean
  onClose: () => void
  onExtracted?: (pages: ExtractedPageHandoff[]) => void
  onMergeNotes?: (markdown: string, mode: MergeNotesMode) => void
}) {
  const [pages, setPages] = useState<StagedImagePage[]>([])
  const [batchNotice, setBatchNotice] = useState('')
  const [batchError, setBatchError] = useState('')
  const [consentRequiredError, setConsentRequiredError] = useState(false)
  const [extracting, setExtracting] = useState(false)
  const [extractedHandoff, setExtractedHandoff] = useState<ExtractedPageHandoff[] | null>(null)
  const [viewStep, setViewStep] = useState<'staging' | 'verification'>('staging')
  const [activeVerificationIndex, setActiveVerificationIndex] = useState(0)

  const fileInputRef = useRef<HTMLInputElement | null>(null)
  const pagesRef = useRef<StagedImagePage[]>([])
  const abortControllerRef = useRef<AbortController | null>(null)
  const retryControllersRef = useRef<Map<string, AbortController>>(new Map())
  const nextIdRef = useRef(1)

  useEffect(() => {
    pagesRef.current = pages
  }, [pages])

  useEffect(() => {
    const retryControllers = retryControllersRef.current
    return () => {
      abortControllerRef.current?.abort()
      for (const controller of retryControllers.values()) {
        controller.abort()
      }
      retryControllers.clear()
      for (const page of pagesRef.current) {
        revokeObjectUrl(page.previewUrl)
      }
    }
  }, [])

  const addFiles = useCallback((incoming: FileList | File[]) => {
    const fileArray = Array.from(incoming)
    if (fileArray.length === 0) return

    setBatchNotice('')
    setBatchError('')
    setConsentRequiredError(false)
    setExtractedHandoff(null)

    const validFiles: File[] = []
    let unsupportedCount = 0
    for (const file of fileArray) {
      if (isSupportedImageFile(file)) {
        validFiles.push(file)
      } else {
        unsupportedCount += 1
      }
    }

    if (unsupportedCount > 0 && validFiles.length === 0) {
      setBatchError('Only non-empty image files (JPEG, PNG, WebP, or camera photos) can be staged.')
      return
    }

    const currentCount = pagesRef.current.length
    const remainingSlots = Math.max(0, status.maxPagesPerBatch - currentCount)

    if (remainingSlots === 0) {
      setBatchNotice(
        `You can stage up to ${status.maxPagesPerBatch} ${status.maxPagesPerBatch === 1 ? 'page' : 'pages'} per batch. Remove a page before adding more.`,
      )
      return
    }

    const accepted = validFiles.slice(0, remainingSlots)
    const droppedForLimit = validFiles.length - accepted.length

    const notices: string[] = []
    if (unsupportedCount > 0) {
      notices.push(`${unsupportedCount} unsupported or empty ${unsupportedCount === 1 ? 'file was' : 'files were'} skipped.`)
    }
    if (droppedForLimit > 0) {
      notices.push(
        `You can stage up to ${status.maxPagesPerBatch} ${status.maxPagesPerBatch === 1 ? 'page' : 'pages'} per batch. ${droppedForLimit} extra ${droppedForLimit === 1 ? 'image was' : 'images were'} not added.`,
      )
    }
    if (notices.length > 0) {
      setBatchNotice(notices.join(' '))
    }

    const newPages: StagedImagePage[] = accepted.map((file) => {
      const id = `staged-page-${nextIdRef.current++}`
      return {
        id,
        file,
        previewUrl: createObjectUrl(file),
        rotationDegrees: 0,
        status: 'staged',
      }
    })

    setPages((current) => [...current, ...newPages])
  }, [status.maxPagesPerBatch])

  function handleFileInputChange(event: ChangeEvent<HTMLInputElement>) {
    if (event.target.files) {
      addFiles(event.target.files)
    }
    event.target.value = ''
  }

  function handleDrop(event: DragEvent<HTMLDivElement>) {
    event.preventDefault()
    if (extracting || viewStep !== 'staging') return
    if (event.dataTransfer?.files?.length) {
      addFiles(event.dataTransfer.files)
    }
  }

  useEffect(() => {
    function handleWindowPaste(event: ClipboardEvent) {
      if (extracting || viewStep !== 'staging') return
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
        addFiles(imageFiles)
      }
    }

    window.addEventListener('paste', handleWindowPaste)
    return () => window.removeEventListener('paste', handleWindowPaste)
  }, [addFiles, extracting, viewStep])

  function movePage(index: number, delta: -1 | 1) {
    const targetIndex = index + delta
    if (targetIndex < 0 || targetIndex >= pages.length) return
    setExtractedHandoff(null)
    setPages((current) => {
      const next = [...current]
      const [moved] = next.splice(index, 1)
      next.splice(targetIndex, 0, moved)
      return next
    })
  }

  function rotatePage(index: number) {
    setExtractedHandoff(null)
    setPages((current) =>
      current.map((page, i) =>
        i === index
          ? {
              ...page,
              rotationDegrees: normalizeRotationDegrees(page.rotationDegrees + 90),
              status: 'staged',
              error: undefined,
              result: undefined,
              editedMarkdown: undefined,
              retrying: false,
            }
          : page,
      ),
    )
  }

  function removePage(index: number) {
    const target = pages[index]
    if (target) {
      revokeObjectUrl(target.previewUrl)
    }
    setExtractedHandoff(null)
    setPages((current) => current.filter((_, i) => i !== index))
  }

  function handleCancel() {
    abortControllerRef.current?.abort()
    for (const controller of retryControllersRef.current.values()) {
      controller.abort()
    }
    retryControllersRef.current.clear()
    for (const page of pagesRef.current) {
      revokeObjectUrl(page.previewUrl)
    }
    setPages([])
    onClose()
  }

  async function runExtraction() {
    if (pages.length === 0 || extracting) return

    setBatchError('')
    setBatchNotice('')
    setConsentRequiredError(false)
    setExtractedHandoff(null)
    setExtracting(true)

    const controller = new AbortController()
    abortControllerRef.current = controller

    const snapshot = [...pages]
    const preprocessedQueue: Array<{
      index: number
      page: StagedImagePage
      blob: Blob
      fileName: string
    }> = []

    // Preprocess sequentially to avoid exhausting mobile Safari canvas memory.
    for (let index = 0; index < snapshot.length; index += 1) {
      if (controller.signal.aborted) break
      const page = snapshot[index]
      setPages((current) =>
        current.map((item) =>
          item.id === page.id ? { ...item, status: 'preprocessing', error: undefined } : item,
        ),
      )

      try {
        const processed = await preprocessImageFile(page.file, {
          rotationDegrees: page.rotationDegrees,
          maxImageBytes: status.maxImageBytes,
          allowedMimeTypes: status.allowedMimeTypes,
        })
        preprocessedQueue.push({
          index,
          page,
          blob: processed.blob,
          fileName: processed.fileName,
        })
      } catch (error) {
        const errorMessage = formatError(error)
        setPages((current) =>
          current.map((item) =>
            item.id === page.id ? { ...item, status: 'error', error: errorMessage } : item,
          ),
        )
      }
    }

    const completedByPageId = new Map<string, ImageTextExtractionResult>()
    let queueCursor = 0
    let fatalErrorMessage = ''
    let hitConsentRequired = false

    async function worker() {
      while (true) {
        if (controller.signal.aborted) return
        const currentIndex = queueCursor
        queueCursor += 1
        if (currentIndex >= preprocessedQueue.length) return

        const item = preprocessedQueue[currentIndex]
        setPages((current) =>
          current.map((p) =>
            p.id === item.page.id ? { ...p, status: 'extracting', error: undefined } : p,
          ),
        )

        try {
          const result = await extractTextFromImage(token, {
            file: item.blob,
            fileName: item.fileName,
            subject,
            topic,
            signal: controller.signal,
          })
          completedByPageId.set(item.page.id, result)
          setPages((current) =>
            current.map((p) =>
              p.id === item.page.id
                ? {
                    ...p,
                    status: 'done',
                    result,
                    editedMarkdown: result.extractedMarkdown,
                    error: undefined,
                  }
                : p,
            ),
          )
        } catch (error) {
          if (error instanceof ImageTextExtractionError) {
            if (error.code === 'aborted') {
              setPages((current) =>
                current.map((p) =>
                  p.id === item.page.id && p.status === 'extracting'
                    ? { ...p, status: 'staged' }
                    : p,
                ),
              )
              return
            }
            if (error.code === 'consent_required') {
              hitConsentRequired = true
              fatalErrorMessage = error.message
              controller.abort()
              setPages((current) =>
                current.map((p) =>
                  p.id === item.page.id ? { ...p, status: 'staged', error: undefined } : p,
                ),
              )
              return
            }
            if (error.code === 'unavailable' || error.code === 'unauthorized') {
              fatalErrorMessage = error.message
              controller.abort()
              setPages((current) =>
                current.map((p) =>
                  p.id === item.page.id ? { ...p, status: 'staged', error: undefined } : p,
                ),
              )
              return
            }
          }

          const errorMessage = formatError(error)
          setPages((current) =>
            current.map((p) =>
              p.id === item.page.id ? { ...p, status: 'error', error: errorMessage } : p,
            ),
          )
        }
      }
    }

    const workerCount = Math.min(MAX_EXTRACTION_CONCURRENCY, preprocessedQueue.length)
    await Promise.all(Array.from({ length: workerCount }, () => worker()))

    setPages((current) =>
      current.map((p) =>
        p.status === 'preprocessing' || p.status === 'extracting'
          ? { ...p, status: 'staged', error: undefined }
          : p,
      ),
    )

    if (hitConsentRequired) {
      setConsentRequiredError(true)
      const guidance = 'Grant consent in Settings, then try again — your staged pages are still here.'
      const detail = fatalErrorMessage.trim()
      setBatchError(
        detail
          ? `${/[.!?]$/.test(detail) ? detail : `${detail}.`} ${guidance}`
          : `External AI processing consent is required. ${guidance}`,
      )
    } else if (fatalErrorMessage) {
      setBatchError(fatalErrorMessage)
    }

    const handoff: ExtractedPageHandoff[] = snapshot
      .map((page, index) => {
        const result = completedByPageId.get(page.id)
        if (!result) return null
        return {
          pageId: page.id,
          pageNumber: index + 1,
          fileName: page.file.name,
          previewUrl: page.previewUrl,
          rotationDegrees: page.rotationDegrees,
          result,
        }
      })
      .filter((item): item is ExtractedPageHandoff => item !== null)

    if (!hitConsentRequired && !fatalErrorMessage && snapshot.length > 0) {
      if (handoff.length > 0) {
        setExtractedHandoff(handoff)
        onExtracted?.(handoff)
      }
      setActiveVerificationIndex(0)
      setViewStep('verification')
    }

    abortControllerRef.current = null
    setExtracting(false)
  }

  function handleChangeMarkdown(pageId: string, markdown: string) {
    setPages((current) =>
      current.map((page) => {
        if (page.id !== pageId) return page
        const hasText = markdown.trim().length > 0
        return {
          ...page,
          editedMarkdown: markdown,
          status: page.status === 'error' && hasText ? 'done' : page.status,
          error: hasText ? undefined : page.error,
        }
      }),
    )
  }

  async function handleRetryHigherAccuracy(pageId: string) {
    const target = pagesRef.current.find((page) => page.id === pageId)
    if (!target || target.retrying) return

    retryControllersRef.current.get(pageId)?.abort()
    const controller = new AbortController()
    retryControllersRef.current.set(pageId, controller)

    setBatchError('')
    setConsentRequiredError(false)
    setPages((current) =>
      current.map((page) =>
        page.id === pageId ? { ...page, retrying: true, error: undefined } : page,
      ),
    )

    try {
      const processed = await preprocessImageFile(target.file, {
        rotationDegrees: target.rotationDegrees,
        maxImageBytes: status.maxImageBytes,
        allowedMimeTypes: status.allowedMimeTypes,
      })

      if (controller.signal.aborted) return

      const result = await extractTextFromImage(token, {
        file: processed.blob,
        fileName: processed.fileName,
        subject,
        topic,
        highAccuracy: true,
        signal: controller.signal,
      })

      setPages((current) =>
        current.map((page) =>
          page.id === pageId
            ? {
                ...page,
                status: 'done',
                result,
                editedMarkdown: result.extractedMarkdown,
                error: undefined,
                retrying: false,
              }
            : page,
        ),
      )
    } catch (error) {
      if (error instanceof ImageTextExtractionError) {
        if (error.code === 'aborted') {
          setPages((current) =>
            current.map((page) =>
              page.id === pageId ? { ...page, retrying: false } : page,
            ),
          )
          return
        }
        if (error.code === 'consent_required') {
          setConsentRequiredError(true)
          const guidance = 'Grant consent in Settings, then try again — your staged pages are still here.'
          const detail = error.message.trim()
          setBatchError(
            detail
              ? `${/[.!?]$/.test(detail) ? detail : `${detail}.`} ${guidance}`
              : `External AI processing consent is required. ${guidance}`,
          )
          setPages((current) =>
            current.map((page) =>
              page.id === pageId ? { ...page, retrying: false } : page,
            ),
          )
          return
        }
        if (error.code === 'unavailable' || error.code === 'unauthorized') {
          setBatchError(error.message)
          setPages((current) =>
            current.map((page) =>
              page.id === pageId ? { ...page, retrying: false } : page,
            ),
          )
          return
        }
      }

      const errorMessage = formatError(error)
      setPages((current) =>
        current.map((page) => {
          if (page.id !== pageId) return page
          const existingText = (page.editedMarkdown ?? page.result?.extractedMarkdown ?? '').trim()
          return {
            ...page,
            status: existingText.length > 0 ? 'done' : 'error',
            error: errorMessage,
            retrying: false,
          }
        }),
      )
    } finally {
      if (retryControllersRef.current.get(pageId) === controller) {
        retryControllersRef.current.delete(pageId)
      }
    }
  }

  function handleRemoveVerificationPage(pageId: string) {
    retryControllersRef.current.get(pageId)?.abort()
    retryControllersRef.current.delete(pageId)

    const targetIndex = pagesRef.current.findIndex((page) => page.id === pageId)
    if (targetIndex < 0) return

    const target = pagesRef.current[targetIndex]
    if (target) {
      revokeObjectUrl(target.previewUrl)
    }

    const nextLength = pagesRef.current.length - 1
    setPages((current) => current.filter((page) => page.id !== pageId))

    if (nextLength <= 0) {
      setExtractedHandoff(null)
      setActiveVerificationIndex(0)
      setViewStep('staging')
      return
    }

    setActiveVerificationIndex((current) => Math.min(current, nextLength - 1))
  }

  function handleMerge(mode: MergeNotesMode) {
    const mergedMarkdown = pagesRef.current
      .map((page) => (page.editedMarkdown ?? page.result?.extractedMarkdown ?? '').trim())
      .filter((text) => text.length > 0)
      .join('\n\n')

    for (const controller of retryControllersRef.current.values()) {
      controller.abort()
    }
    retryControllersRef.current.clear()

    for (const page of pagesRef.current) {
      revokeObjectUrl(page.previewUrl)
    }
    setPages([])
    setExtractedHandoff(null)
    setViewStep('staging')
    setActiveVerificationIndex(0)

    if (mergedMarkdown) {
      onMergeNotes?.(mergedMarkdown, mode)
    } else {
      onClose()
    }
  }

  const verificationPages: VerificationPage[] = pages.map((page) => {
    const currentMarkdown = page.editedMarkdown ?? page.result?.extractedMarkdown ?? ''
    const hadLiteralIllegible = /\[illegible\]/i.test(page.result?.extractedMarkdown ?? '')
    const hasIllegibleInCurrent = /\[illegible\]/i.test(currentMarkdown)
    const hasIllegibleText =
      hasIllegibleInCurrent ||
      (Boolean(page.result?.hasIllegibleText) &&
        !hadLiteralIllegible &&
        currentMarkdown === (page.result?.extractedMarkdown ?? ''))

    return {
      id: page.id,
      fileName: page.file.name,
      previewUrl: page.previewUrl,
      rotationDegrees: page.rotationDegrees,
      extractedMarkdown: currentMarkdown,
      warnings: page.result?.warnings ?? [],
      hasIllegibleText,
      failed: page.status === 'error' && currentMarkdown.trim().length === 0,
      retrying: Boolean(page.retrying),
      error: page.error,
    }
  })

  const doneCount = pages.filter((p) => p.status === 'done').length
  const verificationSummary =
    extractedHandoff && doneCount > 0
      ? `Extracted text from ${doneCount} of ${pages.length} ${pages.length === 1 ? 'page' : 'pages'}.`
      : undefined

  if (viewStep === 'verification' && verificationPages.length > 0) {
    return (
      <ImageVerificationView
        pages={verificationPages}
        currentIndex={activeVerificationIndex}
        onSelectPage={setActiveVerificationIndex}
        onChangeMarkdown={handleChangeMarkdown}
        onRetryHigherAccuracy={(pageId) => void handleRetryHigherAccuracy(pageId)}
        onRemovePage={handleRemoveVerificationPage}
        onMerge={handleMerge}
        onBackToStaging={() => setViewStep('staging')}
        onCancel={handleCancel}
        hasExistingNotes={hasExistingNotes}
        busy={extracting}
        summaryMessage={verificationSummary}
        batchError={batchError}
        consentRequiredError={consentRequiredError}
      />
    )
  }

  const processedCount = pages.filter((p) => p.status === 'done' || p.status === 'error').length
  const progressValue = pages.length > 0 ? Math.round((processedCount / pages.length) * 100) : 0

  return (
    <Box
      role="region"
      aria-label="Extract notes from photos"
      tabIndex={-1}
      onDragOver={(event) => event.preventDefault()}
      onDrop={handleDrop}
      sx={{
        p: { xs: 2, sm: 2.5 },
        border: 1,
        borderColor: 'divider',
        borderRadius: 2,
        bgcolor: 'background.default',
      }}
    >
      <Stack spacing={2}>
        <Stack
          direction="row"
          spacing={1.5}
          sx={{ justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap' }}
        >
          <Box>
            <Typography component="h3" variant="h6">
              Stage note photos
            </Typography>
            <Typography variant="body2" color="text.secondary">
              Add up to {status.maxPagesPerBatch} photos via file picker, drag-and-drop, or paste. EXIF/GPS metadata is stripped before upload.
            </Typography>
          </Box>
          <Button
            type="button"
            variant="outlined"
            color="secondary"
            sx={{ minHeight: 44 }}
            onClick={handleCancel}
          >
            Close
          </Button>
        </Stack>

        <input
          ref={fileInputRef}
          type="file"
          accept="image/*"
          multiple
          hidden
          data-testid="image-extraction-file-input"
          onChange={handleFileInputChange}
        />

        {batchNotice && <Alert severity="warning">{batchNotice}</Alert>}
        {batchError && (
          <Alert severity={consentRequiredError ? 'warning' : 'error'}>
            {batchError}
          </Alert>
        )}
        {extractedHandoff && (
          <Alert severity="success">
            Extracted text from {extractedHandoff.length} of {pages.length} {pages.length === 1 ? 'page' : 'pages'}.
          </Alert>
        )}

        {pages.length === 0 ? (
          <Box
            sx={{
              p: 3,
              border: 1,
              borderStyle: 'dashed',
              borderColor: 'divider',
              borderRadius: 2,
              bgcolor: 'background.paper',
              textAlign: 'center',
            }}
          >
            <Stack spacing={1.5} sx={{ alignItems: 'center' }}>
              <Typography variant="body2" color="text.secondary">
                Drop photos here, paste from clipboard, or choose from your camera or library.
              </Typography>
              <Button
                type="button"
                variant="outlined"
                sx={{ minHeight: 44 }}
                onClick={() => fileInputRef.current?.click()}
              >
                Add photos
              </Button>
            </Stack>
          </Box>
        ) : (
          <Stack spacing={1.5}>
            {pages.map((page, index) => (
              <Box
                key={page.id}
                sx={{
                  p: 1.5,
                  border: 1,
                  borderColor: page.status === 'error' ? 'error.main' : 'divider',
                  borderRadius: 2,
                  bgcolor: 'background.paper',
                }}
              >
                <Stack
                  direction={{ xs: 'column', sm: 'row' }}
                  spacing={1.5}
                  sx={{ alignItems: { xs: 'stretch', sm: 'center' }, justifyContent: 'space-between' }}
                >
                  <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', minWidth: 0, flex: 1 }}>
                    <Box
                      sx={{
                        width: 64,
                        height: 64,
                        flexShrink: 0,
                        borderRadius: 1.5,
                        border: 1,
                        borderColor: 'divider',
                        bgcolor: 'background.default',
                        overflow: 'hidden',
                        display: 'flex',
                        alignItems: 'center',
                        justifyContent: 'center',
                      }}
                    >
                      {page.previewUrl ? (
                        <Box
                          component="img"
                          src={page.previewUrl}
                          alt={`Page ${index + 1}: ${page.file.name}`}
                          sx={{
                            width: '100%',
                            height: '100%',
                            objectFit: 'cover',
                            transform: `rotate(${page.rotationDegrees}deg)`,
                            transition: 'transform 150ms ease',
                          }}
                        />
                      ) : (
                        <Typography variant="caption" color="text.secondary">
                          P{index + 1}
                        </Typography>
                      )}
                    </Box>
                    <Box sx={{ minWidth: 0, flex: 1 }}>
                      <Typography variant="body2" sx={{ fontWeight: 600 }}>
                        Page {index + 1}
                      </Typography>
                      <Typography variant="caption" color="text.secondary" noWrap component="p" sx={{ m: 0 }}>
                        {page.file.name}
                        {page.rotationDegrees !== 0 ? ` · Rotated ${page.rotationDegrees}°` : ''}
                      </Typography>
                      {page.status === 'preprocessing' && (
                        <Typography variant="caption" color="text.secondary" component="p" sx={{ m: 0 }}>
                          Preparing image…
                        </Typography>
                      )}
                      {page.status === 'extracting' && (
                        <Typography variant="caption" color="primary.main" component="p" sx={{ m: 0 }}>
                          Extracting text…
                        </Typography>
                      )}
                      {page.status === 'done' && (
                        <Typography variant="caption" color="success.main" component="p" sx={{ m: 0 }}>
                          Extracted
                        </Typography>
                      )}
                      {page.status === 'error' && page.error && (
                        <Typography variant="caption" color="error.main" component="p" sx={{ m: 0 }}>
                          {page.error}
                        </Typography>
                      )}
                    </Box>
                  </Stack>

                  <Stack direction="row" spacing={0.75} sx={{ flexWrap: 'wrap', gap: 0.75 }}>
                    <Button
                      type="button"
                      size="small"
                      variant="outlined"
                      color="secondary"
                      disabled={extracting || index === 0}
                      aria-label={`Move Page ${index + 1} up`}
                      sx={{ minHeight: 44, minWidth: 44 }}
                      onClick={() => movePage(index, -1)}
                    >
                      Move up
                    </Button>
                    <Button
                      type="button"
                      size="small"
                      variant="outlined"
                      color="secondary"
                      disabled={extracting || index === pages.length - 1}
                      aria-label={`Move Page ${index + 1} down`}
                      sx={{ minHeight: 44, minWidth: 44 }}
                      onClick={() => movePage(index, 1)}
                    >
                      Move down
                    </Button>
                    <Button
                      type="button"
                      size="small"
                      variant="outlined"
                      color="secondary"
                      disabled={extracting}
                      aria-label={`Rotate Page ${index + 1} 90 degrees`}
                      sx={{ minHeight: 44, minWidth: 44 }}
                      onClick={() => rotatePage(index)}
                    >
                      Rotate 90°
                    </Button>
                    <Button
                      type="button"
                      size="small"
                      variant="outlined"
                      color="error"
                      disabled={extracting}
                      aria-label={`Remove Page ${index + 1}`}
                      sx={{ minHeight: 44, minWidth: 44 }}
                      onClick={() => removePage(index)}
                    >
                      Remove
                    </Button>
                  </Stack>
                </Stack>
              </Box>
            ))}
          </Stack>
        )}

        {extracting && (
          <Box>
            <LinearProgress variant="determinate" value={progressValue} aria-label="Extraction progress" />
          </Box>
        )}

        <Divider />

        <ProviderTransmissionNotice workflow="imageExtraction" />

        <Stack
          direction="row"
          spacing={1.5}
          sx={{ justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 1 }}
        >
          <Button
            type="button"
            variant="outlined"
            color="secondary"
            disabled={extracting || pages.length >= status.maxPagesPerBatch}
            sx={{ minHeight: 44 }}
            onClick={() => fileInputRef.current?.click()}
          >
            Add more pages ({pages.length}/{status.maxPagesPerBatch})
          </Button>
          <Button
            type="button"
            variant="contained"
            disabled={extracting || pages.length === 0}
            sx={{ minHeight: 44 }}
            onClick={() => void runExtraction()}
          >
            {extracting ? 'Extracting text…' : 'Extract text'}
          </Button>
        </Stack>
      </Stack>
    </Box>
  )
}
