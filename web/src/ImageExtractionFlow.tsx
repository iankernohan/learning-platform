import { useCallback, useEffect, useRef, useState } from 'react'
import type { ChangeEvent, DragEvent } from 'react'
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Divider,
  IconButton,
  LinearProgress,
  Stack,
  Tooltip,
  Typography,
} from '@mui/material'
import { alpha } from '@mui/material/styles'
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
  reviewed?: boolean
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

function ActionIcon({ kind }: { kind: 'up' | 'down' | 'rotate' | 'remove' }) {
  switch (kind) {
    case 'up':
      return (
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="m18 15-6-6-6 6" />
        </svg>
      )
    case 'down':
      return (
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="m6 9 6 6 6-6" />
        </svg>
      )
    case 'rotate':
      return (
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="M21 12a9 9 0 1 1-9-9c2.52 0 4.93 1 6.74 2.74L21 8" />
          <path d="M21 3v5h-5" />
        </svg>
      )
    case 'remove':
      return (
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="M3 6h18" />
          <path d="M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6" />
          <path d="M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2" />
        </svg>
      )
  }
}

function CloseIcon() {
  return (
    <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.1" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M18 6 6 18" />
      <path d="m6 6 12 12" />
    </svg>
  )
}

function UploadPhotoIcon() {
  return (
    <svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M14.5 4h-5L7 7H4a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V9a2 2 0 0 0-2-2h-3l-2.5-3z" />
      <circle cx="12" cy="13" r="3" />
    </svg>
  )
}

