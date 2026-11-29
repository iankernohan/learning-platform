import { apiUrl } from './apiBase'

export interface ProgressDashboard {
  counts: {
    sources: number
    concepts: { total: number; accepted: number; needsReview: number }
    activeRetrievalItems: number
    due: { due: number; overdue: number }
  }
  weeklyAccuracy: {
    weekStart: string
    reviewedCount: number
    evaluatedCount: number
    correctCount: number
    accuracy: number | null
  }[]
  missedConcepts: { conceptId: string; name: string; againCount: number }[]
}

export async function getProgressDashboard(token: string): Promise<ProgressDashboard> {
  const response = await fetch(apiUrl('/api/v1/dashboard/progress'), {
    cache: 'no-store',
    headers: { Authorization: 'Bearer ' + token },
  })
  if (!response.ok) throw new Error('Progress could not be loaded. Please try again.')
  return response.json() as Promise<ProgressDashboard>
}
