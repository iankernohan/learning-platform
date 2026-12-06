import { apiUrl } from './apiBase'

export interface ReviewPreferences {
  targetDurationMinutes: number
  maximumDueItemsPerSession: number
  maximumNewItemsPerUtcDay: number
  desiredRetention: number
  emailRemindersEnabled?: boolean
  reminderEmail?: string | null
  reminderTimeZone?: string
  reminderHourLocal?: number
  pushRemindersEnabled?: boolean
}

async function request(
  token: string,
  method: 'GET' | 'PUT',
  body?: ReviewPreferences,
): Promise<ReviewPreferences> {
  const response = await fetch(apiUrl('/api/v1/review-preferences'), {
    method,
    cache: 'no-store',
    headers: {
      Authorization: 'Bearer ' + token,
      ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
    },
    ...(body === undefined ? {} : { body: JSON.stringify(body) }),
  })

  if (!response.ok) {
    const problem = await response.json().catch(() => null)
    if (typeof problem?.detail === 'string') throw new Error(problem.detail)
    if (typeof problem?.message === 'string') throw new Error(problem.message)
    throw new Error(`Review preferences could not be ${method === 'GET' ? 'loaded' : 'saved'}. Please try again.`)
  }
  return response.json() as Promise<ReviewPreferences>
}

export function getReviewPreferences(token: string): Promise<ReviewPreferences> {
  return request(token, 'GET')
}

export function updateReviewPreferences(
  token: string,
  preferences: ReviewPreferences,
): Promise<ReviewPreferences> {
  return request(token, 'PUT', preferences)
}
