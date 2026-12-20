import { apiUrl } from './apiBase'

export type ReviewRating = 'Again' | 'Hard' | 'Good' | 'Easy'
export type AnswerCorrectness = 'Incorrect' | 'PartiallyCorrect' | 'Correct'
export type AnswerCompleteness = 'Complete' | 'Partial' | 'Incomplete'
export type ConceptualUnderstanding = 'Demonstrated' | 'Partial' | 'NotDemonstrated' | 'Misunderstood'
export type AnswerRelevance = 'Relevant' | 'PartiallyRelevant' | 'Irrelevant'

export interface AnswerEvaluationFinding {
  description: string
  evidence: string
  learnerAnswerQuote?: string | null
}

export interface AnswerEvaluation {
  contractVersion: string
  correctness: AnswerCorrectness
  completeness?: AnswerCompleteness | null
  conceptualUnderstanding?: ConceptualUnderstanding | null
  relevance?: AnswerRelevance | null
  omissions: AnswerEvaluationFinding[]
  misconceptions: AnswerEvaluationFinding[]
  evidenceUsed: string[]
  feedback: string
  suggestedRating: ReviewRating
  confidence: number
  followUpQuestion: string | null
  followUpPurposeful: boolean
}

export interface ReviewFollowUpTurn {
  question: string
  answer: string
}

export interface CurrentItemSchedule {
  state: string
  due: string
  lastReview: string | null
  stability: number | null
  difficulty: number | null
  retrievability: number | null
}

export interface RatingPreview {
  nextDueAt: string
  intervalDays: number
  intervalHours: number
}

export type RatingPreviews = Record<ReviewRating, RatingPreview>

export interface ConfirmedSchedule {
  state: string
  nextDueAt: string
  stability: number | null
  difficulty: number | null
  rating?: ReviewRating | null
  reviewedAt?: string | null
}

export interface ReviewSessionItem {
  sessionItemId: string
  retrievalItemId: string
  prompt: string
  exerciseType: string
  isNew: boolean
  position: number
  answer: string | null
  followUpAnswer: string | null
  followUpTurns?: ReviewFollowUpTurn[] | null
  evaluation: AnswerEvaluation | null
  schedule?: CurrentItemSchedule | null
  ratingPreviews?: RatingPreviews | null
}

export interface ReviewSession {
  id: string
  startedAt: string
  completedAt: string | null
  currentItem: ReviewSessionItem | null
  progress: {
    currentItemNumber: number | null
    completedItems: number
    totalItems: number
  }
  lastConfirmedSchedule?: ConfirmedSchedule | null
  remainingDueCount?: number | null
}

export interface ReviewHistoryItem {
  id: string
  retrievalItemId: string
  reviewedAt: string
  prompt: string
  exerciseType: string
  answer: string
  followUpAnswer: string | null
  evaluation: AnswerEvaluation
  confirmedRating: ReviewRating
  resultingDueAt?: string | null
  resultingState?: string | null
}

