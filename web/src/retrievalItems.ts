import { apiUrl } from './apiBase'

export interface RetrievalItemConcept {
  conceptId: string
  evidence: string
}

export interface RetrievalItemRelationship {
  relationshipId: string
  evidence: string
}

export interface RetrievalItemSchedule {
  state: string
  due: string
  lastReview: string | null
  stability: number | null
  difficulty: number | null
}

export interface RetrievalItem {
  id: string
  sourceId: string
  prompt: string
  exerciseType: string
  referenceAnswer: string
  evaluationRubric: string
  concepts: RetrievalItemConcept[]
  relationship: RetrievalItemRelationship | null
  isActive: boolean
  createdAt: string
  updatedAt: string
  schedule?: RetrievalItemSchedule | null
}

export interface RetrievalItemUpdate {
  prompt: string
  exerciseType: string
  referenceAnswer: string
  evaluationRubric: string
}

async function request<T>(
  token: string,
  path: string,
  method = 'GET',
  body?: unknown,
): Promise<T> {
  const response = await fetch(apiUrl(path), {
    method,
    cache: 'no-store',
    headers: {
      Authorization: 'Bearer ' + token,
      ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
    },
    ...(body === undefined ? {} : { body: JSON.stringify(body) }),
  })

  if (!response.ok) {
    if (response.status === 401) {
      throw new Error('Your session was not accepted. Sign out and sign in again.')
    }
    if (response.status === 404) {
      throw new Error('This source or retrieval item is no longer available.')
    }
    if (response.status === 503) {
      throw new Error('Retrieval generation is unavailable until an approved provider is configured.')
    }

    const problem = await response.json().catch(() => null)
    if (response.status === 400 && problem?.errors) {
      const errors = Object.values(problem.errors as Record<string, string[]>).flat()
      throw new Error(errors.join(' ') || 'Check the retrieval item fields and try again.')
    }
    if (response.status === 422) {
      throw new Error(problem?.detail ?? 'The approved knowledge or generated items did not pass validation.')
    }
    if (response.status === 409) {
      throw new Error(problem?.detail ?? 'This retrieval item is in an unfinished review session. Complete the session before changing it.')
    }
    if (typeof problem?.detail === 'string') throw new Error(problem.detail)
    throw new Error('The retrieval API could not complete the request. Please try again.')
  }

  if (response.status === 204) return undefined as T
  return response.json() as Promise<T>
}

export function listRetrievalItems(token: string, sourceId: string): Promise<RetrievalItem[]> {
  return request(token, `/api/v1/sources/${sourceId}/retrieval-items`)
}

export function getRetrievalItem(token: string, itemId: string): Promise<RetrievalItem> {
  return request(token, `/api/v1/retrieval-items/${itemId}`)
}

export function generateRetrievalItems(token: string, sourceId: string): Promise<RetrievalItem[]> {
  return request(token, `/api/v1/sources/${sourceId}/retrieval-items`, 'POST')
}

export function updateRetrievalItem(
  token: string,
  itemId: string,
  update: RetrievalItemUpdate,
): Promise<void> {
  return request(token, `/api/v1/retrieval-items/${itemId}`, 'PATCH', update)
}

export function deactivateRetrievalItem(token: string, itemId: string): Promise<void> {
  return request(token, `/api/v1/retrieval-items/${itemId}/deactivate`, 'POST')
}

export function reactivateRetrievalItem(token: string, itemId: string): Promise<void> {
  return request(token, `/api/v1/retrieval-items/${itemId}/reactivate`, 'POST')
}
