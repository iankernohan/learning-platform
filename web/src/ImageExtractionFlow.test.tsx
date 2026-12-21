// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ImageExtractionFlow } from './ImageExtractionFlow'
import * as preprocessor from './imagePreprocessor'
import * as extractionApi from './imageTextExtraction'
import type { ImageTextExtractionStatus } from './imageTextExtraction'

const defaultStatus: ImageTextExtractionStatus = {
  enabled: true,
  maxImageBytes: 4194304,
  maxPagesPerBatch: 3,
  allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
}

function makeImageFile(name: string, type = 'image/jpeg') {
  return new File([new Uint8Array([1, 2, 3, 4])], name, { type })
}

let urlCounter = 1
const createObjectUrlSpy = vi.fn(() => `blob:preview-${urlCounter++}`)
const revokeObjectUrlSpy = vi.fn()

beforeEach(() => {
  urlCounter = 1
  createObjectUrlSpy.mockClear()
  revokeObjectUrlSpy.mockClear()
  vi.stubGlobal('URL', {
    createObjectURL: createObjectUrlSpy,
    revokeObjectURL: revokeObjectUrlSpy,
  })
})

afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('ImageExtractionFlow', () => {
  it('supports adding, reordering, rotating, removing, and enforcing maxPagesPerBatch with object URL cleanup', () => {
    const onClose = vi.fn()
    const { unmount } = render(
      <ImageExtractionFlow
        token="access-token"
        status={defaultStatus}
        onClose={onClose}
      />,
    )

    expect(screen.getByText(/Selected note photos \(with location and camera metadata removed\).*provider storage disabled/)).toBeTruthy()
    expect(screen.queryByRole('button', { name: /Add more pages/ })).toBeNull()

    const fileInput = screen.getByTestId('image-extraction-file-input') as HTMLInputElement
    fireEvent.change(fileInput, {
      target: {
        files: [makeImageFile('only-one.jpg')],
      },
    })
    // Reorder buttons stay hidden for a single staged page
    expect(screen.queryByRole('button', { name: 'Move Page 1 up' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Move Page 1 down' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Remove Page 1' }))
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:preview-1')
    createObjectUrlSpy.mockClear()
    revokeObjectUrlSpy.mockClear()
    urlCounter = 1

    fireEvent.change(fileInput, {
      target: {
        files: [
          makeImageFile('p1.jpg'),
          makeImageFile('p2.jpg'),
          makeImageFile('p3.jpg'),
          makeImageFile('p4.jpg'),
        ],
      },
    })

    expect(screen.getByText(/You can stage up to 3 pages per batch\. 1 extra image was not added\./)).toBeTruthy()
    expect(screen.getByText('p1.jpg')).toBeTruthy()
    expect(screen.getByText('p2.jpg')).toBeTruthy()
    expect(screen.getByText('p3.jpg')).toBeTruthy()
    expect(screen.queryByText('p4.jpg')).toBeNull()
    expect(createObjectUrlSpy).toHaveBeenCalledTimes(3)

    // Move Page 2 up -> becomes Page 1
    fireEvent.click(screen.getByRole('button', { name: 'Move Page 2 up' }))
    const thumbnailsAfterMove = screen.getAllByRole('img') as HTMLImageElement[]
    expect(thumbnailsAfterMove[0].alt).toContain('p2.jpg')
    expect(thumbnailsAfterMove[1].alt).toContain('p1.jpg')

    // Rotate Page 1 90°
    fireEvent.click(screen.getByRole('button', { name: 'Rotate Page 1 90 degrees' }))
    expect(screen.getByText(/p2\.jpg · Rotated 90°/)).toBeTruthy()

    // Remove Page 2 -> revokes its object URL immediately
    fireEvent.click(screen.getByRole('button', { name: 'Remove Page 2' }))
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:preview-1')
    expect(screen.queryByText('p1.jpg')).toBeNull()

    // Unmount revokes remaining object URLs
    unmount()
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:preview-2')
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:preview-3')
  })

  it('supports drag-and-drop and clipboard paste', () => {
    render(
      <ImageExtractionFlow
        token="access-token"
        status={defaultStatus}
        onClose={vi.fn()}
      />,
    )

    const region = screen.getByRole('region', { name: 'Extract notes from photos' })

    fireEvent.drop(region, {
      dataTransfer: {
        files: [makeImageFile('dropped.png', 'image/png')],
      },
    })
    expect(screen.getByText('dropped.png')).toBeTruthy()

    fireEvent.paste(region, {
      clipboardData: {
        files: [makeImageFile('pasted.webp', 'image/webp')],
      },
    })
    expect(screen.getByText('pasted.webp')).toBeTruthy()
  })

  it('preprocesses sequentially, dispatches 1 image per API call with concurrency <= 2, and passes subject/topic', async () => {
    const preprocessSpy = vi.spyOn(preprocessor, 'preprocessImageFile').mockImplementation(
      async (file, options) => ({
        blob: new Blob([new Uint8Array([9, 8, 7])], { type: 'image/jpeg' }),
        fileName: `${file.name}.jpg`,
        mimeType: 'image/jpeg',
        width: 1000,
        height: 1500,
        originalWidth: 2000,
        originalHeight: 3000,
        ...(options ? {} : {}),
      }),
    )

    let inFlight = 0
    let maxInFlight = 0
    const extractSpy = vi.spyOn(extractionApi, 'extractTextFromImage').mockImplementation(
      async (_token, opts) => {
        inFlight += 1
        maxInFlight = Math.max(maxInFlight, inFlight)
        await new Promise((resolve) => setTimeout(resolve, 15))
        inFlight -= 1
        return {
          extractedMarkdown: `# ${opts.fileName}`,
          warnings: [],
          hasIllegibleText: false,
        }
      },
    )

    const onExtracted = vi.fn()
    render(
      <ImageExtractionFlow
        token="access-token"
        status={defaultStatus}
        subject="Biology"
        topic="Cell Division"
        onClose={vi.fn()}
        onExtracted={onExtracted}
      />,
    )

    const fileInput = screen.getByTestId('image-extraction-file-input') as HTMLInputElement
    fireEvent.change(fileInput, {
      target: {
        files: [
          makeImageFile('p1.jpg'),
          makeImageFile('p2.jpg'),
          makeImageFile('p3.jpg'),
        ],
      },
    })

    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))

    expect(await screen.findByText('Extracted text from 3 of 3 pages.')).toBeTruthy()
    expect(preprocessSpy).toHaveBeenCalledTimes(3)
    expect(extractSpy).toHaveBeenCalledTimes(3)
    expect(maxInFlight).toBeLessThanOrEqual(2)
    expect(extractSpy).toHaveBeenCalledWith(
      'access-token',
      expect.objectContaining({
        subject: 'Biology',
        topic: 'Cell Division',
      }),
    )
    expect(onExtracted).toHaveBeenCalledTimes(1)
    expect(onExtracted.mock.calls[0][0]).toHaveLength(3)
  })

  it('handles 428 consent required across 3 staged pages with grant-consent action and no stuck preprocessing state', async () => {
    vi.spyOn(preprocessor, 'preprocessImageFile').mockImplementation(async (file) => ({
      blob: new Blob([new Uint8Array([1, 2])], { type: 'image/jpeg' }),
      fileName: file.name,
      mimeType: 'image/jpeg',
      width: 800,
      height: 600,
      originalWidth: 800,
      originalHeight: 600,
    }))

    vi.spyOn(extractionApi, 'extractTextFromImage').mockRejectedValue(
      new extractionApi.ImageTextExtractionError(
        'Review and accept the current AI provider disclosure before extracting text from images.',
        428,
        'consent_required',
      ),
    )

    const onGrantConsent = vi.fn()
    render(
      <ImageExtractionFlow
        token="access-token"
        status={defaultStatus}
        onClose={vi.fn()}
        onGrantConsent={onGrantConsent}
      />,
    )

    const fileInput = screen.getByTestId('image-extraction-file-input') as HTMLInputElement
    fireEvent.change(fileInput, {
      target: {
        files: [
          makeImageFile('p1.jpg'),
          makeImageFile('p2.jpg'),
          makeImageFile('p3.jpg'),
        ],
      },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))

    expect(
      await screen.findByText(
        /Review and accept the current AI provider disclosure before extracting text from images\./,
      ),
    ).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Review & grant consent' }))
    expect(onGrantConsent).toHaveBeenCalledTimes(1)
    // All staged pages are preserved and none remain stuck in preprocessing or extracting
    expect(screen.getByText('p1.jpg')).toBeTruthy()
    expect(screen.getByText('p2.jpg')).toBeTruthy()
    expect(screen.getByText('p3.jpg')).toBeTruthy()
    expect(screen.queryByText('Preparing image…')).toBeNull()
    expect(screen.queryByText('Extracting text…')).toBeNull()
  })

  it('handles 503 unavailable abort across 3 staged pages without leaving pages stuck in preprocessing', async () => {
    vi.spyOn(preprocessor, 'preprocessImageFile').mockImplementation(async (file) => ({
      blob: new Blob([new Uint8Array([1, 2])], { type: 'image/jpeg' }),
      fileName: file.name,
      mimeType: 'image/jpeg',
      width: 800,
      height: 600,
      originalWidth: 800,
      originalHeight: 600,
    }))

    vi.spyOn(extractionApi, 'extractTextFromImage').mockRejectedValue(
      new extractionApi.ImageTextExtractionError(
        'Image text extraction is temporarily unavailable.',
        503,
        'unavailable',
      ),
    )

    render(
      <ImageExtractionFlow
        token="access-token"
        status={defaultStatus}
        onClose={vi.fn()}
      />,
    )

    const fileInput = screen.getByTestId('image-extraction-file-input') as HTMLInputElement
    fireEvent.change(fileInput, {
      target: {
        files: [
          makeImageFile('p1.jpg'),
          makeImageFile('p2.jpg'),
          makeImageFile('p3.jpg'),
        ],
      },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))

    expect(await screen.findByText(/Image text extraction is temporarily unavailable\./)).toBeTruthy()
    expect(screen.getByText('p1.jpg')).toBeTruthy()
    expect(screen.getByText('p2.jpg')).toBeTruthy()
    expect(screen.getByText('p3.jpg')).toBeTruthy()
    expect(screen.queryByText('Preparing image…')).toBeNull()
    expect(screen.queryByText('Extracting text…')).toBeNull()
  })

  it('captures image paste on window without requiring focus inside the staging region and ignores plain text paste', () => {
    render(
      <ImageExtractionFlow
        token="access-token"
        status={defaultStatus}
        onClose={vi.fn()}
      />,
    )

    // Plain text paste (no image files) should not be prevented
    const textPasteEvent = new Event('paste', { bubbles: true, cancelable: true })
    Object.defineProperty(textPasteEvent, 'clipboardData', {
      value: { files: [], items: [{ kind: 'string' }] },
    })
    fireEvent(window, textPasteEvent)
    expect(textPasteEvent.defaultPrevented).toBe(false)

    // Image paste on window should stage the image even without focusing the staging box
    const imagePasteEvent = new Event('paste', { bubbles: true, cancelable: true })
    Object.defineProperty(imagePasteEvent, 'clipboardData', {
      value: { files: [makeImageFile('clipboard-note.png', 'image/png')] },
    })
    fireEvent(window, imagePasteEvent)
    expect(imagePasteEvent.defaultPrevented).toBe(true)
    expect(screen.getByText('clipboard-note.png')).toBeTruthy()
  })

  it('supports per-page Retry (higher accuracy) and Remove page in verification view without disturbing other pages', async () => {
    vi.spyOn(preprocessor, 'preprocessImageFile').mockImplementation(async (file) => ({
      blob: new Blob([new Uint8Array([1, 2])], { type: 'image/jpeg' }),
      fileName: file.name,
      mimeType: 'image/jpeg',
      width: 800,
      height: 600,
      originalWidth: 800,
      originalHeight: 600,
    }))

    const extractSpy = vi.spyOn(extractionApi, 'extractTextFromImage')
      .mockResolvedValueOnce({
        extractedMarkdown: 'Page 1 initial',
        warnings: [],
        hasIllegibleText: false,
      })
      .mockResolvedValueOnce({
        extractedMarkdown: 'Page 2 [illegible]',
        warnings: ['Blurry line'],
        hasIllegibleText: true,
      })
      .mockResolvedValueOnce({
        extractedMarkdown: 'Page 2 high accuracy fixed',
        warnings: [],
        hasIllegibleText: false,
      })

    render(
      <ImageExtractionFlow
        token="access-token"
        status={defaultStatus}
        subject="Physics"
        topic="Optics"
        onClose={vi.fn()}
      />,
    )

    const fileInput = screen.getByTestId('image-extraction-file-input') as HTMLInputElement
    fireEvent.change(fileInput, {
      target: {
        files: [makeImageFile('p1.jpg'), makeImageFile('p2.jpg')],
      },
    })

    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))
    expect(await screen.findByRole('region', { name: 'Verify extracted notes' })).toBeTruthy()
    expect(screen.getByText('Page 1 of 2')).toBeTruthy()
    expect(screen.getByText('Unreviewed')).toBeTruthy()

    // Edit page 1 inline -> marks page 1 Reviewed
    fireEvent.change(screen.getByLabelText('Page 1 extracted Markdown'), {
      target: { value: 'Page 1 user edit' },
    })
    expect(screen.getByText('Reviewed')).toBeTruthy()

    // Go to page 2 and retry with higher accuracy
    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(screen.getByText('Page 2 of 2')).toBeTruthy()
    expect(screen.getByText('Blurry line')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Retry (higher accuracy)' }))
    expect(await screen.findByText('Reviewed')).toBeTruthy()
    expect((screen.getByLabelText('Page 2 extracted Markdown') as HTMLTextAreaElement).value).toBe(
      'Page 2 high accuracy fixed',
    )
    expect(extractSpy).toHaveBeenLastCalledWith(
      'access-token',
      expect.objectContaining({
        fileName: 'p2.jpg',
        subject: 'Physics',
        topic: 'Optics',
        highAccuracy: true,
      }),
    )

    // Remove page 2 (the last page) -> confirms remove, clamps back to Page 1 of 1, and revokes blob:preview-2
    fireEvent.click(screen.getByRole('button', { name: 'Remove page' }))
    fireEvent.click(screen.getByRole('button', { name: 'Confirm remove' }))
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:preview-2')
    expect(screen.getByText('Page 1 of 1')).toBeTruthy()
    expect((screen.getByLabelText('Page 1 extracted Markdown') as HTMLTextAreaElement).value).toBe(
      'Page 1 user edit',
    )
  })

  it('preserves already-extracted pages and manual edits when returning Back to photos to add a new page', async () => {
    vi.spyOn(preprocessor, 'preprocessImageFile').mockImplementation(async (file) => ({
      blob: new Blob([new Uint8Array([1, 2])], { type: 'image/jpeg' }),
      fileName: file.name,
      mimeType: 'image/jpeg',
      width: 800,
      height: 600,
      originalWidth: 800,
      originalHeight: 600,
    }))

    const extractSpy = vi.spyOn(extractionApi, 'extractTextFromImage')
      .mockResolvedValueOnce({
        extractedMarkdown: 'Page 1 initial',
        warnings: [],
        hasIllegibleText: false,
      })
      .mockResolvedValueOnce({
        extractedMarkdown: 'Page 2 added later',
        warnings: [],
        hasIllegibleText: false,
      })

    render(
      <ImageExtractionFlow
        token="access-token"
        status={defaultStatus}
        onClose={vi.fn()}
      />,
    )

    fireEvent.change(screen.getByTestId('image-extraction-file-input'), {
      target: { files: [makeImageFile('p1.jpg')] },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))
    expect(await screen.findByRole('region', { name: 'Verify extracted notes' })).toBeTruthy()

    fireEvent.change(screen.getByLabelText('Page 1 extracted Markdown'), {
      target: { value: 'Page 1 edited carefully' },
    })

    fireEvent.click(screen.getByRole('button', { name: 'Back to photos' }))
    expect(screen.getByRole('button', { name: 'Return to verification' })).toBeTruthy()

    fireEvent.change(screen.getByTestId('image-extraction-file-input'), {
      target: { files: [makeImageFile('p2.jpg')] },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Extract 1 new page' }))
    expect(await screen.findByRole('region', { name: 'Verify extracted notes' })).toBeTruthy()

    // Page 1 was NOT re-extracted and kept its manual edit
    expect(extractSpy).toHaveBeenCalledTimes(2)
    expect((screen.getByLabelText('Page 1 extracted Markdown') as HTMLTextAreaElement).value).toBe(
      'Page 1 edited carefully',
    )
    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect((screen.getByLabelText('Page 2 extracted Markdown') as HTMLTextAreaElement).value).toBe(
      'Page 2 added later',
    )
  })

  it('preserves prior text on failed retry, shows warning severity on partial failure, confirms before overwriting manual edits, and allows merging manually typed text on a failed page', async () => {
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
        extractedMarkdown: 'Page 1 extracted',
        warnings: [],
        hasIllegibleText: false,
      })
      .mockRejectedValueOnce(
        new extractionApi.ImageTextExtractionError('Provider timed out.', 502, 'provider_failed'),
      )
      .mockRejectedValueOnce(
        new extractionApi.ImageTextExtractionError('Retry failed.', 502, 'provider_failed'),
      )

    const onMergeNotes = vi.fn()
    render(
      <ImageExtractionFlow
        token="access-token"
        status={defaultStatus}
        onClose={vi.fn()}
        onMergeNotes={onMergeNotes}
      />,
    )

    fireEvent.change(screen.getByTestId('image-extraction-file-input'), {
      target: { files: [makeImageFile('p1.jpg'), makeImageFile('p2.jpg')] },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))
    expect(await screen.findByRole('region', { name: 'Verify extracted notes' })).toBeTruthy()

    // Partial failure summary uses warning severity with explicit failed-page count
    const summaryAlert = screen.getByText('Extracted text from 1 of 2 pages (1 page failed).').closest('.MuiAlert-root')
    expect(summaryAlert?.className).toContain('Warning')

    // Edit page 1, then trigger a retry -> asks confirmation before overwriting manual edits
    fireEvent.change(screen.getByLabelText('Page 1 extracted Markdown'), {
      target: { value: 'Page 1 kept after failed retry' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Retry (higher accuracy)' }))
    expect(screen.getByText(/overwrite your manual edits on this page/i)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Keep my edits' }))
    expect(screen.queryByText(/overwrite your manual edits/i)).toBeNull()

    // Confirming overwrite proceeds with retry; when retry fails, prior text is still preserved
    fireEvent.click(screen.getByRole('button', { name: 'Retry (higher accuracy)' }))
    fireEvent.click(screen.getByRole('button', { name: 'Overwrite & retry' }))
    expect(await screen.findByText('Retry failed.')).toBeTruthy()
    expect((screen.getByLabelText('Page 1 extracted Markdown') as HTMLTextAreaElement).value).toBe(
      'Page 1 kept after failed retry',
    )

    // Go to page 2 (which failed initial extraction) and type manual transcription
    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(screen.getByText('Failed')).toBeTruthy()
    fireEvent.change(screen.getByLabelText('Page 2 extracted Markdown'), {
      target: { value: 'Page 2 manual transcription' },
    })
    expect(screen.getByText('Reviewed')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Insert into notes' }))
    expect(onMergeNotes).toHaveBeenCalledWith(
      'Page 1 kept after failed retry\n\nPage 2 manual transcription',
      'insert',
    )
  })

  it('ignores image paste during verification, clears [illegible] chip when resolved, and confirms before aborting retry on Cancel', async () => {
    vi.spyOn(preprocessor, 'preprocessImageFile').mockImplementation(async (file) => ({
      blob: new Blob([new Uint8Array([1, 2])], { type: 'image/jpeg' }),
      fileName: file.name,
      mimeType: 'image/jpeg',
      width: 800,
      height: 600,
      originalWidth: 800,
      originalHeight: 600,
    }))

    let capturedRetrySignal: AbortSignal | undefined
    vi.spyOn(extractionApi, 'extractTextFromImage')
      .mockResolvedValueOnce({
        extractedMarkdown: 'Notes with [illegible] word',
        warnings: [],
        hasIllegibleText: true,
      })
      .mockImplementationOnce(async (_token, opts) => {
        capturedRetrySignal = opts.signal
        return new Promise((_resolve, reject) => {
          opts.signal?.addEventListener('abort', () => {
            reject(new extractionApi.ImageTextExtractionError('Aborted', 0, 'aborted'))
          })
        })
      })

    const onClose = vi.fn()
    render(
      <ImageExtractionFlow
        token="access-token"
        status={defaultStatus}
        onClose={onClose}
      />,
    )

    fireEvent.change(screen.getByTestId('image-extraction-file-input'), {
      target: { files: [makeImageFile('p1.jpg')] },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))
    expect(await screen.findByRole('region', { name: 'Verify extracted notes' })).toBeTruthy()

    // Pasting an image during verification must be ignored
    const imagePasteEvent = new Event('paste', { bubbles: true, cancelable: true })
    Object.defineProperty(imagePasteEvent, 'clipboardData', {
      value: { files: [makeImageFile('accidental-paste.png', 'image/png')] },
    })
    fireEvent(window, imagePasteEvent)
    expect(imagePasteEvent.defaultPrevented).toBe(false)
    expect(screen.getByText('Page 1 of 1')).toBeTruthy()

    // Resolving [illegible] inline clears the warning chip and switches status to Reviewed
    expect(screen.getByText('Contains [illegible] text')).toBeTruthy()
    expect(screen.getByText('Needs review')).toBeTruthy()
    fireEvent.change(screen.getByLabelText('Page 1 extracted Markdown'), {
      target: { value: 'Notes with clear word' },
    })
    expect(screen.queryByText('Contains [illegible] text')).toBeNull()
    expect(screen.getByText('Reviewed')).toBeTruthy()

    // Canceling mid-retry asks for confirmation before discarding and aborting the retry AbortSignal
    fireEvent.click(screen.getByRole('button', { name: 'Retry (higher accuracy)' }))
    fireEvent.click(screen.getByRole('button', { name: 'Overwrite & retry' }))
    expect(await screen.findByText('Retrying…', { selector: '.MuiChip-label' })).toBeTruthy()
    expect(capturedRetrySignal).toBeDefined()
    expect(capturedRetrySignal?.aborted).toBe(false)

    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(onClose).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button', { name: 'Discard' }))
    expect(capturedRetrySignal?.aborted).toBe(true)
    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('provides Stop extracting next to progress bar, preserves staged and already-completed pages, and sets decoding="async" on thumbnails', async () => {
    vi.spyOn(preprocessor, 'preprocessImageFile').mockImplementation(async (file) => ({
      blob: new Blob([new Uint8Array([1, 2])], { type: 'image/jpeg' }),
      fileName: file.name,
      mimeType: 'image/jpeg',
      width: 800,
      height: 600,
      originalWidth: 800,
      originalHeight: 600,
    }))

    let secondAbortSignal: AbortSignal | undefined
    vi.spyOn(extractionApi, 'extractTextFromImage')
      .mockResolvedValueOnce({
        extractedMarkdown: 'Page 1 done before stop',
        warnings: [],
        hasIllegibleText: false,
      })
      .mockImplementationOnce(async (_token, opts) => {
        secondAbortSignal = opts.signal
        return new Promise((_resolve, reject) => {
          opts.signal?.addEventListener('abort', () => {
            reject(new extractionApi.ImageTextExtractionError('Aborted', 0, 'aborted'))
          })
        })
      })

    const onClose = vi.fn()
    render(
      <ImageExtractionFlow
        token="access-token"
        status={defaultStatus}
        onClose={onClose}
      />,
    )

    fireEvent.change(screen.getByTestId('image-extraction-file-input'), {
      target: { files: [makeImageFile('p1.jpg'), makeImageFile('p2.jpg')] },
    })

    // Thumbnails have decoding="async"
    const thumbnails = screen.getAllByRole('img') as HTMLImageElement[]
    expect(thumbnails).toHaveLength(2)
    for (const thumb of thumbnails) {
      expect(thumb.getAttribute('decoding')).toBe('async')
    }

    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))
    const stopButton = await screen.findByRole('button', { name: 'Stop extracting' })
    expect(await screen.findByText('Extracted')).toBeTruthy()

    fireEvent.click(stopButton)
    expect(await screen.findByText(/Extraction stopped\. Your staged and completed pages were kept\./)).toBeTruthy()
    expect(secondAbortSignal?.aborted).toBe(true)
    expect(onClose).not.toHaveBeenCalled()
    expect(screen.getByText('p1.jpg')).toBeTruthy()
    expect(screen.getByText('p2.jpg')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Return to verification' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Extract 1 new page' })).toBeTruthy()
  })
})