async function request<T>(
  token: string,
  path: string,
  method = 'GET',
  body?: unknown,
  options?: { keepalive?: boolean },
): Promise<T> {
  const response = await fetch(apiUrl(path), {
    method,
    cache: 'no-store',
    ...(options?.keepalive ? { keepalive: true } : {}),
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
    const problem = await response.json().catch(() => null)
    if (typeof problem?.detail === 'string') throw new Error(problem.detail)
    if (typeof problem?.message === 'string') throw new Error(problem.message)
    throw new Error('The review API could not complete the request. Please try again.')
  }
  if (response.status === 204) return null as T
  return response.json() as Promise<T>
}

export interface DueTopicSummary {
  conceptId: string
  conceptName: string
  subject: string | null
  topic: string | null
  dueCount: number
  overdueCount: number
  newCount: number
  earliestDueAt: string
  lowestRetrievability: number | null
}

export interface DueReviewsSummary {
  totalDueCount: number
  overdueCount: number
  newCount: number
  estimatedSessionLimit: number
  remainingBacklogCount: number
  topics: DueTopicSummary[]
  upcomingNewCount?: number
  cappedNewCount?: number
  nextDueAt?: string | null
}

export function getDueSummary(token: string): Promise<DueReviewsSummary> {
  return request(token, '/api/v1/review-sessions/due')
}

export function startOrResumeReview(
  token: string,
  conceptId?: string | null,
  includeEarlyNew = false,
): Promise<ReviewSession | null> {
  const body =
    conceptId || includeEarlyNew
      ? {
          ...(conceptId ? { conceptId } : {}),
          ...(includeEarlyNew ? { includeEarlyNew: true } : {}),
        }
      : undefined
  return request(
    token,
    '/api/v1/review-sessions/daily',
    'POST',
    body,
  )
}

export function endReviewSession(token: string, sessionId: string): Promise<ReviewSession> {
  return request(token, `/api/v1/review-sessions/${sessionId}/end`, 'POST')
}

export function submitReviewAnswer(
  token: string,
  sessionId: string,
  sessionItemId: string,
  answer: string,
  isFollowUp: boolean,
): Promise<ReviewSession> {
  return request(token, `/api/v1/review-sessions/${sessionId}/answers`, 'POST', {
    sessionItemId,
    answer,
    isFollowUp,
  })
}

export function confirmReviewRating(
  token: string,
  sessionId: string,
  sessionItemId: string,
  rating: ReviewRating,
  options?: { keepalive?: boolean },
): Promise<ReviewSession> {
  return request(
    token,
    `/api/v1/review-sessions/${sessionId}/confirm`,
    'POST',
    {
      sessionItemId,
      rating,
    },
    options,
  )
}

export function getReviewHistory(token: string): Promise<{ items: ReviewHistoryItem[] }> {
  return request(token, '/api/v1/review-sessions/history?limit=20')
}

const REVIEW_DRAFT_STORAGE_PREFIX = 'learning-platform.review-draft:'
const REVIEW_DRAFT_OWNER_KEY = 'learning-platform.review-draft-owner'

function reviewDraftKey(sessionItemId: string, isFollowUp: boolean, userId?: string | null): string {
  const scope = userId ? `${userId}:` : ''
  return `${REVIEW_DRAFT_STORAGE_PREFIX}${scope}${sessionItemId}:${isFollowUp ? 'followup' : 'initial'}`
}

export function readReviewDraft(sessionItemId: string, isFollowUp: boolean, userId?: string | null): string {
  if (typeof window === 'undefined') return ''
  try {
    return window.sessionStorage.getItem(reviewDraftKey(sessionItemId, isFollowUp, userId)) ?? ''
  } catch {
    return ''
  }
}

export function hasReviewDraft(userId?: string | null): boolean {
  if (typeof window === 'undefined') return false
  try {
    const expectedPrefix = userId
      ? `${REVIEW_DRAFT_STORAGE_PREFIX}${userId}:`
      : REVIEW_DRAFT_STORAGE_PREFIX
    for (let i = 0; i < window.sessionStorage.length; i += 1) {
      const key = window.sessionStorage.key(i)
      if (!key || !key.startsWith(expectedPrefix)) continue
      const value = window.sessionStorage.getItem(key)
      if (value && value.trim().length > 0) return true
    }
    return false
  } catch {
    return false
  }
}

export function writeReviewDraft(
  sessionItemId: string,
  isFollowUp: boolean,
  value: string,
  userId?: string | null,
): void {
  if (typeof window === 'undefined') return
  try {
    const key = reviewDraftKey(sessionItemId, isFollowUp, userId)
    if (value) {
      if (userId) {
        window.sessionStorage.setItem(REVIEW_DRAFT_OWNER_KEY, userId)
      }
      window.sessionStorage.setItem(key, value)
    } else {
      window.sessionStorage.removeItem(key)
    }
  } catch {
    // Ignore storage unavailability (private browsing / restricted environments)
  }
}

export function removeReviewDraft(
  sessionItemId: string,
  isFollowUp?: boolean,
  userId?: string | null,
): void {
  if (typeof window === 'undefined') return
  try {
    if (isFollowUp === undefined) {
      window.sessionStorage.removeItem(reviewDraftKey(sessionItemId, false, userId))
      window.sessionStorage.removeItem(reviewDraftKey(sessionItemId, true, userId))
    } else {
      window.sessionStorage.removeItem(reviewDraftKey(sessionItemId, isFollowUp, userId))
    }
  } catch {
    // Ignore storage unavailability
  }
}

export function clearReviewDrafts(): void {
  if (typeof window === 'undefined') return
  try {
    const keys: string[] = []
    for (let i = 0; i < window.sessionStorage.length; i += 1) {
      const key = window.sessionStorage.key(i)
      if (key && (key.startsWith(REVIEW_DRAFT_STORAGE_PREFIX) || key === REVIEW_DRAFT_OWNER_KEY)) {
        keys.push(key)
      }
    }
    for (const key of keys) {
      window.sessionStorage.removeItem(key)
    }
  } catch {
    // Ignore storage unavailability
  }
}

export function syncReviewDraftOwner(userId: string | null): void {
  if (typeof window === 'undefined') return
  try {
    if (!userId) {
      clearReviewDrafts()
      return
    }
    const storedOwner = window.sessionStorage.getItem(REVIEW_DRAFT_OWNER_KEY)
    if (storedOwner && storedOwner !== userId) {
      clearReviewDrafts()
    } else {
      const expectedPrefix = `${REVIEW_DRAFT_STORAGE_PREFIX}${userId}:`
      const foreignKeys: string[] = []
      for (let i = 0; i < window.sessionStorage.length; i += 1) {
        const key = window.sessionStorage.key(i)
        if (key && key.startsWith(REVIEW_DRAFT_STORAGE_PREFIX) && !key.startsWith(expectedPrefix)) {
          foreignKeys.push(key)
        }
      }
      for (const key of foreignKeys) {
        window.sessionStorage.removeItem(key)
      }
    }
    window.sessionStorage.setItem(REVIEW_DRAFT_OWNER_KEY, userId)
  } catch {
    // Ignore storage unavailability
  }
}

