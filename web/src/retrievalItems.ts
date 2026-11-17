export interface RetrievalItemConcept {
  conceptId: string
  evidence: string
}

export interface RetrievalItemRelationship {
  relationshipId: string
  evidence: string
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
}

async function request<T>(token: string, url: string, method = 'GET'): Promise<T> {
  const response = await fetch(url, {
    method,
    cache: 'no-store',
    headers: { Authorization: 'Bearer ' + token },
  })

  if (!response.ok) {
    if (response.status === 401) {
      throw new Error('Your session was not accepted. Sign out and sign in again.')
    }
    if (response.status === 404) {
      throw new Error('This source is no longer available.')
    }
    if (response.status === 503) {
      throw new Error('Retrieval generation is unavailable until an approved provider is configured.')
    }

    const problem = await response.json().catch(() => null)
    if (response.status === 422) {
      throw new Error(problem?.detail ?? 'The approved knowledge or generated items did not pass validation.')
    }
    if (response.status === 409) {
      throw new Error(problem?.detail ?? 'Approved knowledge changed during generation. Retry the request.')
    }
    if (typeof problem?.detail === 'string') throw new Error(problem.detail)
    throw new Error('The retrieval API could not complete the request. Please try again.')
  }

  return response.json() as Promise<T>
}

export function listRetrievalItems(token: string, sourceId: string): Promise<RetrievalItem[]> {
  return request(token, `/api/v1/sources/${sourceId}/retrieval-items`)
}

export function generateRetrievalItems(token: string, sourceId: string): Promise<RetrievalItem[]> {
  return request(token, `/api/v1/sources/${sourceId}/retrieval-items`, 'POST')
}
