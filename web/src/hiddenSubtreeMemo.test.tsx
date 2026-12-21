// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { memo } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Session } from '@supabase/supabase-js'

const mocks = vi.hoisted(() => ({
  callback: undefined as ((event: string, session: Session | null) => void) | undefined,
  captureRenders: 0,
  reviewRenders: 0,
  captureProps: undefined as Record<string, unknown> | undefined,
}))

vi.mock('./auth', () => ({
  auth: {
    onAuthStateChange: (callback: typeof mocks.callback) => {
      mocks.callback = callback
      return { data: { subscription: { unsubscribe: vi.fn() } } }
    },
    signInWithPassword: vi.fn(),
    signUp: vi.fn(),
    resetPasswordForEmail: vi.fn(),
    signOut: vi.fn(),
  },
}))

vi.mock('./CaptureCard', () => ({
  CaptureCard: memo(function MockCaptureCard(props: Record<string, unknown>) {
    mocks.captureRenders += 1
    mocks.captureProps = props
    return <div>Mock CaptureCard</div>
  }),
}))

vi.mock('./ReviewFlow', () => ({
  ReviewFlow: memo(function MockReviewFlow() {
    mocks.reviewRenders += 1
    return <div>Mock ReviewFlow</div>
  }),
}))

import App from './App'

const response = (data: unknown, status = 200) => ({
  ok: status >= 200 && status < 300,
  status,
  json: async () => data,
})

const fetchMock = vi.fn()

const session = (id: string, token: string) =>
  ({ user: { id, email: 'learner@example.test' }, access_token: token }) as Session

beforeEach(() => {
  vi.clearAllMocks()
  mocks.captureRenders = 0
  mocks.reviewRenders = 0
  mocks.captureProps = undefined
  window.localStorage.clear()
  window.sessionStorage.clear()
  vi.stubGlobal('fetch', fetchMock)
  fetchMock.mockImplementation((url: string) => {
    if (url === '/api/v1/provider-consent') {
      return Promise.resolve(response({
        isGranted: true,
        disclosureVersion: '1',
        grantedAt: '2026-11-17T12:00:00Z',
        withdrawnAt: null,
      }))
    }
    if (url === '/api/v1/dashboard/progress') {
      return Promise.resolve(response({
        counts: {
          sources: 1,
          concepts: { total: 1, accepted: 1, needsReview: 0 },
          activeRetrievalItems: 2,
          due: { due: 0, overdue: 0 },
        },
        weeklyAccuracy: [],
        missedConcepts: [],
      }))
    }
    if (url === '/api/v1/review-sessions/due') {
      return Promise.resolve(response({
        totalDueCount: 0,
        overdueCount: 0,
        newCount: 0,
        estimatedSessionLimit: 20,
        remainingBacklogCount: 0,
        topics: [{
          conceptId: 'c1',
          conceptName: 'Raft',
          subject: 'Systems',
          topic: 'Consensus',
          dueCount: 0,
          overdueCount: 0,
          newCount: 0,
          earliestDueAt: '2026-12-22T00:00:00Z',
          lowestRetrievability: null,
        }],
      }))
    }
    if (url === '/api/v1/review-preferences') {
      return Promise.resolve(response({
        targetDurationMinutes: 10,
        maximumDueItemsPerSession: 20,
        maximumNewItemsPerUtcDay: 5,
        desiredRetention: 0.9,
      }))
    }
    return Promise.resolve(response({ items: [], totalCount: 0, offset: 0, limit: 20 }))
  })
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
  window.history.replaceState({}, '', '/')
})

describe('hidden subtree memoization (A11)', () => {
  it('keeps actual CaptureCard and ReviewFlow exports wrapped in React.memo and skips hidden re-renders on unrelated AppContent updates', async () => {
    const actualCapture = await vi.importActual<typeof import('./CaptureCard')>('./CaptureCard')
    const actualReview = await vi.importActual<typeof import('./ReviewFlow')>('./ReviewFlow')
    const REACT_MEMO_TYPE = Symbol.for('react.memo')
    expect((actualCapture.CaptureCard as unknown as { $$typeof?: symbol }).$$typeof).toBe(REACT_MEMO_TYPE)
    expect((actualReview.ReviewFlow as unknown as { $$typeof?: symbol }).$$typeof).toBe(REACT_MEMO_TYPE)

    render(<App />)
    act(() => mocks.callback?.('SIGNED_IN', session('user-1', 'access-1')))
    await screen.findByText('Mock CaptureCard')

    // Open Review once so both CaptureCard and ReviewFlow stay persistently mounted
    fireEvent.click(screen.getByRole('button', { name: 'Review' }))
    await screen.findByText('Mock ReviewFlow')

    // Move to Sources so both CaptureCard and ReviewFlow are hidden (display: none)
    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    await waitFor(() => {
      expect(screen.getByRole('heading', { name: 'Your sources' })).toBeTruthy()
    })

    const captureAfterHide = mocks.captureRenders
    const reviewAfterHide = mocks.reviewRenders

    // Unrelated AppContent updates: opening/closing shortcuts dialog and switching to Progress/Settings
    fireEvent.click(screen.getByRole('button', { name: 'Keyboard shortcuts and FSRS guide' }))
    await screen.findByRole('dialog', { name: 'Keyboard shortcuts & FSRS guide' })
    fireEvent.click(screen.getByRole('button', { name: 'Close' }))
    await waitFor(() => {
      expect(screen.queryByRole('dialog', { name: 'Keyboard shortcuts & FSRS guide' })).toBeNull()
    })

    fireEvent.click(screen.getByRole('button', { name: 'Progress' }))
    await screen.findByRole('heading', { name: 'Learning progress' })

    fireEvent.click(screen.getByRole('button', { name: 'Settings' }))
    await screen.findByRole('heading', { name: 'Settings' })

    expect(mocks.captureRenders).toBe(captureAfterHide)
    expect(mocks.reviewRenders).toBe(reviewAfterHide)
  })
})
