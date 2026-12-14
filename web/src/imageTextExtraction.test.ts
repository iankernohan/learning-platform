// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import {
  extractTextFromImage,
  getImageTextExtractionStatus,
  ImageTextExtractionError,
} from './imageTextExtraction'

const response = (data: unknown, status = 200) => ({
  ok: status >= 200 && status < 300,
  status,
  json: async () => data,
})

const fetchMock = vi.fn()

beforeEach(() => {
  vi.resetAllMocks()
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('imageTextExtraction API client', () => {
  it('fetches and parses image-text extraction status', async () => {
    const statusPayload = {
      enabled: true,
      maxImageBytes: 4194304,
      maxPagesPerBatch: 8,
      allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
    }
    fetchMock.mockResolvedValueOnce(response(statusPayload))

    const result = await getImageTextExtractionStatus('access-token')

    expect(result).toEqual(statusPayload)
    expect(fetchMock).toHaveBeenCalledWith('/api/v1/image-text-extraction/status', {
      method: 'GET',
      cache: 'no-store',
      signal: undefined,
      headers: { Authorization: 'Bearer access-token' },
    })
  })

  it('sends 1 image per FormData request with optional subject, topic, and highAccuracy', async () => {
    const expected = {
      extractedMarkdown: '# Heading\n- Point',
      warnings: ['Faint margin note'],
      hasIllegibleText: false,
    }
    fetchMock.mockResolvedValueOnce(response(expected))

    const file = new File([new Uint8Array([1, 2, 3])], 'notes.jpg', { type: 'image/jpeg' })
    const result = await extractTextFromImage('access-token', {
      file,
      subject: '  Biology  ',
      topic: ' Mitosis ',
      highAccuracy: true,
    })

    expect(result).toEqual(expected)
    expect(fetchMock).toHaveBeenCalledTimes(1)
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('/api/v1/image-text-extraction/extract')
    expect(init.method).toBe('POST')
    expect(init.cache).toBe('no-store')
    expect(init.headers).toEqual({ Authorization: 'Bearer access-token' })

    const body = init.body as FormData
    expect(body).toBeInstanceOf(FormData)
    expect(body.get('image')).toBeInstanceOf(File)
    expect((body.get('image') as File).name).toBe('notes.jpg')
    expect(body.get('subject')).toBe('Biology')
    expect(body.get('topic')).toBe('Mitosis')
    expect(body.get('highAccuracy')).toBe('true')
  })

  it('omits blank subject, topic, and false highAccuracy from FormData', async () => {
    fetchMock.mockResolvedValueOnce(response({
      extractedMarkdown: '- Item',
      warnings: [],
      hasIllegibleText: false,
    }))

    const blob = new Blob([new Uint8Array([1, 2, 3])], { type: 'image/jpeg' })
    await extractTextFromImage('access-token', {
      file: blob,
      fileName: 'page-1.jpg',
      subject: '   ',
      topic: null,
      highAccuracy: false,
    })

    const [, init] = fetchMock.mock.calls[0] as [string, RequestInit]
    const body = init.body as FormData
    expect((body.get('image') as File).name).toBe('page-1.jpg')
    expect(body.has('subject')).toBe(false)
    expect(body.has('topic')).toBe(false)
    expect(body.has('highAccuracy')).toBe(false)
  })

  it.each([
    [428, 'consent_required', 'Review and accept the current AI provider disclosure.'],
    [503, 'unavailable', 'Image text extraction is not configured.'],
    [413, 'file_too_large', 'Request payload exceeds the maximum allowed limit.'],
    [415, 'unsupported_media_type', 'Unsupported image format.'],
    [422, 'validation_failed', 'The image text extractor returned an invalid response.'],
    [502, 'provider_failed', 'Image text extraction failed.'],
  ] as const)('maps HTTP %i responses to %s ImageTextExtractionError', async (status, code, detail) => {
    fetchMock.mockResolvedValueOnce(response({ detail }, status))

    const file = new Blob([new Uint8Array([1, 2, 3])], { type: 'image/jpeg' })
    let caught: unknown
    try {
      await extractTextFromImage('access-token', { file })
    } catch (error) {
      caught = error
    }

    expect(caught).toBeInstanceOf(ImageTextExtractionError)
    const typed = caught as ImageTextExtractionError
    expect(typed.status).toBe(status)
    expect(typed.code).toBe(code)
    expect(typed.message).toBe(detail)
  })

  it('maps 401 unauthorized and network/abort errors cleanly', async () => {
    fetchMock.mockResolvedValueOnce(response({ detail: 'bad token' }, 401))
    const file = new Blob([new Uint8Array([1, 2, 3])], { type: 'image/jpeg' })

    await expect(extractTextFromImage('access-token', { file })).rejects.toMatchObject({
      status: 401,
      code: 'unauthorized',
    })

    const abortError = new DOMException('Aborted', 'AbortError')
    fetchMock.mockRejectedValueOnce(abortError)
    await expect(extractTextFromImage('access-token', { file })).rejects.toMatchObject({
      code: 'aborted',
    })

    fetchMock.mockRejectedValueOnce(new TypeError('Failed to fetch'))
    await expect(extractTextFromImage('access-token', { file })).rejects.toMatchObject({
      code: 'network_error',
    })
  })
})
