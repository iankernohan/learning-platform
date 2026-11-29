import { apiUrl } from './apiBase'

export interface KnowledgeConcept {
  id: string
  sourceId: string
  name: string
  definition: string
  explanation: string | null
  evidence: string
  applicationEvidence: string | null
  confidence: number
  reviewFlags: string[]
  reviewStatus: string
  createdAt: string
  updatedAt: string
}

export interface KnowledgeRelationship {
  id: string
  sourceId: string
  fromConceptId: string
  toConceptId: string
  type: string
  evidence: string
  confidence: number
  reviewFlags: string[]
  reviewStatus: string
  createdAt: string
  updatedAt: string
}

export interface KnowledgeReviewEvent {
  id: string
  conceptId: string | null
  relationshipId: string | null
  action: string
  actor: string
  oldValue: string
  newValue: string
  note: string | null
  userId: string
  createdAt: string
}

export interface KnowledgeGraph {
  concepts: KnowledgeConcept[]
  relationships: KnowledgeRelationship[]
  reviewHistory: KnowledgeReviewEvent[]
}

export interface ConceptCorrection {
  name: string
  definition: string
  explanation: string | null
  applicationEvidence: string | null
}

export type KnowledgeReviewAction = 'accept' | 'reject' | 'clarify'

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
      throw new Error('This source or knowledge item is no longer available.')
    }
    if (response.status === 503) {
      throw new Error('Knowledge processing is unavailable until an approved processor is configured.')
    }

    const problem = await response.json().catch(() => null)
    const errors = problem?.errors
    if (errors && typeof errors === 'object') {
      const messages = Object.values(errors)
        .flat()
        .filter((value): value is string => typeof value === 'string')
      if (messages.length) throw new Error(messages.join(' '))
    }
    if (response.status === 409) {
      throw new Error(problem?.detail ?? 'Knowledge processing is already in progress. Try again shortly.')
    }
    if (response.status === 422) {
      throw new Error(problem?.detail ?? 'The knowledge response could not be validated. Check your corrections and try again.')
    }
    if (typeof problem?.detail === 'string') throw new Error(problem.detail)
    throw new Error('The knowledge API could not complete the request. Please try again.')
  }

  if (response.status === 204) return null as T
  return response.json() as Promise<T>
}

export function getSourceKnowledge(token: string, sourceId: string): Promise<KnowledgeGraph> {
  return request(token, `/api/v1/sources/${sourceId}/knowledge`)
}

export function processSource(token: string, sourceId: string): Promise<KnowledgeGraph> {
  return request(token, `/api/v1/sources/${sourceId}/process`, 'POST')
}

export function correctConcept(
  token: string,
  conceptId: string,
  correction: ConceptCorrection,
): Promise<void> {
  return request(token, `/api/v1/knowledge/concepts/${conceptId}`, 'PATCH', correction)
}

export function correctRelationship(token: string, relationshipId: string, type: string): Promise<void> {
  return request(token, `/api/v1/knowledge/relationships/${relationshipId}`, 'PATCH', { type })
}

export function reviewConcept(
  token: string,
  conceptId: string,
  action: KnowledgeReviewAction,
  note?: string,
): Promise<void> {
  return request(
    token,
    `/api/v1/knowledge/concepts/${conceptId}/${action}`,
    'POST',
    action === 'clarify' ? { note } : undefined,
  )
}

export function reviewRelationship(
  token: string,
  relationshipId: string,
  action: KnowledgeReviewAction,
  note?: string,
): Promise<void> {
  return request(
    token,
    `/api/v1/knowledge/relationships/${relationshipId}/${action}`,
    'POST',
    action === 'clarify' ? { note } : undefined,
  )
}
