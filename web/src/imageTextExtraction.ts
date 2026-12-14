import { apiUrl } from './apiBase'

export interface ImageTextExtractionStatus {
  enabled: boolean
  maxImageBytes: number
  maxPagesPerBatch: number
  allowedMimeTypes: string[]
}

export interface ExtractImageTextOptions {
  file: Blob
  fileName?: string
  subject?: string | null
  topic?: string | null
  highAccuracy?: boolean
  signal?: AbortSignal
}

export interface ImageTextExtractionResult {
  extractedMarkdown: string
  warnings: string[]
  hasIllegibleText: boolean
}

export type ImageTextExtractionErrorCode =
  | 'unauthorized'
  | 'consent_required'
  | 'unavailable'
  | 'file_too_large'
  | 'unsupported_media_type'
  | 'validation_failed'
  | 'provider_failed'
  | 'bad_request'
  | 'aborted'
  | 'network_error'

export class ImageTextExtractionError extends Error {
  readonly status: number
  readonly code: ImageTextExtractionErrorCode

  constructor(
    message: string,
    status: number,
    code: ImageTextExtractionErrorCode,
  ) {
    super(message)
    this.name = 'ImageTextExtractionError'
    this.status = status
    this.code = code
  }
}

async function readProblemDetail(response: Response): Promise<string | null> {
  const problem = await response.json().catch(() => null)
  if (!problem || typeof problem !== 'object') return null
  if (typeof problem.detail === 'string' && problem.detail.trim()) return problem.detail
  if (typeof problem.message === 'string' && problem.message.trim()) return problem.message
  if (typeof problem.title === 'string' && problem.title.trim()) return problem.title
  return null
}

function mapErrorCode(status: number): ImageTextExtractionErrorCode {
  switch (status) {
    case 401:
      return 'unauthorized'
    case 428:
      return 'consent_required'
    case 503:
      return 'unavailable'
    case 413:
      return 'file_too_large'
    case 415:
      return 'unsupported_media_type'
    case 422:
      return 'validation_failed'
    case 502:
      return 'provider_failed'
    default:
      return 'bad_request'
  }
}

function defaultErrorMessage(status: number): string {
  switch (status) {
    case 401:
      return 'Your session was not accepted. Sign out and sign in again.'
    case 428:
      return 'External AI processing consent is required before extracting text from images.'
    case 503:
      return 'Image text extraction is currently unavailable.'
    case 413:
      return 'The image exceeds the maximum allowed upload size.'
    case 415:
      return 'This image format is not supported. Use JPEG, PNG, or WebP.'
    case 422:
      return 'The extracted response could not be validated. Try again or use higher accuracy.'
    case 502:
      return 'Image text extraction failed at the AI provider. Please try again.'
    default:
      return 'Image text extraction could not be completed. Please try again.'
  }
}

export async function getImageTextExtractionStatus(
  token: string,
  signal?: AbortSignal,
): Promise<ImageTextExtractionStatus> {
  const response = await fetch(apiUrl('/api/v1/image-text-extraction/status'), {
    method: 'GET',
    cache: 'no-store',
    signal,
    headers: {
      Authorization: 'Bearer ' + token,
    },
  })

  if (!response.ok) {
    const detail = await readProblemDetail(response)
    throw new ImageTextExtractionError(
      detail ?? defaultErrorMessage(response.status),
      response.status,
      mapErrorCode(response.status),
    )
  }

  return response.json() as Promise<ImageTextExtractionStatus>
}

export async function extractTextFromImage(
  token: string,
  options: ExtractImageTextOptions,
): Promise<ImageTextExtractionResult> {
  const formData = new FormData()
  const fileName = options.fileName ?? (options.file instanceof File ? options.file.name : 'page.jpg')
  formData.append('image', options.file, fileName)

  const trimmedSubject = options.subject?.trim()
  if (trimmedSubject) {
    formData.append('subject', trimmedSubject)
  }

  const trimmedTopic = options.topic?.trim()
  if (trimmedTopic) {
    formData.append('topic', trimmedTopic)
  }

  if (options.highAccuracy) {
    formData.append('highAccuracy', 'true')
  }

  let response: Response
  try {
    response = await fetch(apiUrl('/api/v1/image-text-extraction/extract'), {
      method: 'POST',
      cache: 'no-store',
      signal: options.signal,
      headers: {
        Authorization: 'Bearer ' + token,
      },
      body: formData,
    })
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') {
      throw new ImageTextExtractionError('Image extraction was cancelled.', 0, 'aborted')
    }
    if (error instanceof Error && error.name === 'AbortError') {
      throw new ImageTextExtractionError('Image extraction was cancelled.', 0, 'aborted')
    }
    throw new ImageTextExtractionError(
      'Network error while extracting text from image. Check your connection and try again.',
      0,
      'network_error',
    )
  }

  if (!response.ok) {
    if (response.status === 401) {
      throw new ImageTextExtractionError(defaultErrorMessage(401), 401, 'unauthorized')
    }
    const detail = await readProblemDetail(response)
    throw new ImageTextExtractionError(
      detail ?? defaultErrorMessage(response.status),
      response.status,
      mapErrorCode(response.status),
    )
  }

  return response.json() as Promise<ImageTextExtractionResult>
}