export function ImageExtractionFlow({
  token,
  status,
  subject,
  topic,
  hasExistingNotes = false,
  initialFiles,
  inDialog = false,
  requestCloseRef,
  onClose,
  onGrantConsent,
  onExtracted,
  onMergeNotes,
}: {
  token: string
  status: ImageTextExtractionStatus
  subject?: string
  topic?: string
  hasExistingNotes?: boolean
  initialFiles?: File[]
  inDialog?: boolean
  requestCloseRef?: { current: (() => void) | null }
  onClose: () => void
  onGrantConsent?: () => void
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
  const [isDragging, setIsDragging] = useState(false)
  const [confirmingDiscard, setConfirmingDiscard] = useState(false)
  const [confirmingRotateIndex, setConfirmingRotateIndex] = useState<number | null>(null)
  const [confirmingRetryPageId, setConfirmingRetryPageId] = useState<string | null>(null)

  const fileInputRef = useRef<HTMLInputElement | null>(null)
  const pagesRef = useRef<StagedImagePage[]>([])
  const abortControllerRef = useRef<AbortController | null>(null)
  const stoppedByUserRef = useRef(false)
  const retryControllersRef = useRef<Map<string, AbortController>>(new Map())
  const nextIdRef = useRef(1)
  const dragDepthRef = useRef(0)
  const initialFilesLoadedRef = useRef(false)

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
    setConfirmingDiscard(false)
    setConfirmingRotateIndex(null)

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

  useEffect(() => {
    if (initialFilesLoadedRef.current || !initialFiles?.length) return
    initialFilesLoadedRef.current = true
    addFiles(initialFiles)
  }, [addFiles, initialFiles])

  function handleFileInputChange(event: ChangeEvent<HTMLInputElement>) {
    if (event.target.files) {
      addFiles(event.target.files)
    }
    event.target.value = ''
  }

  function handleDragEnter(event: DragEvent<HTMLDivElement>) {
    event.preventDefault()
    if (extracting || viewStep !== 'staging') return
    dragDepthRef.current += 1
    setIsDragging(true)
  }

  function handleDragLeave(event: DragEvent<HTMLDivElement>) {
    event.preventDefault()
    dragDepthRef.current = Math.max(0, dragDepthRef.current - 1)
    if (dragDepthRef.current === 0) {
      setIsDragging(false)
    }
  }

  function handleDrop(event: DragEvent<HTMLDivElement>) {
    event.preventDefault()
    dragDepthRef.current = 0
    setIsDragging(false)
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

  const performCancel = useCallback(() => {
    abortControllerRef.current?.abort()
    for (const controller of retryControllersRef.current.values()) {
      controller.abort()
    }
    retryControllersRef.current.clear()
    for (const page of pagesRef.current) {
      revokeObjectUrl(page.previewUrl)
    }
    setPages([])
    setConfirmingDiscard(false)
    setConfirmingRotateIndex(null)
    setConfirmingRetryPageId(null)
    onClose()
  }, [onClose])

  const requestClose = useCallback(() => {
    if (pagesRef.current.length === 0) {
      performCancel()
      return
    }
    setConfirmingDiscard(true)
  }, [performCancel])

  useEffect(() => {
    if (!requestCloseRef) return
    requestCloseRef.current = requestClose
    return () => {
      if (requestCloseRef.current === requestClose) {
        requestCloseRef.current = null
      }
    }
  }, [requestClose, requestCloseRef])

  useEffect(() => {
    if (inDialog) return
    function handleWindowKeyDown(event: KeyboardEvent) {
      if (event.key !== 'Escape') return
      if (document.querySelectorAll('[role="dialog"]').length > 0) return
      event.preventDefault()
      requestClose()
    }

    window.addEventListener('keydown', handleWindowKeyDown)
    return () => window.removeEventListener('keydown', handleWindowKeyDown)
  }, [inDialog, requestClose])

  function movePage(index: number, delta: -1 | 1) {
    const targetIndex = index + delta
    if (targetIndex < 0 || targetIndex >= pages.length) return
    setExtractedHandoff(null)
    setConfirmingRotateIndex(null)
    setPages((current) => {
      const next = [...current]
      const [moved] = next.splice(index, 1)
      next.splice(targetIndex, 0, moved)
      return next
    })
  }

  function applyRotatePage(index: number) {
    setExtractedHandoff(null)
    setConfirmingRotateIndex(null)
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
              reviewed: false,
              retrying: false,
            }
          : page,
      ),
    )
  }

  function rotatePage(index: number) {
    const target = pages[index]
    if (!target) return
    const hasEditedExtractedText =
      target.editedMarkdown !== undefined &&
      target.editedMarkdown !== (target.result?.extractedMarkdown ?? '')
    if (hasEditedExtractedText) {
      setConfirmingRotateIndex(index)
      return
    }
    applyRotatePage(index)
  }

  function removePage(index: number) {
    const target = pages[index]
    if (target) {
      revokeObjectUrl(target.previewUrl)
    }
    setExtractedHandoff(null)
    setConfirmingRotateIndex(null)
    setPages((current) => current.filter((_, i) => i !== index))
  }

  function handleStopExtracting() {
    if (!extracting) return
    stoppedByUserRef.current = true
    abortControllerRef.current?.abort()
  }

  async function runExtraction() {
    if (pages.length === 0 || extracting) return

    const pagesToProcess = pages.filter((page) => page.status !== 'done')
    if (pagesToProcess.length === 0) {
      setActiveVerificationIndex(0)
      setViewStep('verification')
      return
    }

    setBatchError('')
    setBatchNotice('')
    setConsentRequiredError(false)
    setConfirmingDiscard(false)
    setConfirmingRotateIndex(null)
    setConfirmingRetryPageId(null)
    setExtractedHandoff(null)
    setExtracting(true)

    stoppedByUserRef.current = false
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
      if (page.status === 'done') continue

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
    for (const page of snapshot) {
      if (page.status === 'done' && page.result) {
        completedByPageId.set(page.id, page.result)
      }
    }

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
                    reviewed: false,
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
      const guidance = 'Grant consent in Settings or below, then try again — your staged pages are still here.'
      const detail = fatalErrorMessage.trim()
      setBatchError(
        detail
          ? `${/[.!?]$/.test(detail) ? detail : `${detail}.`} ${guidance}`
          : `External AI processing consent is required. ${guidance}`,
      )
    } else if (fatalErrorMessage) {
      setBatchError(fatalErrorMessage)
    } else if (stoppedByUserRef.current) {
      setBatchNotice('Extraction stopped. Your staged and completed pages were kept.')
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

    if (!controller.signal.aborted && !hitConsentRequired && !fatalErrorMessage && snapshot.length > 0) {
      if (handoff.length > 0) {
        setExtractedHandoff(handoff)
        onExtracted?.(handoff)
      }
      setActiveVerificationIndex(0)
      setViewStep('verification')
    }

    stoppedByUserRef.current = false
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
          reviewed: hasText ? true : page.reviewed,
          error: hasText ? undefined : page.error,
        }
      }),
    )
  }

  function requestRetryHigherAccuracy(pageId: string) {
    const target = pagesRef.current.find((page) => page.id === pageId)
    if (!target || target.retrying) return
    const hasEditedExtractedText =
      target.editedMarkdown !== undefined &&
      target.editedMarkdown !== (target.result?.extractedMarkdown ?? '')
    if (hasEditedExtractedText) {
      setConfirmingRetryPageId(pageId)
      return
    }
    void executeRetryHigherAccuracy(pageId)
  }

  async function executeRetryHigherAccuracy(pageId: string) {
    setConfirmingRetryPageId(null)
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

      const cleanRetry =
        result.warnings.length === 0 &&
        !result.hasIllegibleText &&
        !/\[illegible\]/i.test(result.extractedMarkdown)

      setPages((current) =>
        current.map((page) =>
          page.id === pageId
            ? {
                ...page,
                status: 'done',
                result,
                editedMarkdown: result.extractedMarkdown,
                reviewed: cleanRetry,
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
          const guidance = 'Grant consent in Settings or below, then try again — your staged pages are still here.'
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
    if (confirmingRetryPageId === pageId) {
      setConfirmingRetryPageId(null)
    }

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
    setConfirmingDiscard(false)
    setConfirmingRotateIndex(null)
    setConfirmingRetryPageId(null)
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
      reviewed: Boolean(page.reviewed),
      error: page.error,
    }
  })

  const doneCount = pages.filter((p) => p.status === 'done').length
  const failedCount = verificationPages.filter((p) => p.failed).length
  const pendingExtractionCount = pages.filter((p) => p.status !== 'done').length
  const verificationSummary =
    failedCount > 0
      ? doneCount > 0
        ? `Extracted text from ${doneCount} of ${pages.length} ${pages.length === 1 ? 'page' : 'pages'} (${failedCount} ${failedCount === 1 ? 'page' : 'pages'} failed).`
        : `Could not extract text from ${failedCount} of ${pages.length} ${pages.length === 1 ? 'page' : 'pages'}.`
      : extractedHandoff && doneCount > 0
        ? `Extracted text from ${doneCount} of ${pages.length} ${pages.length === 1 ? 'page' : 'pages'}.`
        : undefined

  if (viewStep === 'verification' && verificationPages.length > 0) {
    return (
      <ImageVerificationView
        pages={verificationPages}
        currentIndex={activeVerificationIndex}
        onSelectPage={(nextIndex) => {
          setConfirmingRetryPageId(null)
          setActiveVerificationIndex(nextIndex)
        }}
        onChangeMarkdown={handleChangeMarkdown}
        onRetryHigherAccuracy={requestRetryHigherAccuracy}
        onRemovePage={handleRemoveVerificationPage}
        onMerge={handleMerge}
        onBackToStaging={() => {
          setConfirmingDiscard(false)
          setConfirmingRetryPageId(null)
          setViewStep('staging')
        }}
        onCancel={requestClose}
        onGrantConsent={onGrantConsent}
        hasExistingNotes={hasExistingNotes}
        busy={extracting}
        inDialog={inDialog}
        summaryMessage={verificationSummary}
        batchError={batchError}
        consentRequiredError={consentRequiredError}
        discardConfirmation={
          confirmingDiscard
            ? {
                message: `Discard extracted notes from ${pages.length} ${pages.length === 1 ? 'page' : 'pages'}?`,
                onConfirm: performCancel,
                onCancel: () => setConfirmingDiscard(false),
              }
            : undefined
        }
        retryConfirmation={
          confirmingRetryPageId
            ? {
                message: 'Retrying with higher accuracy will overwrite your manual edits on this page.',
                onConfirm: () => void executeRetryHigherAccuracy(confirmingRetryPageId),
                onCancel: () => setConfirmingRetryPageId(null),
              }
            : undefined
        }
      />
    )
  }

  const processedCount = pages.filter((p) => p.status === 'done' || p.status === 'error').length
  const preprocessingIndex = pages.findIndex((p) => p.status === 'preprocessing')
  const extractingIndex = pages.findIndex((p) => p.status === 'extracting')
  const progressValue = pages.length > 0 ? Math.round((processedCount / pages.length) * 100) : 0
  const extractionLiveMessage = extracting
    ? preprocessingIndex >= 0
      ? `Preparing photo ${preprocessingIndex + 1} of ${pages.length}…`
      : extractingIndex >= 0
        ? `Extracting page ${extractingIndex + 1} of ${pages.length}…`
        : `Processed ${processedCount} of ${pages.length} ${pages.length === 1 ? 'page' : 'pages'}…`
    : ''

  return (
    <Box
      role="region"
      aria-label="Extract notes from photos"
      tabIndex={-1}
      onDragEnter={handleDragEnter}
      onDragOver={(event) => event.preventDefault()}
      onDragLeave={handleDragLeave}
      onDrop={handleDrop}
      sx={
        inDialog
          ? { p: 0 }
          : {
              p: { xs: 2, sm: 2.5 },
              border: 1,
              borderColor: 'divider',
              borderRadius: 2,
              bgcolor: 'surface.subtle',
            }
      }
    >
      <Stack spacing={2.5}>
        <Stack
          direction="row"
          spacing={1.5}
          sx={{ justifyContent: 'space-between', alignItems: 'flex-start' }}
        >
          <Box sx={{ flex: 1, minWidth: 0 }}>
            <Typography id={inDialog ? 'image-extraction-dialog-title' : undefined} component="h3" variant="h5">
              Stage note photos
            </Typography>
            <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
              Add up to {status.maxPagesPerBatch} photos via file picker, drag-and-drop, or paste. Location and camera metadata are removed before upload.
            </Typography>
          </Box>
          <Tooltip title="Close">
            <IconButton
              type="button"
              aria-label="Close"
              onClick={requestClose}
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
          </Tooltip>
        </Stack>

        {confirmingDiscard && (
          <Alert
            severity="warning"
            action={(
              <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                <Button size="small" color="inherit" sx={{ minHeight: 44 }} onClick={() => setConfirmingDiscard(false)}>
                  Keep photos
                </Button>
                <Button size="small" variant="contained" color="warning" sx={{ minHeight: 44 }} onClick={performCancel}>
                  Discard
                </Button>
              </Stack>
            )}
          >
            Discard {pages.length} staged {pages.length === 1 ? 'photo' : 'photos'}?
          </Alert>
        )}

        {confirmingRotateIndex !== null && pages[confirmingRotateIndex] && (
          <Alert
            severity="warning"
            action={(
              <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                <Button size="small" color="inherit" sx={{ minHeight: 44 }} onClick={() => setConfirmingRotateIndex(null)}>
                  Cancel
                </Button>
                <Button
                  size="small"
                  variant="contained"
                  color="warning"
                  sx={{ minHeight: 44 }}
                  onClick={() => applyRotatePage(confirmingRotateIndex)}
                >
                  Rotate &amp; clear edits
                </Button>
              </Stack>
            )}
          >
            Rotating Page {confirmingRotateIndex + 1} clears your edited text for that page so it can be re-extracted.
          </Alert>
        )}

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
          <Alert
            severity={consentRequiredError ? 'warning' : 'error'}
            action={
              consentRequiredError && onGrantConsent ? (
                <Button size="small" color="inherit" sx={{ minHeight: 44 }} onClick={onGrantConsent}>
                  Review &amp; grant consent
                </Button>
              ) : undefined
            }
          >
            {batchError}
          </Alert>
        )}
        {extractedHandoff && (
          <Alert severity={failedCount > 0 ? 'warning' : 'success'}>
            {failedCount > 0
              ? `Extracted text from ${extractedHandoff.length} of ${pages.length} ${pages.length === 1 ? 'page' : 'pages'} (${failedCount} ${failedCount === 1 ? 'page' : 'pages'} failed).`
              : `Extracted text from ${extractedHandoff.length} of ${pages.length} ${pages.length === 1 ? 'page' : 'pages'}.`}
          </Alert>
        )}

        {pages.length === 0 ? (
          <Box
            data-dragging={isDragging ? 'true' : 'false'}
            sx={{
              px: { xs: 2.5, sm: 3.5 },
              py: { xs: 4, sm: 4.5 },
              border: 1.5,
              borderStyle: 'dashed',
              borderColor: isDragging ? 'primary.main' : 'interactiveBorder.main',
              borderRadius: 3,
              bgcolor: (theme) =>
                isDragging
                  ? alpha(theme.palette.primary.main, theme.palette.mode === 'dark' ? 0.12 : 0.06)
                  : (theme.palette.surface?.subtle ?? theme.palette.action.hover),
              textAlign: 'center',
              transition: 'border-color 150ms ease, background-color 150ms ease',
            }}
          >
            <Stack spacing={2} sx={{ alignItems: 'center' }}>
              <Box
                aria-hidden="true"
                sx={{
                  width: 48,
                  height: 48,
                  borderRadius: 2,
                  display: 'inline-flex',
                  alignItems: 'center',
                  justifyContent: 'center',
                  bgcolor: 'background.paper',
                  border: 1,
                  borderColor: 'divider',
                  color: isDragging ? 'primary.main' : 'text.secondary',
                }}
              >
                <UploadPhotoIcon />
              </Box>
              <Typography
                variant="body2"
                color={isDragging ? 'primary.main' : 'text.secondary'}
                sx={{ maxWidth: '40ch' }}
              >
                {isDragging
                  ? 'Drop photos to stage them for text extraction'
                  : 'Drop photos here, paste from clipboard, or choose from your camera or library.'}
              </Typography>
              <Button
                type="button"
                variant="outlined"
                color="primary"
                sx={{ minHeight: 44, px: 2.5, bgcolor: 'background.paper' }}
                onClick={() => fileInputRef.current?.click()}
              >
                Add photos
              </Button>
            </Stack>
          </Box>
        ) : (
          <Stack
            spacing={1.5}
            sx={
              isDragging
                ? {
                    p: 1.25,
                    border: 1.5,
                    borderStyle: 'dashed',
                    borderColor: 'primary.main',
                    borderRadius: 3,
                    bgcolor: (theme) => alpha(theme.palette.primary.main, theme.palette.mode === 'dark' ? 0.08 : 0.04),
                  }
                : undefined
            }
          >
            {pages.map((page, index) => (
              <Box
                key={page.id}
                sx={{
                  p: { xs: 1.75, sm: 2 },
                  border: 1,
                  borderColor: page.status === 'error' ? 'error.main' : 'divider',
                  borderRadius: 3,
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
                        borderRadius: 2,
                        border: 1,
                        borderColor: 'divider',
                        bgcolor: 'surface.subtle',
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
                          decoding="async"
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
                        <Stack direction="row" spacing={0.75} sx={{ alignItems: 'center', mt: 0.25 }}>
                          <CircularProgress size={12} thickness={5} />
                          <Typography variant="caption" color="text.secondary" component="span">
                            Preparing image…
                          </Typography>
                        </Stack>
                      )}
                      {page.status === 'extracting' && (
                        <Stack direction="row" spacing={0.75} sx={{ alignItems: 'center', mt: 0.25 }}>
                          <CircularProgress size={12} thickness={5} />
                          <Typography variant="caption" color="primary.main" component="span">
                            Extracting text…
                          </Typography>
                        </Stack>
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

                  <Stack direction="row" spacing={0.75} sx={{ alignItems: 'center', justifyContent: 'flex-end', flexShrink: 0 }}>
                    {pages.length > 1 && (
                      <>
                        <Tooltip title="Move up">
                          <span>
                            <IconButton
                              type="button"
                              size="small"
                              color="default"
                              disabled={extracting || index === 0}
                              aria-label={`Move Page ${index + 1} up`}
                              sx={{ minHeight: 44, minWidth: 44, border: 1, borderColor: 'interactiveBorder.main', '&:hover': { borderColor: 'interactiveBorder.hover' } }}
                              onClick={() => movePage(index, -1)}
                            >
                              <ActionIcon kind="up" />
                            </IconButton>
                          </span>
                        </Tooltip>
                        <Tooltip title="Move down">
                          <span>
                            <IconButton
                              type="button"
                              size="small"
                              color="default"
                              disabled={extracting || index === pages.length - 1}
                              aria-label={`Move Page ${index + 1} down`}
                              sx={{ minHeight: 44, minWidth: 44, border: 1, borderColor: 'interactiveBorder.main', '&:hover': { borderColor: 'interactiveBorder.hover' } }}
                              onClick={() => movePage(index, 1)}
                            >
                              <ActionIcon kind="down" />
                            </IconButton>
                          </span>
                        </Tooltip>
                      </>
                    )}
                    <Tooltip title="Rotate 90°">
                      <span>
                        <IconButton
                          type="button"
                          size="small"
                          color="default"
                          disabled={extracting}
                          aria-label={`Rotate Page ${index + 1} 90 degrees`}
                          sx={{ minHeight: 44, minWidth: 44, border: 1, borderColor: 'interactiveBorder.main', '&:hover': { borderColor: 'interactiveBorder.hover' } }}
                          onClick={() => rotatePage(index)}
                        >
                          <ActionIcon kind="rotate" />
                        </IconButton>
                      </span>
                    </Tooltip>
                    <Tooltip title="Remove page">
                      <span>
                        <IconButton
                          type="button"
                          size="small"
                          color="error"
                          disabled={extracting}
                          aria-label={`Remove Page ${index + 1}`}
                          sx={{ minHeight: 44, minWidth: 44, border: 1, borderColor: 'interactiveBorder.main', '&:hover': { borderColor: 'interactiveBorder.hover' } }}
                          onClick={() => removePage(index)}
                        >
                          <ActionIcon kind="remove" />
                        </IconButton>
                      </span>
                    </Tooltip>
                  </Stack>
                </Stack>
              </Box>
            ))}
          </Stack>
        )}

        {extracting && (
          <Stack spacing={1} role="status" aria-live="polite">
            <Stack
              direction="row"
              spacing={1}
              sx={{ justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap' }}
            >
              <Typography variant="caption" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                {extractionLiveMessage}
              </Typography>
              <Button
                type="button"
                size="small"
                variant="outlined"
                color="secondary"
                sx={{ minHeight: 44 }}
                onClick={handleStopExtracting}
              >
                Stop extracting
              </Button>
            </Stack>
            <LinearProgress
              variant={processedCount > 0 ? 'determinate' : 'indeterminate'}
              value={processedCount > 0 ? progressValue : undefined}
              aria-label="Extraction progress"
            />
          </Stack>
        )}

        <Divider />

        <ProviderTransmissionNotice workflow="imageExtraction" />

        <Stack
          direction={{ xs: 'column', sm: 'row' }}
          spacing={1.25}
          sx={{ justifyContent: 'space-between', alignItems: { xs: 'stretch', sm: 'center' } }}
        >
          {pages.length > 0 ? (
            <Button
              type="button"
              variant="outlined"
              color="secondary"
              disabled={extracting || pages.length >= status.maxPagesPerBatch}
              sx={{ minHeight: 44, width: { xs: '100%', sm: 'auto' } }}
              onClick={() => fileInputRef.current?.click()}
            >
              Add more pages ({pages.length}/{status.maxPagesPerBatch})
            </Button>
          ) : (
            <Box sx={{ display: { xs: 'none', sm: 'block' } }} />
          )}
          <Stack
            direction={{ xs: 'column-reverse', sm: 'row' }}
            spacing={1}
            sx={{ alignItems: { xs: 'stretch', sm: 'center' } }}
          >
            {doneCount > 0 && (
              <Button
                type="button"
                variant={pendingExtractionCount === 0 ? 'contained' : 'outlined'}
                color={pendingExtractionCount === 0 ? 'primary' : 'secondary'}
                disabled={extracting}
                sx={{ minHeight: 44, width: { xs: '100%', sm: 'auto' } }}
                onClick={() => setViewStep('verification')}
              >
                Return to verification
              </Button>
            )}
            {(doneCount === 0 || pendingExtractionCount > 0) && (
              <Button
                type="button"
                variant="contained"
                disabled={extracting || pages.length === 0}
                sx={{ minHeight: 44, width: { xs: '100%', sm: 'auto' } }}
                onClick={() => void runExtraction()}
              >
                {extracting
                  ? 'Extracting text…'
                  : doneCount > 0
                    ? `Extract ${pendingExtractionCount} new ${pendingExtractionCount === 1 ? 'page' : 'pages'}`
                    : 'Extract text'}
              </Button>
            )}
          </Stack>
        </Stack>
      </Stack>
    </Box>
  )
}
