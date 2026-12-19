// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { CaptureCard } from './CaptureCard'
import { clearCaptureDrafts } from './captureDraft'

import * as preprocessor from './imagePreprocessor'
import * as extractionApi from './imageTextExtraction'

const fetchMock = vi.fn()

const jsonResponse = (data: unknown, status = 200) => ({
  ok: status >= 200 && status < 300,
  status,
  json: async () => data,
})

let urlCounter = 1
const createObjectUrlSpy = vi.fn(() => `blob:capture-preview-${urlCounter++}`)
const revokeObjectUrlSpy = vi.fn()

beforeEach(() => {
  vi.resetAllMocks()
  window.sessionStorage.clear()
  clearCaptureDrafts()
  urlCounter = 1
  createObjectUrlSpy.mockClear()
  revokeObjectUrlSpy.mockClear()
  vi.stubGlobal('fetch', fetchMock)
  vi.stubGlobal('URL', {
    createObjectURL: createObjectUrlSpy,
    revokeObjectURL: revokeObjectUrlSpy,
  })
})

afterEach(() => {
  cleanup()
  window.sessionStorage.clear()
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('CaptureCard image extraction and workspace improvements', () => {
  it('hides Extract from photos when status returns enabled: false', async () => {
    fetchMock.mockResolvedValueOnce(jsonResponse({
      enabled: false,
      maxImageBytes: 4194304,
      maxPagesPerBatch: 8,
      allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
    }))

    render(<CaptureCard token="access-token" />)

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith('/api/v1/image-text-extraction/status', expect.anything())
    })
    expect(screen.queryByRole('button', { name: 'Extract from photos' })).toBeNull()
  })

  it('hides Extract from photos silently when status request fails', async () => {
    fetchMock.mockRejectedValueOnce(new Error('Network down'))

    render(<CaptureCard token="access-token" />)

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledTimes(1)
    })
    expect(screen.queryByRole('button', { name: 'Extract from photos' })).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('opens photo extraction in a dedicated dialog and closes cleanly when empty', async () => {
    fetchMock.mockResolvedValueOnce(jsonResponse({
      enabled: true,
      maxImageBytes: 4194304,
      maxPagesPerBatch: 5,
      allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
    }))

    render(<CaptureCard token="access-token" />)

    const trigger = await screen.findByRole('button', { name: 'Extract from photos' })
    expect(trigger.getAttribute('aria-expanded')).toBe('false')

    fireEvent.click(trigger)
    expect(await screen.findByRole('dialog')).toBeTruthy()
    expect(await screen.findByRole('region', { name: 'Extract notes from photos' })).toBeTruthy()
    expect(screen.getByText(/Add up to 5 photos/)).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Close' }))
    await waitFor(() => {
      expect(screen.queryByRole('region', { name: 'Extract notes from photos' })).toBeNull()
    })
  })

  it('inserts verified pages in order into empty Study notes, revokes object URLs, and submits via Save & process', async () => {
    fetchMock
      .mockResolvedValueOnce(jsonResponse({
        enabled: true,
        maxImageBytes: 4194304,
        maxPagesPerBatch: 5,
        allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
      }))
      .mockResolvedValueOnce(jsonResponse({
        source: {
          id: 'src-1',
          originalText: '# Page 1\n\n# Page 2',
          subject: null,
          topic: null,
          source: null,
          tags: [],
          createdAt: '2026-12-13T00:00:00Z',
          processingStatus: 'Processed',
        },
        extracted: true,
        itemsGenerated: 2,
        needsReviewCount: 0,
      }))

    vi.spyOn(preprocessor, 'preprocessImageFile').mockImplementation(async (file) => ({
      blob: new Blob([new Uint8Array([1, 2])], { type: 'image/jpeg' }),
      fileName: file.name,
      mimeType: 'image/jpeg',
      width: 800,
      height: 600,
      originalWidth: 800,
      originalHeight: 600,
    }))

    vi.spyOn(extractionApi, 'extractTextFromImage')
      .mockResolvedValueOnce({
        extractedMarkdown: '# Page 1',
        warnings: [],
        hasIllegibleText: false,
      })
      .mockResolvedValueOnce({
        extractedMarkdown: '# Page 2',
        warnings: [],
        hasIllegibleText: false,
      })

    render(<CaptureCard token="access-token" />)

    fireEvent.click(await screen.findByRole('button', { name: 'Extract from photos' }))
    const fileInput = screen.getByTestId('image-extraction-file-input') as HTMLInputElement
    fireEvent.change(fileInput, {
      target: {
        files: [
          new File([new Uint8Array([1])], 'p1.jpg', { type: 'image/jpeg' }),
          new File([new Uint8Array([2])], 'p2.jpg', { type: 'image/jpeg' }),
        ],
      },
    })

    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))
    expect(await screen.findByRole('region', { name: 'Verify extracted notes' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Insert into notes' }))

    await waitFor(() => {
      expect(screen.queryByRole('dialog')).toBeNull()
    })
    const studyNotesBox = screen.getByLabelText('Study notes') as HTMLTextAreaElement
    expect(studyNotesBox.value).toBe('# Page 1\n\n# Page 2')
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:capture-preview-1')
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:capture-preview-2')

    fireEvent.click(screen.getByRole('button', { name: 'Save & process' }))
    expect(await screen.findByText(/Source saved and knowledge extracted\./)).toBeTruthy()

    // Dismissing confirmation card clears it cleanly
    fireEvent.click(screen.getByRole('button', { name: 'Dismiss confirmation' }))
    expect(screen.queryByText(/Source saved and knowledge extracted\./)).toBeNull()
  })

  it('appends verified pages, supports Undo replace, and confirms before discarding on Cancel', async () => {
    fetchMock.mockResolvedValueOnce(jsonResponse({
      enabled: true,
      maxImageBytes: 4194304,
      maxPagesPerBatch: 5,
      allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
    }))

    vi.spyOn(preprocessor, 'preprocessImageFile').mockImplementation(async (file) => ({
      blob: new Blob([new Uint8Array([1, 2])], { type: 'image/jpeg' }),
      fileName: file.name,
      mimeType: 'image/jpeg',
      width: 800,
      height: 600,
      originalWidth: 800,
      originalHeight: 600,
    }))

    vi.spyOn(extractionApi, 'extractTextFromImage')
      .mockResolvedValueOnce({
        extractedMarkdown: 'Appended page notes',
        warnings: [],
        hasIllegibleText: false,
      })
      .mockResolvedValueOnce({
        extractedMarkdown: 'Replaced page notes',
        warnings: [],
        hasIllegibleText: false,
      })
      .mockResolvedValueOnce({
        extractedMarkdown: 'Should be discarded',
        warnings: [],
        hasIllegibleText: false,
      })

    render(<CaptureCard token="access-token" />)

    const studyNotesBox = screen.getByLabelText('Study notes') as HTMLTextAreaElement
    fireEvent.change(studyNotesBox, { target: { value: 'Existing typed notes.' } })

    fireEvent.click(await screen.findByRole('button', { name: 'Extract from photos' }))
    fireEvent.change(screen.getByTestId('image-extraction-file-input'), {
      target: {
        files: [new File([new Uint8Array([1])], 'p1.jpg', { type: 'image/jpeg' })],
      },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))
    expect(await screen.findByRole('region', { name: 'Verify extracted notes' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Append' }))
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).toBeNull()
    })
    expect(studyNotesBox.value).toBe('Existing typed notes.\n\nAppended page notes')

    // Replace requires confirmation and supports Undo replace
    fireEvent.click(screen.getByRole('button', { name: 'Extract from photos' }))
    fireEvent.change(screen.getByTestId('image-extraction-file-input'), {
      target: {
        files: [new File([new Uint8Array([2])], 'p2.jpg', { type: 'image/jpeg' })],
      },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))
    expect(await screen.findByRole('region', { name: 'Verify extracted notes' })).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Replace' }))
    fireEvent.click(screen.getByRole('button', { name: 'Confirm replace' }))
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).toBeNull()
    })
    expect(studyNotesBox.value).toBe('Replaced page notes')

    fireEvent.click(screen.getByRole('button', { name: 'Undo replace' }))
    expect(studyNotesBox.value).toBe('Existing typed notes.\n\nAppended page notes')

    // Re-open, extract, then Cancel -> confirms Discard, leaves Study notes untouched, revokes URL
    fireEvent.click(screen.getByRole('button', { name: 'Extract from photos' }))
    fireEvent.change(screen.getByTestId('image-extraction-file-input'), {
      target: {
        files: [new File([new Uint8Array([3])], 'p3.jpg', { type: 'image/jpeg' })],
      },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))
    expect(await screen.findByRole('region', { name: 'Verify extracted notes' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(screen.getByRole('region', { name: 'Verify extracted notes' })).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Discard' }))
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).toBeNull()
    })
    expect(studyNotesBox.value).toBe('Existing typed notes.\n\nAppended page notes')
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:capture-preview-3')
  })

  it('persists user-scoped drafts across reload, supports Ctrl/Cmd+Enter submit, Markdown preview, tag chips, and cancellable processing', async () => {
    fetchMock.mockResolvedValueOnce(jsonResponse({
      enabled: true,
      maxImageBytes: 4194304,
      maxPagesPerBatch: 5,
      allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
    }))

    const first = render(<CaptureCard token="access-token" userId="user-a" />)
    const notes = screen.getByLabelText('Study notes') as HTMLTextAreaElement
    fireEvent.change(notes, { target: { value: '# Consensus\n\nRaft uses leader election.' } })
    expect(screen.getByText(/5 words/)).toBeTruthy()

    // Markdown preview renders formatted content
    fireEvent.click(screen.getByRole('button', { name: 'Preview' }))
    expect(screen.getByRole('region', { name: 'Study notes Markdown preview' }).textContent).toContain(
      'Raft uses leader election.',
    )
    fireEvent.click(screen.getByRole('button', { name: 'Write' }))

    // Optional details badge when collapsed + parsed tag chips
    fireEvent.click(screen.getByRole('button', { name: 'Add optional details' }))
    fireEvent.change(screen.getByLabelText('Tags (comma-separated)'), { target: { value: 'raft, consensus' } })
    expect(screen.getByLabelText('Parsed tags').textContent).toContain('raft')
    fireEvent.click(screen.getByRole('button', { name: 'Hide optional details' }))
    expect(screen.getByRole('button', { name: 'Optional details (1 set)' })).toBeTruthy()

    // Unmount flushes draft; remount restores draft with Clear draft option
    first.unmount()
    fetchMock.mockResolvedValueOnce(jsonResponse({
      enabled: true,
      maxImageBytes: 4194304,
      maxPagesPerBatch: 5,
      allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
    }))

    const onOpenSources = vi.fn()
    render(<CaptureCard token="access-token" userId="user-a" onOpenSources={onOpenSources} />)
    expect(screen.getByText(/Restored your unsaved draft/)).toBeTruthy()
    expect((screen.getByLabelText('Study notes') as HTMLTextAreaElement).value).toBe(
      '# Consensus\n\nRaft uses leader election.',
    )

    // Ctrl+Enter submits and exposes Stop waiting button that warns about possible server save + links to Sources
    fetchMock.mockImplementationOnce(
      (_url: string, init?: RequestInit) =>
        new Promise((_resolve, reject) => {
          init?.signal?.addEventListener('abort', () => {
            reject(new DOMException('Aborted', 'AbortError'))
          })
        }),
    )

    fireEvent.keyDown(screen.getByLabelText('Study notes'), { key: 'Enter', ctrlKey: true })
    expect(await screen.findByText(/Saving your notes and extracting concepts/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Stop waiting' }))
    expect(await screen.findByText(/check Sources before saving again to avoid duplicates/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'View in Sources' }))
    expect(onOpenSources).toHaveBeenCalledTimes(1)
    expect((screen.getByLabelText('Study notes') as HTMLTextAreaElement).value).toBe(
      '# Consensus\n\nRaft uses leader election.',
    )
  })

  it('requires discard confirmation on Escape inside photo dialog, labels dialog in verification, and hides portal when isVisible becomes false', async () => {
    fetchMock.mockResolvedValueOnce(jsonResponse({
      enabled: true,
      maxImageBytes: 4194304,
      maxPagesPerBatch: 5,
      allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
    }))

    vi.spyOn(preprocessor, 'preprocessImageFile').mockImplementation(async (file) => ({
      blob: new Blob([new Uint8Array([1, 2])], { type: 'image/jpeg' }),
      fileName: file.name,
      mimeType: 'image/jpeg',
      width: 800,
      height: 600,
      originalWidth: 800,
      originalHeight: 600,
    }))

    vi.spyOn(extractionApi, 'extractTextFromImage').mockResolvedValueOnce({
      extractedMarkdown: '# Verified heading',
      warnings: [],
      hasIllegibleText: false,
    })

    const { rerender } = render(<CaptureCard token="access-token" isVisible />)
    fireEvent.click(await screen.findByRole('button', { name: 'Extract from photos' }))
    expect(screen.getByRole('dialog', { name: 'Stage note photos' })).toBeTruthy()

    fireEvent.change(screen.getByTestId('image-extraction-file-input'), {
      target: {
        files: [new File([new Uint8Array([1])], 'p1.jpg', { type: 'image/jpeg' })],
      },
    })

    // Pressing Escape inside the dialog with staged photos must show discard confirmation rather than closing immediately
    const photoDialog = screen.getByRole('dialog', { name: 'Stage note photos' })
    fireEvent.keyDown(photoDialog, { key: 'Escape' })
    expect(screen.getByRole('dialog', { name: 'Stage note photos' })).toBeTruthy()
    expect(screen.getByText(/Discard 1 staged photo\?/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Keep photos' }))

    // Transition to verification: dialog accessible name updates cleanly to Verify extracted notes
    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))
    expect(await screen.findByRole('dialog', { name: 'Verify extracted notes' })).toBeTruthy()

    // Switching parent view (isVisible={false}) immediately hides the portaled photo dialog
    rerender(<CaptureCard token="access-token" isVisible={false} />)
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).toBeNull()
    })
  })

  it('surfaces consent-paused state with Save notes CTA, opens consent on demand, and auto-stages pasted screenshots', async () => {
    fetchMock.mockResolvedValueOnce(jsonResponse({
      enabled: true,
      maxImageBytes: 4194304,
      maxPagesPerBatch: 5,
      allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
    }))

    const onOpenConsent = vi.fn()
    render(<CaptureCard token="access-token" consentGranted={false} onOpenConsent={onOpenConsent} />)

    expect(screen.getByText(/External AI processing is paused/)).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Save notes' })).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Review & grant consent' }))
    expect(onOpenConsent).toHaveBeenCalledTimes(1)

    // Pasting a screenshot directly into CaptureCard opens the photo dialog with it staged
    await screen.findByRole('button', { name: 'Extract from photos' })
    const notesInput = screen.getByLabelText('Study notes')
    fireEvent.paste(notesInput, {
      clipboardData: {
        files: [new File([new Uint8Array([1, 2, 3])], 'screenshot.png', { type: 'image/png' })],
      },
    })
    expect(await screen.findByRole('dialog')).toBeTruthy()
    expect(await screen.findByText('screenshot.png')).toBeTruthy()
  })
})
