// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ReviewFlow } from './ReviewFlow'
import type { AnswerEvaluation, ReviewSession } from './reviewSessions'

const evaluation = (followUpQuestion: string | null = null): AnswerEvaluation => ({
  contractVersion: '1.0',
  correctness: 'PartiallyCorrect',
  completeness: 'Partial',
  conceptualUnderstanding: 'Partial',
  relevance: 'Relevant',
  omissions: [{ description: 'Explain how examples are used.', evidence: 'learns patterns from examples' }],
  misconceptions: [{
    description: 'Networks do not store exact examples.',
    evidence: 'A network learns patterns from examples.',
    learnerAnswerQuote: 'It memorizes each example.',
  }],
  evidenceUsed: ['learns patterns from examples'],
  feedback: 'You recalled the main idea; explain how examples are used.',
  suggestedRating: 'Good',
  confidence: 0.9,
  followUpQuestion,
  followUpPurposeful: followUpQuestion !== null,
})

const session = (
  item: Partial<NonNullable<ReviewSession['currentItem']>> | null = {},
  progress: Partial<ReviewSession['progress']> = {},
): ReviewSession => ({
  id: 'session-1',
  startedAt: '2026-01-01T00:00:00Z',
  completedAt: item === null ? '2026-01-01T00:10:00Z' : null,
  currentItem: item === null
    ? null
    : {
        sessionItemId: 'session-item-1',
        retrievalItemId: 'retrieval-1',
        prompt: 'What does a neural network learn?',
        exerciseType: 'Recall',
        isNew: false,
        position: 0,
        answer: null,
        followUpAnswer: null,
        evaluation: null,
        ...item,
      },
  progress: { currentItemNumber: item === null ? null : 1, completedItems: 0, totalItems: 2, ...progress },
})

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
  cleanup()
  vi.unstubAllGlobals()
})

