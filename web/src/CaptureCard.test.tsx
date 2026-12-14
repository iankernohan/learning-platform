// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { CaptureCard } from './CaptureCard'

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
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('CaptureCard image extraction entry point', () => {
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

  it('shows Extract from photos when enabled and opens staging flow', async () => {
    fetchMock.mockResolvedValueOnce(jsonResponse({
      enabled: true,
      maxImageBytes: 4194304,
      maxPagesPerBatch: 5,
      allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
    }))

    render(<CaptureCard token="access-token" />)

    const trigger = await screen.findByRole('button', { name: 'Extract from photos' })
    expect(trigger).toBeTruthy()

    fireEvent.click(trigger)
    expect(await screen.findByRole('region', { name: 'Extract notes from photos' })).toBeTruthy()
    expect(screen.getByText(/Add up to 5 photos/)).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Close' }))
    expect(screen.queryByRole('region', { name: 'Extract notes from photos' })).toBeNull()
  })

  it('inserts verified pages in order into empty Original text, revokes object URLs, and submits via Save & process', async () => {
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

    expect(screen.queryByRole('region', { name: 'Verify extracted notes' })).toBeNull()
    const originalTextBox = screen.getByLabelText('Original text') as HTMLTextAreaElement
    expect(originalTextBox.value).toBe('# Page 1\n\n# Page 2')
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:capture-preview-1')
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:capture-preview-2')

    fireEvent.click(screen.getByRole('button', { name: 'Save & process' }))
    expect(await screen.findByText(/Source saved and knowledge extracted\./)).toBeTruthy()
  })

  it('appends verified pages to existing Original text and discards drafts cleanly on Cancel', async () => {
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
        extractedMarkdown: 'Should be discarded',
        warnings: [],
        hasIllegibleText: false,
      })

    render(<CaptureCard token="access-token" />)

    const originalTextBox = screen.getByLabelText('Original text') as HTMLTextAreaElement
    fireEvent.change(originalTextBox, { target: { value: 'Existing typed notes.' } })

    fireEvent.click(await screen.findByRole('button', { name: 'Extract from photos' }))
    fireEvent.change(screen.getByTestId('image-extraction-file-input'), {
      target: {
        files: [new File([new Uint8Array([1])], 'p1.jpg', { type: 'image/jpeg' })],
      },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))
    expect(await screen.findByRole('region', { name: 'Verify extracted notes' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Append' }))
    expect(originalTextBox.value).toBe('Existing typed notes.\n\nAppended page notes')

    // Re-open, extract, then Cancel -> existing Original text remains untouched and URL is revoked
    fireEvent.click(screen.getByRole('button', { name: 'Extract from photos' }))
    fireEvent.change(screen.getByTestId('image-extraction-file-input'), {
      target: {
        files: [new File([new Uint8Array([2])], 'p2.jpg', { type: 'image/jpeg' })],
      },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Extract text' }))
    expect(await screen.findByRole('region', { name: 'Verify extracted notes' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByRole('region', { name: 'Verify extracted notes' })).toBeNull()
    expect(originalTextBox.value).toBe('Existing typed notes.\n\nAppended page notes')
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:capture-preview-2')
  })
})

