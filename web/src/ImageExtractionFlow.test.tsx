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

    expect(screen.getByText(/Selected note photos \(with EXIF metadata stripped\)/)).toBeTruthy()

    const fileInput = screen.getByTestId('image-extraction-file-input') as HTMLInputElement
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

  it('handles 428 consent required without losing staged pages', async () => {
    vi.spyOn(preprocessor, 'preprocessImageFile').mockResolvedValue({
      blob: new Blob([new Uint8Array([1, 2])], { type: 'image/jpeg' }),
      fileName: 'p1.jpg',
      mimeType: 'image/jpeg',
      width: 800,
      height: 600,
      originalWidth: 800,
      originalHeight: 600,
    })

    vi.spyOn(extractionApi, 'extractTextFromImage').mockRejectedValue(
      new extractionApi.ImageTextExtractionError(
        'Review and accept the current AI provider disclosure before extracting text from images.',
        428,
        'consent_required',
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
    fireEvent.change(fileInput, { target: { files: [makeImageFile('p1.jpg')] } })
    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))

    expect(await screen.findByText(/Review and accept the current AI provider disclosure/)).toBeTruthy()
    // Staged page is preserved
    expect(screen.getByText('p1.jpg')).toBeTruthy()
    expect(screen.getByText('Page 1')).toBeTruthy()
  })
})