describe('review flow', () => {
  it('shows one question, asks only purposeful follow-ups, toggles collapsible evidence, and confirms an overridden rating', async () => {
    const evaluated = session({ answer: 'A model that learns.', evaluation: evaluation('Why does it use examples?') })
    const readyToConfirm = session({
      answer: 'A model that learns.',
      followUpAnswer: 'Examples help it find patterns.',
      evaluation: evaluation(),
    }, { completedItems: 0, currentItemNumber: 1 })
    const nextItem = session({
      sessionItemId: 'session-item-2',
      retrievalItemId: 'retrieval-2',
      prompt: 'What is backpropagation?',
      position: 1,
      answer: null,
      followUpAnswer: null,
      evaluation: null,
    }, { completedItems: 1, currentItemNumber: 2 })
    fetchMock.mockResolvedValueOnce(response(session()))
      .mockResolvedValueOnce(response(evaluated))
      .mockResolvedValueOnce(response(readyToConfirm))
      .mockResolvedValueOnce(response(nextItem))
      .mockResolvedValueOnce(response({
        items: [{
          id: 'review-1',
          retrievalItemId: 'retrieval-1',
          reviewedAt: '2026-01-01T00:00:00Z',
          prompt: 'What does a neural network learn?',
          exerciseType: 'Recall',
          answer: 'A model that learns.',
          followUpAnswer: 'Examples help it find patterns.',
          evaluation: evaluation(),
          confirmedRating: 'Hard',
        }],
      }))
    render(<ReviewFlow token="access" />)

    expect(screen.queryByText(/active answer and the current question/)).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    expect(await screen.findByText('What does a neural network learn?')).toBeTruthy()
    expect(screen.queryByText('What is backpropagation?')).toBeNull()
    fireEvent.change(screen.getByLabelText('Your answer'), { target: { value: 'A model that learns.' } })
    fireEvent.click(screen.getByRole('button', { name: 'Submit answer' }))

    expect(await screen.findByText('Why does it use examples?')).toBeTruthy()
    expect(screen.queryByRole('radio', { name: 'Good' })).toBeNull()
    fireEvent.change(screen.getByLabelText('Follow-up answer'), {
      target: { value: 'Examples help it find patterns.' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Submit follow-up' }))

    expect(await screen.findByText(/You recalled the main idea/)).toBeTruthy()
    expect(screen.getByText('Correctness: PartiallyCorrect')).toBeTruthy()
    expect(screen.getByText('Completeness: Partial')).toBeTruthy()
    expect(screen.getByText('Conceptual understanding: Partial')).toBeTruthy()
    expect(screen.getByText('Relevance: Relevant')).toBeTruthy()
    expect(screen.getByText('Suggested')).toBeTruthy()
    expect(screen.getByText('You wrote: “It memorizes each example.”.')).toBeTruthy()
    expect(screen.getByText(
      'Approved-material correction: Networks do not store exact examples.',
    )).toBeTruthy()
    expect(screen.getByText(/Suggested recall rating \(advisory\):/).textContent).toBe(
      'Suggested recall rating (advisory): Good',
    )

    const evidenceToggle = screen.getByRole('button', { name: 'Source evidence (1)' })
    expect(evidenceToggle.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(evidenceToggle)
    expect(screen.getByRole('button', { name: 'Hide source evidence' }).getAttribute('aria-expanded')).toBe('true')
    expect(screen.getByText('“learns patterns from examples”')).toBeTruthy()

    fireEvent.click(screen.getByLabelText('Hard'))
    expect((screen.getByLabelText('Hard') as HTMLInputElement).checked).toBe(true)
    fireEvent.click(screen.getByRole('button', { name: 'Confirm rating' }))

    expect(await screen.findByText('What is backpropagation?')).toBeTruthy()
    expect(screen.queryByText('What does a neural network learn?')).toBeNull()
    expect(fetchMock).toHaveBeenNthCalledWith(3, '/api/v1/review-sessions/session-1/answers', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'access', 'Content-Type': 'application/json' },
      body: JSON.stringify({
        sessionItemId: 'session-item-1',
        answer: 'Examples help it find patterns.',
        isFollowUp: true,
      }),
    })
    expect(fetchMock).toHaveBeenNthCalledWith(4, '/api/v1/review-sessions/session-1/confirm', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'access', 'Content-Type': 'application/json' },
      body: JSON.stringify({ sessionItemId: 'session-item-1', rating: 'Hard' }),
    })

    fireEvent.click(screen.getByRole('button', { name: 'Show review history' }))
    expect(await screen.findByText('What does a neural network learn? — Hard')).toBeTruthy()
  })

  it('submits answers with Ctrl+Enter or Cmd+Enter and selects FSRS ratings with keys 1-4', async () => {
    const evaluated = session({ answer: 'A learned model.', evaluation: evaluation() })
    const completed = session(null, { completedItems: 1, totalItems: 1 })
    fetchMock.mockResolvedValueOnce(response(session({}, { totalItems: 1 })))
      .mockResolvedValueOnce(response(evaluated))
      .mockResolvedValueOnce(response(completed))
    const onSessionComplete = vi.fn()
    render(<ReviewFlow token="access" onSessionComplete={onSessionComplete} />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    const input = await screen.findByLabelText('Your answer')
    expect(screen.getByText('Press Ctrl+Enter or Cmd+Enter to submit')).toBeTruthy()
    fireEvent.change(input, { target: { value: 'A learned model.' } })
    fireEvent.keyDown(input, { key: 'Enter', ctrlKey: true })

    expect(await screen.findByText(/You recalled the main idea/)).toBeTruthy()
    expect(screen.getByText('Confirm or change your recall rating (keys 1–4)')).toBeTruthy()
    expect(screen.getByText('1')).toBeTruthy()
    expect(screen.getByText('4')).toBeTruthy()
    expect((screen.getByLabelText('Good') as HTMLInputElement).checked).toBe(true)

    fireEvent.keyDown(window, { key: '4' })
    expect((screen.getByLabelText('Easy') as HTMLInputElement).checked).toBe(true)

    fireEvent.keyDown(window, { key: '1' })
    expect((screen.getByLabelText('Again') as HTMLInputElement).checked).toBe(true)

    fireEvent.click(screen.getByRole('button', { name: 'Confirm rating' }))
    expect(await screen.findByText('All caught up. No due items remain.')).toBeTruthy()
    expect(onSessionComplete).toHaveBeenCalledTimes(1)
  })

  it('resumes saved evaluation feedback and requires confirmation before advancing', async () => {
    fetchMock.mockResolvedValueOnce(response(session({
      answer: 'Saved answer',
      evaluation: evaluation(),
    })))
      .mockResolvedValueOnce(response(session({
        sessionItemId: 'session-item-2',
        prompt: 'Next question',
        position: 1,
        answer: null,
        evaluation: null,
      }, { completedItems: 1, currentItemNumber: 2 })))
    render(<ReviewFlow token="access" />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))

    expect(await screen.findByText(/You recalled the main idea/)).toBeTruthy()
    expect(screen.getByText('Saved answer')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Confirm rating' })).toBeTruthy()
    expect(screen.queryByLabelText('Your answer')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Confirm rating' }))

    expect(await screen.findByText('Next question')).toBeTruthy()
  })

  it('keeps the answer and schedule unconfirmed when evaluation is unavailable', async () => {
    fetchMock.mockResolvedValueOnce(response(session()))
      .mockResolvedValueOnce(response({
        detail: 'Answer evaluation is currently unavailable. Your answer was not submitted and your schedule is unchanged.',
      }, 503))
    render(<ReviewFlow token="access" />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByText('What does a neural network learn?')
    fireEvent.change(screen.getByLabelText('Your answer'), { target: { value: 'Keep this answer.' } })
    fireEvent.click(screen.getByRole('button', { name: 'Submit answer' }))

    expect(await screen.findByText(/evaluation is currently unavailable/i)).toBeTruthy()
    expect((screen.getByLabelText('Your answer') as HTMLInputElement).value).toBe('Keep this answer.')
    expect(screen.queryByRole('radio')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Confirm rating' })).toBeNull()
  })

  it('does not re-fetch or wipe an in-progress answer on token refresh when autoStart is enabled', async () => {
    fetchMock.mockResolvedValueOnce(response(session()))
    const { rerender } = render(<ReviewFlow token="access-1" autoStart />)

    expect(await screen.findByText('What does a neural network learn?')).toBeTruthy()
    fireEvent.change(screen.getByLabelText('Your answer'), { target: { value: 'Draft in progress' } })

    rerender(<ReviewFlow token="access-2" autoStart />)
    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect((screen.getByLabelText('Your answer') as HTMLInputElement).value).toBe('Draft in progress')
  })

  it('allows skipping an optional follow-up to confirm the FSRS rating directly', async () => {
    const evaluated = session({ answer: 'A model that learns.', evaluation: evaluation('Why does it use examples?') })
    const completed = session(null, { completedItems: 1, totalItems: 1 })
    fetchMock.mockResolvedValueOnce(response(session(undefined, { totalItems: 1 })))
      .mockResolvedValueOnce(response(evaluated))
      .mockResolvedValueOnce(response(completed))
    render(<ReviewFlow token="access" />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByText('What does a neural network learn?')
    fireEvent.change(screen.getByLabelText('Your answer'), { target: { value: 'A model that learns.' } })
    fireEvent.click(screen.getByRole('button', { name: 'Submit answer' }))

    expect(await screen.findByText('Why does it use examples?')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Confirm rating' })).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Skip follow-up' }))
    expect(await screen.findByRole('button', { name: 'Confirm rating' })).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Confirm rating' }))

    expect(await screen.findByText('Session complete')).toBeTruthy()
  })

  it('supports two conversational follow-up turns before rating confirmation', async () => {
    const turn1Eval = session({ answer: 'Initial answer', evaluation: evaluation('Follow-up 1?') })
    const turn2Eval = session({
      answer: 'Initial answer',
      followUpAnswer: 'Reply 1',
      followUpTurns: [{ question: 'Follow-up 1?', answer: 'Reply 1' }],
      evaluation: evaluation('Follow-up 2?'),
    })
    const finalEval = session({
      answer: 'Initial answer',
      followUpAnswer: 'Reply 2',
      followUpTurns: [
        { question: 'Follow-up 1?', answer: 'Reply 1' },
        { question: 'Follow-up 2?', answer: 'Reply 2' },
      ],
      evaluation: evaluation(null),
    })
    fetchMock.mockResolvedValueOnce(response(session()))
      .mockResolvedValueOnce(response(turn1Eval))
      .mockResolvedValueOnce(response(turn2Eval))
      .mockResolvedValueOnce(response(finalEval))
    render(<ReviewFlow token="access" />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByText('What does a neural network learn?')
    fireEvent.change(screen.getByLabelText('Your answer'), { target: { value: 'Initial answer' } })
    fireEvent.click(screen.getByRole('button', { name: 'Submit answer' }))

    expect(await screen.findByText('Follow-up 1?')).toBeTruthy()
    fireEvent.change(screen.getByLabelText('Follow-up answer'), { target: { value: 'Reply 1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Submit follow-up' }))

    expect(await screen.findByText('Follow-up 2?')).toBeTruthy()
    expect(screen.getByText('Reply 1')).toBeTruthy()
    fireEvent.change(screen.getByLabelText('Follow-up answer'), { target: { value: 'Reply 2' } })
    fireEvent.click(screen.getByRole('button', { name: 'Submit follow-up' }))

    expect(await screen.findByRole('button', { name: 'Confirm rating' })).toBeTruthy()
    expect(screen.getByText('Reply 2')).toBeTruthy()
  })

  it('supports post-hoc editing and deactivating a questionable retrieval item during review', async () => {
    fetchMock
      .mockResolvedValueOnce(response({
        items: [{
          id: 'review-1',
          retrievalItemId: 'retrieval-1',
          reviewedAt: '2026-01-01T00:00:00Z',
          prompt: 'What does a neural network learn?',
          exerciseType: 'Recall',
          answer: 'Patterns.',
          followUpAnswer: null,
          evaluation: evaluation(),
          confirmedRating: 'Good',
        }],
      }))
      .mockResolvedValueOnce(response({
        id: 'retrieval-1',
        sourceId: 'source-1',
        prompt: 'What does a neural network learn?',
        exerciseType: 'Recall',
        referenceAnswer: 'Patterns from training examples.',
        evaluationRubric: 'Must mention patterns.',
        concepts: [],
        relationship: null,
        isActive: true,
        createdAt: '2026-01-01T00:00:00Z',
        updatedAt: '2026-01-01T00:00:00Z',
      }))
      .mockResolvedValueOnce(response(null, 204))
      .mockResolvedValueOnce(response(null, 204))

    render(<ReviewFlow token="access" />)

    fireEvent.click(screen.getByRole('button', { name: 'Show review history' }))
    expect(await screen.findByText(/What does a neural network learn\? — Good/)).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Edit / deactivate' }))
    expect(await screen.findByDisplayValue('Patterns from training examples.')).toBeTruthy()

    fireEvent.change(screen.getByLabelText('Reference answer'), {
      target: { value: 'Updated reference answer.' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Save item' }))
    expect(await screen.findByText('Retrieval item updated.')).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(3, '/api/v1/retrieval-items/retrieval-1', {
      method: 'PATCH',
      cache: 'no-store',
      headers: { Authorization: 'Bearer access', 'Content-Type': 'application/json' },
      body: JSON.stringify({
        prompt: 'What does a neural network learn?',
        exerciseType: 'Recall',
        referenceAnswer: 'Updated reference answer.',
        evaluationRubric: 'Must mention patterns.',
      }),
    })

    fireEvent.click(screen.getByRole('button', { name: 'Deactivate item' }))
    expect(await screen.findByText('Retrieval item deactivated.')).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(4, '/api/v1/retrieval-items/retrieval-1/deactivate', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer access' },
    })
  })

  it('displays Recall review heading, predicted FSRS intervals on all 4 ratings, and post-rating next recall confirmation', async () => {
    const ratingPreviews = {
      Again: { nextDueAt: '2026-12-12T12:00:00Z', intervalDays: 1, intervalHours: 24 },
      Hard: { nextDueAt: '2026-12-13T12:00:00Z', intervalDays: 2, intervalHours: 48 },
      Good: { nextDueAt: '2026-12-15T12:00:00Z', intervalDays: 4, intervalHours: 96 },
      Easy: { nextDueAt: '2026-12-19T12:00:00Z', intervalDays: 8, intervalHours: 192 },
    }
    const evaluated = session({
      answer: 'A neural network learns patterns.',
      evaluation: evaluation(),
      ratingPreviews,
    })
    const confirmedNext: ReviewSession = {
      ...session({
        sessionItemId: 'session-item-2',
        retrievalItemId: 'retrieval-2',
        prompt: 'What is gradient descent?',
        position: 1,
        answer: null,
        evaluation: null,
      }, { completedItems: 1, currentItemNumber: 2, totalItems: 2 }),
      lastConfirmedSchedule: {
        state: 'Review',
        nextDueAt: '2026-12-15T12:00:00Z',
        stability: 4.2,
        difficulty: 3.1,
        rating: 'Good',
        reviewedAt: '2026-12-11T12:00:00Z',
      },
      remainingDueCount: 1,
    }
    fetchMock
      .mockResolvedValueOnce(response(session({ ratingPreviews })))
      .mockResolvedValueOnce(response(evaluated))
      .mockResolvedValueOnce(response(confirmedNext))

    render(<ReviewFlow token="access" />)

    expect(screen.getByRole('heading', { name: 'Recall review' })).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByText('What does a neural network learn?')

    fireEvent.change(screen.getByLabelText('Your answer'), {
      target: { value: 'A neural network learns patterns.' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Submit answer' }))

    expect(await screen.findByText('Next recall: 1d')).toBeTruthy()
    expect(screen.getByText('Next recall: 2d')).toBeTruthy()
    expect(screen.getByText('Next recall: 4d')).toBeTruthy()
    expect(screen.getByText('Next recall: 8d')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Confirm rating' }))

    expect(await screen.findByText(/Scheduled next recall in 4 days/)).toBeTruthy()
    expect(screen.getByText('What is gradient descent?')).toBeTruthy()
  })

  it('supports End session and shows remaining due count with Continue reviewing instead of claiming no due items remain', async () => {
    const endedSession: ReviewSession = {
      ...session(null, { completedItems: 1, totalItems: 3 }),
      remainingDueCount: 3,
    }
    const resumedSession = session({
      sessionItemId: 'session-item-3',
      prompt: 'Resumed recall item?',
    }, { completedItems: 0, totalItems: 3 })

    fetchMock
      .mockResolvedValueOnce(response(session({}, { completedItems: 1, currentItemNumber: 2, totalItems: 3 })))
      .mockResolvedValueOnce(response(endedSession))
      .mockResolvedValueOnce(response(resumedSession))

    const onSessionComplete = vi.fn()
    render(<ReviewFlow token="access" onSessionComplete={onSessionComplete} />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByText('What does a neural network learn?')

    fireEvent.click(screen.getByRole('button', { name: 'End session' }))

    expect(await screen.findByRole('heading', { name: 'Session ended' })).toBeTruthy()
    expect(screen.getByText('3 due items remain for recall.')).toBeTruthy()
    expect(screen.queryByText(/No due items remain/i)).toBeNull()
    expect(onSessionComplete).toHaveBeenCalledTimes(1)
    expect(fetchMock).toHaveBeenNthCalledWith(2, '/api/v1/review-sessions/session-1/end', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer access' },
    })

    fireEvent.click(screen.getByRole('button', { name: 'Continue reviewing' }))
    expect(await screen.findByText('Resumed recall item?')).toBeTruthy()
  })

  it('shows remaining due count on session completion when more items are due and shows resulting next recall in history', async () => {
    const completedWithMoreDue: ReviewSession = {
      ...session(null, { completedItems: 1, totalItems: 1 }),
      remainingDueCount: 2,
    }
    fetchMock
      .mockResolvedValueOnce(response(session({ answer: 'Saved answer', evaluation: evaluation() }, { totalItems: 1 })))
      .mockResolvedValueOnce(response(completedWithMoreDue))
      .mockResolvedValueOnce(response({
        items: [{
          id: 'review-1',
          retrievalItemId: 'retrieval-1',
          reviewedAt: '2026-12-11T12:00:00Z',
          prompt: 'What does a neural network learn?',
          exerciseType: 'Recall',
          answer: 'Saved answer',
          followUpAnswer: null,
          evaluation: evaluation(),
          confirmedRating: 'Good',
          resultingDueAt: '2099-12-15T12:00:00Z',
          resultingState: 'Review',
        }],
      }))

    render(<ReviewFlow token="access" />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByRole('button', { name: 'Confirm rating' })
    fireEvent.click(screen.getByRole('button', { name: 'Confirm rating' }))

    expect(await screen.findByRole('heading', { name: 'Session complete' })).toBeTruthy()
    expect(screen.getByText('2 due items remain for recall.')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Continue reviewing' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Show review history' }))
    expect(await screen.findByText('Review')).toBeTruthy()
    expect(screen.getByText(/Next recall:.*2099/)).toBeTruthy()
  })

  it('hides desktop keyboard shortcut hints on mobile viewports while keeping keyboard shortcuts functional', async () => {
    vi.stubGlobal('matchMedia', vi.fn().mockImplementation((query: string) => ({
      matches: query.includes('max-width'),
      media: query,
      onchange: null,
      addListener: vi.fn(),
      removeListener: vi.fn(),
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
      dispatchEvent: vi.fn(),
    })))

    const evaluated = session({ answer: 'A learned model.', evaluation: evaluation() })
    fetchMock.mockResolvedValueOnce(response(session({}, { totalItems: 1 })))
      .mockResolvedValueOnce(response(evaluated))

    render(<ReviewFlow token="access" />)
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))

    const input = await screen.findByLabelText('Your answer')
    expect(screen.queryByText('Press Ctrl+Enter or Cmd+Enter to submit')).toBeNull()

    fireEvent.change(input, { target: { value: 'A learned model.' } })
    fireEvent.keyDown(input, { key: 'Enter', metaKey: true })

    expect(await screen.findByText(/You recalled the main idea/)).toBeTruthy()
    expect(screen.getByText('Confirm or change your recall rating')).toBeTruthy()
    expect(screen.queryByText(/\(keys 1–4\)/)).toBeNull()
    expect(screen.queryByText('1')).toBeNull()
    expect(screen.queryByText('2')).toBeNull()
    expect(screen.queryByText('3')).toBeNull()
    expect(screen.queryByText('4')).toBeNull()

    fireEvent.keyDown(window, { key: '4' })
    expect((screen.getByLabelText('Easy') as HTMLInputElement).checked).toBe(true)
  })

  it('shows a clear empty-state notice on 204 No Content and clears it on later session start or error', async () => {
    fetchMock
      .mockResolvedValueOnce(response(null, 204))
      .mockResolvedValueOnce(response(session()))
      .mockResolvedValueOnce(response(null, 204))
      .mockResolvedValueOnce(response({ detail: 'Review service unavailable.' }, 503))

    render(<ReviewFlow token="access" />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))

    const status = await screen.findByRole('status')
    expect(status.textContent).toContain('No items are due for recall right now.')
    expect(screen.queryByRole('alert')).toBeNull()
    expect(screen.getByRole('button', { name: 'Start or resume review' })).toBeTruthy()

    // Subsequent successful session start clears the empty-state notice
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    expect(await screen.findByText('What does a neural network learn?')).toBeTruthy()
    expect(screen.queryByText('No items are due for recall right now.')).toBeNull()

    // Verify error clears a previously shown empty-state notice
    cleanup()
    render(<ReviewFlow token="access" />)
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    expect(await screen.findByText('No items are due for recall right now.')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    expect(await screen.findByText('Review service unavailable.')).toBeTruthy()
    expect(screen.queryByText('No items are due for recall right now.')).toBeNull()
  })

  it('shows the same empty-state feedback when autoStart is enabled and no items are due', async () => {
    fetchMock.mockResolvedValueOnce(response(null, 204))

    render(<ReviewFlow token="access" autoStart />)

    const status = await screen.findByRole('status')
    expect(status.textContent).toContain('No items are due for recall right now.')
    expect(screen.getByRole('button', { name: 'Start or resume review' })).toBeTruthy()
  })

  it('differentiates between no active retrieval items and being caught up with future recalls', async () => {
    fetchMock.mockResolvedValueOnce(response(null, 204))
    render(<ReviewFlow token="access" activeRetrievalItems={0} nextDueAt={null} />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    const noItemsStatus = await screen.findByRole('status')
    expect(noItemsStatus.textContent).toContain('No active retrieval items yet.')
    expect(noItemsStatus.textContent).toContain('Sources → Review knowledge')

    cleanup()
    const nextDueAt = new Date(Date.now() + 24 * 3_600_000).toISOString()
    fetchMock.mockResolvedValueOnce(response(null, 204))
    render(<ReviewFlow token="access" activeRetrievalItems={4} nextDueAt={nextDueAt} />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    const caughtUpStatus = await screen.findByRole('status')
    expect(caughtUpStatus.textContent).toContain('No items are due for recall right now.')
    expect(caughtUpStatus.textContent).toMatch(/All caught up · next recall in/)
  })
})

