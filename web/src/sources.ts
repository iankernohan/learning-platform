import { apiUrl } from './apiBase'

export interface SourceInput {
  originalText: string
  subject: string | null
  topic: string | null
  source: string | null
  tags: string[] | null
}

export interface LearningSource extends SourceInput {
  id: string
  createdAt: string
}

export interface SourcePage {
  items: LearningSource[]
  offset: number
  limit: number
  totalCount: number
}

async function request<T>(token: string, path: string, options?: RequestInit): Promise<T> {
  const response = await fetch(apiUrl(path), {
    ...options,
    cache: 'no-store',
    headers: {
      Authorization: 'Bearer ' + token,
      ...(options?.body ? { 'Content-Type': 'application/json' } : {}),
    },
  })

  if (!response.ok) {
    if (response.status === 401) {
      throw new Error('Your session was not accepted. Sign out and sign in again.')
    }
    if (response.status === 400) {
      const problem = await response.json().catch(() => null)
      const errors = problem?.errors
      if (errors && typeof errors === 'object') {
        const messages = Object.values(errors).flat().filter((value): value is string => typeof value === 'string')
        if (messages.length) throw new Error(messages.join(' '))
      }
      throw new Error('The request was invalid. Check your input and try again.')
    }
    if (response.status === 404) {
      throw new Error('This learning source could not be found.')
    }
    throw new Error('The learning API could not complete the request. Please try again.')
  }
  if (response.status === 204) {
    return undefined as T
  }
  return response.json() as Promise<T>
}

export interface CaptureAndProcessResult {
  source: LearningSource
  saved: boolean
  extracted: boolean
  itemsGenerated: number
  needsReviewCount: number
  aiUnavailable: boolean
  consentRequired: boolean
  processingError: string | null
}

export function listSources(token: string, offset: number): Promise<SourcePage> {
  return request(token, `/api/v1/sources?offset=${offset}&limit=20`)
}

export function createSource(token: string, input: SourceInput): Promise<LearningSource> {
  return request(token, '/api/v1/sources', { method: 'POST', body: JSON.stringify(input) })
}

export function captureAndProcessSource(token: string, input: SourceInput): Promise<CaptureAndProcessResult> {
  return request(token, '/api/v1/sources/capture-and-process', { method: 'POST', body: JSON.stringify(input) })
}

export function deleteSource(token: string, sourceId: string): Promise<void> {
  return request<void>(token, `/api/v1/sources/${encodeURIComponent(sourceId)}`, { method: 'DELETE' })
}
