// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ReviewFlow } from './ReviewFlow'
import { clearReviewDrafts } from './reviewSessions'
import type { AnswerEvaluation, ReviewSession } from './reviewSessions'
import { SINGLE_KEY_SHORTCUTS_STORAGE_KEY, writeSingleKeyShortcutsEnabled } from './keyboardShortcuts'

const evaluation = (
  followUpQuestion: string | null = null,
  overrides: Partial<AnswerEvaluation> = {},
): AnswerEvaluation => ({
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
  ...overrides,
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
  clearReviewDrafts()
  window.localStorage.removeItem(SINGLE_KEY_SHORTCUTS_STORAGE_KEY)
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  vi.useRealTimers()
  cleanup()
  clearReviewDrafts()
  window.localStorage.removeItem(SINGLE_KEY_SHORTCUTS_STORAGE_KEY)
  vi.unstubAllGlobals()
})

describe('review flow', () => {
  it('shows one question, renders follow-ups chronologically before latest evaluation, toggles evidence & plain-English details, and confirms an overridden rating', async () => {
    const evaluated = session({ answer: 'A model that learns.', evaluation: evaluation('Why does it use examples?') })
    const readyToConfirm = session({
      answer: 'A model that learns.',
      followUpAnswer: 'Examples help it find patterns.',
      followUpTurns: [{ question: 'Why does it use examples?', answer: 'Examples help it find patterns.' }],
      evaluation: evaluation(null, {
        feedback: 'Great follow-up—examples guide parameter updates.',
      }),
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
    render(<ReviewFlow token="access" />)

    expect(screen.queryByText(/active answer and the current question/)).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    expect(await screen.findByText('What does a neural network learn?')).toBeTruthy()
    expect(screen.queryByText('What is backpropagation?')).toBeNull()
    // Valid heading hierarchy: question metadata renders as <p>, not <h6> (F15)
    expect(screen.getByText('Question 1 · Recall').tagName).toBe('P')
    // Review history stays hidden during an active recall item (F14)
    expect(screen.queryByRole('button', { name: 'Show review history' })).toBeNull()

    fireEvent.change(screen.getByLabelText('Your answer'), { target: { value: 'A model that learns.' } })
    fireEvent.click(screen.getByRole('button', { name: 'Submit answer' }))

    expect(await screen.findByText('Why does it use examples?')).toBeTruthy()
    expect(screen.getByText('Optional follow-up · turn 1 of 2')).toBeTruthy()
    expect(screen.getByText(/skip straight to rating with no penalty/i)).toBeTruthy()
    expect(screen.queryByRole('radio', { name: 'Good' })).toBeNull()
    fireEvent.change(screen.getByLabelText('Follow-up answer'), {
      target: { value: 'Examples help it find patterns.' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Submit follow-up' }))

    const latestFeedback = await screen.findByText('Great follow-up—examples guide parameter updates.')
    const followUpReply = screen.getByText('Examples help it find patterns.')
    // Chronological order: completed follow-up reply appears BEFORE latest evaluation (F1)
    expect(
      followUpReply.compareDocumentPosition(latestFeedback) & Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy()

    // Semantic verdict badge and inline per-finding source excerpts (F7, F8, F25)
    expect(screen.getByText('Partially recalled')).toBeTruthy()
    expect(screen.getByText('Suggested')).toBeTruthy()
    expect(screen.getByText('You wrote: “It memorizes each example.”.')).toBeTruthy()
    expect(screen.getByText(/Networks do not store exact examples\./)).toBeTruthy()
    expect(screen.getByText('Source excerpt: “A network learns patterns from examples.”')).toBeTruthy()
    expect(screen.getByText('From your notes: “learns patterns from examples”')).toBeTruthy()

    // Collapsible plain-English rubric details (F7, F8)
    const detailsToggle = screen.getByRole('button', { name: 'Evaluation details' })
    expect(detailsToggle.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(detailsToggle)
    expect(screen.getByRole('button', { name: 'Hide evaluation details' }).getAttribute('aria-expanded')).toBe('true')
    expect(screen.getByText('Correctness: Partially correct')).toBeTruthy()
    expect(screen.getByText('Completeness: Partial')).toBeTruthy()
    expect(screen.getByText('Conceptual understanding: Partial')).toBeTruthy()
    expect(screen.getByText('Relevance: Relevant')).toBeTruthy()

    const evidenceToggle = screen.getByRole('button', { name: 'Source evidence (1)' })
    expect(evidenceToggle.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(evidenceToggle)
    expect(screen.getByRole('button', { name: 'Hide source evidence' }).getAttribute('aria-expanded')).toBe('true')
    expect(screen.getByText('“learns patterns from examples”')).toBeTruthy()

    fireEvent.click(screen.getByLabelText('Hard'))
    expect((screen.getByLabelText('Hard') as HTMLInputElement).checked).toBe(true)
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Hard' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Continue now' }))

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
  })

  it('submits answers with Ctrl+Enter, selects FSRS ratings with keys 1-4, announces selection, and confirms with Enter', async () => {
    const ratingPreviews = {
      Again: { nextDueAt: '2026-12-12T12:00:00Z', intervalDays: 1, intervalHours: 24 },
      Hard: { nextDueAt: '2026-12-13T12:00:00Z', intervalDays: 2, intervalHours: 48 },
      Good: { nextDueAt: '2026-12-15T12:00:00Z', intervalDays: 4, intervalHours: 96 },
      Easy: { nextDueAt: '2026-12-19T12:00:00Z', intervalDays: 8, intervalHours: 192 },
    }
    const evaluated = session({ answer: 'A learned model.', evaluation: evaluation(), ratingPreviews })
    const completed = session(null, { completedItems: 1, totalItems: 1 })
    const futureNextDue = new Date(Date.now() + 48 * 3_600_000).toISOString()
    fetchMock.mockResolvedValueOnce(response(session({ ratingPreviews }, { totalItems: 1 })))
      .mockResolvedValueOnce(response(evaluated))
      .mockResolvedValueOnce(response(completed))
    const onSessionComplete = vi.fn()
    const onOpenCapture = vi.fn()
    const onOpenProgress = vi.fn()
    render(
      <ReviewFlow
        token="access"
        nextDueAt={futureNextDue}
        onOpenCapture={onOpenCapture}
        onOpenProgress={onOpenProgress}
        onSessionComplete={onSessionComplete}
      />,
    )

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    const input = await screen.findByLabelText('Your answer')
    expect(screen.getByText('Press Ctrl+Enter or Cmd+Enter to submit')).toBeTruthy()
    fireEvent.change(input, { target: { value: 'A learned model.' } })
    fireEvent.keyDown(input, { key: 'Enter', ctrlKey: true })

    expect(await screen.findByText(/You recalled the main idea/)).toBeTruthy()
    expect(screen.getByText('Confirm or change your recall rating (keys 1–4, Enter to confirm)')).toBeTruthy()
    expect((screen.getByLabelText('Good') as HTMLInputElement).checked).toBe(true)

    // Accessible radio descriptions include FSRS interval, effort anchor, and Suggested (F2)
    const goodRadio = screen.getByRole('radio', { name: 'Good' })
    expect(goodRadio.getAttribute('aria-describedby')).toContain('rating-interval-Good')
    expect(goodRadio.getAttribute('aria-describedby')).toContain('rating-desc-Good')
    expect(goodRadio.getAttribute('aria-describedby')).toContain('rating-suggested-Good')

    fireEvent.keyDown(window, { key: '4' })
    expect((screen.getByLabelText('Easy') as HTMLInputElement).checked).toBe(true)
    expect(screen.getByText('Selected Easy. Next recall in 8d.')).toBeTruthy()

    fireEvent.keyDown(window, { key: '1' })
    expect((screen.getByLabelText('Again') as HTMLInputElement).checked).toBe(true)
    expect(screen.getByRole('button', { name: 'Confirm Again · next in 1d' })).toBeTruthy()

    // Keyboard Enter starts the grace buffer; pressing Enter again flushes immediately (F3)
    fireEvent.keyDown(window, { key: 'Enter' })
    expect(await screen.findByText(/Saving Again rating · next recall in 1d/)).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Undo' })).toBeTruthy()
    fireEvent.keyDown(window, { key: 'Enter' })

    expect(await screen.findByText('All caught up. No due items remain.')).toBeTruthy()
    expect(screen.getByText('Completed 1 item in this session.')).toBeTruthy()
    expect(screen.getByLabelText('Session rating breakdown').textContent).toContain('1 Again')
    expect(screen.getByText(/Next recall in/)).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Capture notes' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'View progress' })).toBeTruthy()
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
    expect(screen.getByRole('button', { name: 'Confirm Good' })).toBeTruthy()
    expect(screen.queryByLabelText('Your answer')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Good' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Continue now' }))

    expect(await screen.findByText('Next question')).toBeTruthy()
  })

  it('keeps the answer inline with a Retry button when evaluation fails', async () => {
    const evaluated = session({ answer: 'Keep this answer.', evaluation: evaluation() })
    fetchMock.mockResolvedValueOnce(response(session()))
      .mockResolvedValueOnce(response({
        detail: 'Answer evaluation is currently unavailable. Your answer was not submitted and your schedule is unchanged.',
      }, 503))
      .mockResolvedValueOnce(response(evaluated))
    render(<ReviewFlow token="access" />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByText('What does a neural network learn?')
    fireEvent.change(screen.getByLabelText('Your answer'), { target: { value: 'Keep this answer.' } })
    fireEvent.click(screen.getByRole('button', { name: 'Submit answer' }))

    expect(await screen.findByText(/evaluation is currently unavailable/i)).toBeTruthy()
    expect((screen.getByLabelText('Your answer') as HTMLInputElement).value).toBe('Keep this answer.')
    expect(screen.queryByRole('radio')).toBeNull()

    // Inline Retry button retries without retyping (F5)
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByRole('button', { name: 'Confirm Good' })).toBeTruthy()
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

  it('allows skipping an optional follow-up and undoing the skip with preserved draft', async () => {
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
    fireEvent.change(screen.getByLabelText('Follow-up answer'), { target: { value: 'Partial follow-up draft' } })

    fireEvent.click(screen.getByRole('button', { name: 'Skip follow-up' }))
    expect(await screen.findByRole('button', { name: 'Confirm Good' })).toBeTruthy()

    // Reversible skip restores composer and draft (F19)
    fireEvent.click(screen.getByRole('button', { name: 'Answer follow-up instead' }))
    expect((await screen.findByLabelText('Follow-up answer') as HTMLInputElement).value).toBe('Partial follow-up draft')

    fireEvent.click(screen.getByRole('button', { name: 'Skip follow-up' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Confirm Good' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Continue now' }))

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

    expect(await screen.findByText('Optional follow-up · turn 2 of 2')).toBeTruthy()
    expect(screen.getByText('Follow-up 2?')).toBeTruthy()
    expect(screen.getByText('Reply 1')).toBeTruthy()
    fireEvent.change(screen.getByLabelText('Follow-up answer'), { target: { value: 'Reply 2' } })
    fireEvent.click(screen.getByRole('button', { name: 'Submit follow-up' }))

    expect(await screen.findByRole('button', { name: 'Confirm Good' })).toBeTruthy()
    expect(screen.getByText('Reply 2')).toBeTruthy()
  })

  it('supports collapsible timestamped review history and Dialog-based editing and confirmed deactivation', async () => {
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

    const historyToggle = screen.getByRole('button', { name: 'Show review history' })
    expect(historyToggle.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(historyToggle)

    expect(await screen.findByText('What does a neural network learn?')).toBeTruthy()
    expect(screen.getByText('Good')).toBeTruthy()
    expect(screen.getByText(/Reviewed /)).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Hide review history' }).getAttribute('aria-expanded')).toBe('true')

    fireEvent.click(screen.getByRole('button', { name: 'Edit item' }))
    const dialog = await screen.findByRole('dialog')
    expect(await within(dialog).findByDisplayValue('Patterns from training examples.')).toBeTruthy()
    expect(within(dialog).getByLabelText('Exercise type')).toBeTruthy()
    expect((within(dialog).getByRole('button', { name: 'Save item' }) as HTMLButtonElement).disabled).toBe(true)

    fireEvent.change(within(dialog).getByLabelText('Reference answer'), {
      target: { value: 'Updated reference answer.' },
    })
    expect((within(dialog).getByRole('button', { name: 'Save item' }) as HTMLButtonElement).disabled).toBe(false)
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save item' }))
    expect(await within(dialog).findByText('Question updated.')).toBeTruthy()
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

    // Deactivation requires confirmation explaining FSRS pause & preserved history (F4)
    fireEvent.click(within(dialog).getByRole('button', { name: 'Deactivate item' }))
    expect(within(dialog).getByText(/Deactivating pauses future FSRS recalls/)).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledTimes(3)
    fireEvent.click(within(dialog).getByRole('button', { name: 'Confirm deactivate' }))
    expect(await within(dialog).findByText(/Question deactivated\./)).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(4, '/api/v1/retrieval-items/retrieval-1/deactivate', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer access' },
    })

    fireEvent.click(within(dialog).getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    fireEvent.click(screen.getByRole('button', { name: 'Hide review history' }))
    expect(screen.getByRole('button', { name: 'Show review history' }).getAttribute('aria-expanded')).toBe('false')
  })

  it('spoiler-guards reference answer and rubric and deterministically disables editing during an unfinished session', async () => {
    fetchMock
      .mockResolvedValueOnce(response(session()))
      .mockResolvedValueOnce(response({
        id: 'retrieval-1',
        sourceId: 'source-1',
        prompt: 'What does a neural network learn?',
        exerciseType: 'Recall',
        referenceAnswer: 'Secret reference answer.',
        evaluationRubric: 'Secret rubric.',
        concepts: [],
        relationship: null,
        isActive: true,
        createdAt: '2026-01-01T00:00:00Z',
        updatedAt: '2026-01-01T00:00:00Z',
      }))

    render(<ReviewFlow token="access" />)
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByText('What does a neural network learn?')

    fireEvent.click(screen.getByRole('button', { name: 'Edit item' }))
    const dialog = await screen.findByRole('dialog')
    expect(
      within(dialog).getByText(
        'This item is in an unfinished review session. Complete or end the session before editing or changing its status.',
      ),
    ).toBeTruthy()
    expect(await within(dialog).findByRole('button', { name: 'Reveal reference answer & rubric' })).toBeTruthy()
    expect(within(dialog).queryByDisplayValue('Secret reference answer.')).toBeNull()
    expect((within(dialog).getByLabelText('Item prompt') as HTMLTextAreaElement).disabled).toBe(true)
    expect((within(dialog).getByRole('button', { name: 'Save item' }) as HTMLButtonElement).disabled).toBe(true)
    expect((within(dialog).getByRole('button', { name: 'Deactivate item' }) as HTMLButtonElement).disabled).toBe(true)

    fireEvent.click(within(dialog).getByRole('button', { name: 'Reveal reference answer & rubric' }))
    expect(within(dialog).getByDisplayValue('Secret reference answer.')).toBeTruthy()
    expect((within(dialog).getByLabelText('Reference answer') as HTMLTextAreaElement).disabled).toBe(true)

    fireEvent.click(within(dialog).getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it('displays Recall review heading, predicted FSRS intervals on all 4 ratings, contextual rating help, and post-rating next recall confirmation', async () => {
    const ratingPreviews = {
      Again: { nextDueAt: '2026-12-12T12:00:00Z', intervalDays: 1, intervalHours: 24 },
      Hard: { nextDueAt: '2026-12-13T12:00:00Z', intervalDays: 2, intervalHours: 48 },
      Good: { nextDueAt: '2026-12-15T12:00:00Z', intervalDays: 4, intervalHours: 96 },
      Easy: { nextDueAt: '2026-12-19T12:00:00Z', intervalDays: 8, intervalHours: 192 },
    }
    const evaluated = session({
      answer: 'A neural network learns patterns.',
      evaluation: evaluation(null, { correctness: 'Correct' }),
      ratingPreviews,
      schedule: {
        state: 'Review',
        due: '2026-12-08T12:00:00Z',
        lastReview: '2026-12-01T12:00:00Z',
        stability: 4.2,
        difficulty: 3.1,
        retrievability: 0.72,
      },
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

    render(<ReviewFlow token="access" conceptId="concept-nn" conceptName="Neural Networks" />)

    expect(screen.getByRole('heading', { name: 'Recall review' })).toBeTruthy()
    expect(screen.getByText('Topic: Neural Networks')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByText('What does a neural network learn?')

    fireEvent.change(screen.getByLabelText('Your answer'), {
      target: { value: 'A neural network learns patterns.' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Submit answer' }))

    expect(await screen.findByText('Solid recall')).toBeTruthy()
    expect(screen.getByText(/Last reviewed /)).toBeTruthy()
    expect(screen.getByText('Next recall: 1d')).toBeTruthy()
    expect(screen.getByText('Next recall: 2d')).toBeTruthy()
    expect(screen.getByText('Next recall: 4d')).toBeTruthy()
    expect(screen.getByText('Next recall: 8d')).toBeTruthy()

    // Contextual FSRS help disclosure (F22)
    fireEvent.click(screen.getByRole('button', { name: 'How ratings work' }))
    expect(screen.getByText(/calibrates your next review date, not a permanent grade/i)).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Confirm Good · next in 4d' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Continue now' }))

    expect(await screen.findByText(/Scheduled next recall in 4 days/)).toBeTruthy()
    expect(screen.getByText('What is gradient descent?')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Close' }))
    expect(screen.queryByText(/Scheduled next recall in 4 days/)).toBeNull()
  })

  it('requires confirmation before End session, warns on unsaved drafts, and shows remaining due count with Continue reviewing', async () => {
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
    fireEvent.change(screen.getByLabelText('Your answer'), { target: { value: 'Unsaved answer text' } })

    fireEvent.click(screen.getByRole('button', { name: 'End session' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText(/Your completed reviews are already saved/)).toBeTruthy()
    expect(within(dialog).getByText(/unsubmitted answer draft/i)).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledTimes(1)

    fireEvent.click(within(dialog).getByRole('button', { name: 'End session' }))

    expect(await screen.findByRole('heading', { name: 'Session ended' })).toBeTruthy()
    expect(screen.getByText('3 due items remain for recall.')).toBeTruthy()
    expect(screen.queryByText(/No due items remain/i)).toBeNull()
    // Header progress bar/chip hidden once session has ended (F24)
    expect(screen.queryByLabelText('Session progress')).toBeNull()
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
    await screen.findByRole('button', { name: 'Confirm Good' })
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Good' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Continue now' }))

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
    expect(screen.queryByText(/\(keys 1–4/)).toBeNull()
    expect(screen.queryByText('1')).toBeNull()
    expect(screen.queryByText('2')).toBeNull()
    expect(screen.queryByText('3')).toBeNull()
    expect(screen.queryByText('4')).toBeNull()

    fireEvent.keyDown(window, { key: '4' })
    expect((screen.getByLabelText('Easy') as HTMLInputElement).checked).toBe(true)
  })

  it('shows a clear empty-state notice on 204 No Content, hides the dead-end start button, and clears it when dueCount becomes positive or on error', async () => {
    const onOpenCapture = vi.fn()
    fetchMock
      .mockResolvedValueOnce(response(null, 204))
      .mockResolvedValueOnce(response({ detail: 'Review service unavailable.' }, 503))

    const { rerender } = render(<ReviewFlow token="access" onOpenCapture={onOpenCapture} />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))

    const status = await screen.findByRole('status')
    expect(status.textContent).toContain('No items are due for recall right now.')
    expect(screen.queryByRole('alert')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Start or resume review' })).toBeNull()
    expect(screen.getByRole('button', { name: 'Capture notes' })).toBeTruthy()

    // When dueCount becomes positive later, the start CTA reappears without the caught-up notice
    rerender(<ReviewFlow token="access" dueCount={2} onOpenCapture={onOpenCapture} />)
    expect(screen.queryByText('No items are due for recall right now.')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    expect(await screen.findByText('Review service unavailable.')).toBeTruthy()
    expect(screen.queryByText('No items are due for recall right now.')).toBeNull()
  })

  it('shows the same empty-state feedback and hides the dead-end start button when autoStart gets 204', async () => {
    fetchMock.mockResolvedValueOnce(response(null, 204))

    render(<ReviewFlow token="access" autoStart onOpenCapture={vi.fn()} />)

    const status = await screen.findByRole('status')
    expect(status.textContent).toContain('No items are due for recall right now.')
    expect(screen.queryByRole('button', { name: 'Start or resume review' })).toBeNull()
    expect(screen.getByRole('button', { name: 'Capture notes' })).toBeTruthy()
  })

  it('differentiates between no active retrieval items and being caught up with future recalls and offers clickable actions', async () => {
    const onOpenCapture = vi.fn()
    const onOpenSources = vi.fn()
    const onStartEarlyPractice = vi.fn()
    fetchMock.mockResolvedValueOnce(response(null, 204))
    render(
      <ReviewFlow
        token="access"
        activeRetrievalItems={0}
        nextDueAt={null}
        onOpenCapture={onOpenCapture}
        onOpenSources={onOpenSources}
      />,
    )

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    const noItemsStatus = await screen.findByRole('status')
    expect(noItemsStatus.textContent).toContain('No active retrieval items yet.')
    fireEvent.click(screen.getByRole('button', { name: 'Go to Capture' }))
    expect(onOpenCapture).toHaveBeenCalledTimes(1)
    fireEvent.click(screen.getByRole('button', { name: 'Open Sources' }))
    expect(onOpenSources).toHaveBeenCalledTimes(1)

    cleanup()
    const nextDueAt = new Date(Date.now() + 24 * 3_600_000).toISOString()
    render(
      <ReviewFlow
        token="access"
        dueCount={0}
        upcomingNewCount={3}
        activeRetrievalItems={4}
        nextDueAt={nextDueAt}
        onStartEarlyPractice={onStartEarlyPractice}
      />,
    )

    const caughtUpStatus = screen.getByRole('status')
    expect(caughtUpStatus.textContent).toContain('No items are due for recall right now.')
    expect(caughtUpStatus.textContent).toMatch(/All caught up · next recall in/)
    fireEvent.click(screen.getByRole('button', { name: 'Practice new items (3)' }))
    expect(onStartEarlyPractice).toHaveBeenCalledTimes(1)
  })

  it('retries failed review history fetch on a single Retry click without collapsing the panel', async () => {
    fetchMock
      .mockResolvedValueOnce(response({ detail: 'History temporarily unavailable.' }, 503))
      .mockResolvedValueOnce(response({
        items: [{
          id: 'review-retry-1',
          retrievalItemId: 'retrieval-retry-1',
          reviewedAt: '2026-12-11T12:00:00Z',
          prompt: 'What is active recall?',
          exerciseType: 'Recall',
          answer: 'Retrieving from memory.',
          followUpAnswer: null,
          evaluation: evaluation(),
          confirmedRating: 'Good',
        }],
      }))

    render(<ReviewFlow token="access" />)

    fireEvent.click(screen.getByRole('button', { name: 'Show review history' }))
    expect(await screen.findByText('History temporarily unavailable.')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByText('What is active recall?')).toBeTruthy()
    expect(screen.queryByText('History temporarily unavailable.')).toBeNull()
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it('retries failed rating confirmation inline via Retry without losing the selected rating', async () => {
    const completed = session(null, { completedItems: 1, totalItems: 1 })
    fetchMock
      .mockResolvedValueOnce(response(session({ answer: 'Saved answer', evaluation: evaluation() }, { totalItems: 1 })))
      .mockResolvedValueOnce(response({ detail: 'Could not save review right now.' }, 503))
      .mockResolvedValueOnce(response(completed))

    render(<ReviewFlow token="access" />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByRole('button', { name: 'Confirm Good' })
    fireEvent.click(screen.getByLabelText('Easy'))
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Easy' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Continue now' }))

    expect(await screen.findByText('Could not save review right now.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }))

    expect(await screen.findByRole('heading', { name: 'Session complete' })).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(3, '/api/v1/review-sessions/session-1/confirm', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer access', 'Content-Type': 'application/json' },
      body: JSON.stringify({ sessionItemId: 'session-item-1', rating: 'Easy' }),
    })
  })

  it('never renders contradictory due and caught-up notices when dueCount later becomes positive', async () => {
    const { rerender } = render(<ReviewFlow token="access" dueCount={0} activeRetrievalItems={2} />)

    expect(await screen.findByText('No items are due for recall right now.')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Start or resume review' })).toBeNull()

    rerender(<ReviewFlow token="access" dueCount={2} overdueCount={1} activeRetrievalItems={2} />)
    expect(screen.getByText('2 items ready for recall')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Start or resume review' })).toBeTruthy()
    expect(screen.queryByText('No items are due for recall right now.')).toBeNull()
  })

  it('clears the topic scope chip after falling back via Continue with all due items', async () => {
    const endedTopicSession: ReviewSession = {
      ...session(null, { completedItems: 1, totalItems: 1 }),
      remainingDueCount: 2,
    }
    const allDueSession = session({
      sessionItemId: 'session-item-all-1',
      retrievalItemId: 'retrieval-all-1',
      prompt: 'What is HTTP idempotency?',
    }, { completedItems: 0, currentItemNumber: 1, totalItems: 2 })

    fetchMock
      .mockResolvedValueOnce(response(endedTopicSession))
      .mockResolvedValueOnce(response(null, 204))
      .mockResolvedValueOnce(response(allDueSession))

    render(<ReviewFlow token="access" conceptId="concept-nn" conceptName="Neural Networks" />)
    expect(screen.getByText('Topic: Neural Networks')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    const continueBtn = await screen.findByRole('button', { name: 'Continue with all due items' })
    fireEvent.click(continueBtn)

    expect(await screen.findByText('What is HTTP idempotency?')).toBeTruthy()
    expect(screen.queryByText('Topic: Neural Networks')).toBeNull()
  })

  it('hides portaled dialogs when ReviewFlow becomes hidden and omits partial rating breakdown on resumed sessions', async () => {
    const resumedEvaluated = session(
      { answer: 'Final answer', evaluation: evaluation() },
      { completedItems: 2, currentItemNumber: 3, totalItems: 3 },
    )
    const completedResumed = session(null, { completedItems: 3, totalItems: 3 })

    fetchMock
      .mockResolvedValueOnce(response(resumedEvaluated))
      .mockResolvedValueOnce(response(completedResumed))

    const { rerender } = render(<ReviewFlow token="access" isVisible />)
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByRole('button', { name: 'End session' })

    fireEvent.click(screen.getByRole('button', { name: 'End session' }))
    expect(await screen.findByRole('dialog')).toBeTruthy()

    rerender(<ReviewFlow token="access" isVisible={false} />)
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())

    rerender(<ReviewFlow token="access" isVisible />)
    const dialog = await screen.findByRole('dialog')
    fireEvent.click(within(dialog).getByRole('button', { name: 'Keep reviewing' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())

    fireEvent.click(screen.getByRole('button', { name: 'Confirm Good' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Continue now' }))
    expect(await screen.findByRole('heading', { name: 'Session complete' })).toBeTruthy()
    expect(screen.getByText('Completed 3 items in this session.')).toBeTruthy()
    expect(screen.queryByLabelText('Session rating breakdown')).toBeNull()
  })

  it('focuses the top of evaluation feedback instead of the bottom radio and uses non-punitive Again copy', async () => {
    const evaluated = session({
      answer: 'Uncertain answer',
      evaluation: evaluation(null, {
        correctness: 'Incorrect',
        feedback: 'Let us revisit how parameters update.',
        suggestedRating: 'Again',
      }),
    })
    fetchMock
      .mockResolvedValueOnce(response(session({}, { totalItems: 1 })))
      .mockResolvedValueOnce(response(evaluated))

    render(<ReviewFlow token="access" />)
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    const input = await screen.findByLabelText('Your answer')
    fireEvent.change(input, { target: { value: 'Uncertain answer' } })
    fireEvent.click(screen.getByRole('button', { name: 'Submit answer' }))

    const feedback = await screen.findByText('Let us revisit how parameters update.')
    const againRadio = screen.getByRole('radio', { name: 'Again' })
    expect(document.activeElement).not.toBe(againRadio)
    expect(document.activeElement?.contains(feedback)).toBe(true)

    expect(screen.getByText("Couldn't recall — review again soon")).toBeTruthy()
    expect(screen.queryByText('Failed recall')).toBeNull()

    // Single-key shortcuts still work while focus is on the evaluation block
    fireEvent.keyDown(window, { key: '4' })
    expect((screen.getByRole('radio', { name: 'Easy' }) as HTMLInputElement).checked).toBe(true)
  })

  it('respects the single-key keyboard shortcuts opt-out preference for 1-4 while keeping Enter active', async () => {
    writeSingleKeyShortcutsEnabled(false)
    fetchMock
      .mockResolvedValueOnce(response(session({ answer: 'A model.', evaluation: evaluation() }, { totalItems: 1 })))
      .mockResolvedValueOnce(response(session(null, { completedItems: 1, totalItems: 1 })))

    render(<ReviewFlow token="access" />)
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))

    expect(await screen.findByText('Confirm or change your recall rating (Enter to confirm)')).toBeTruthy()
    expect(screen.queryByText(/keys 1–4/)).toBeNull()

    // 1-4 are ignored when single-key shortcuts are disabled
    fireEvent.keyDown(window, { key: '1' })
    expect((screen.getByRole('radio', { name: 'Good' }) as HTMLInputElement).checked).toBe(true)
    expect((screen.getByRole('radio', { name: 'Again' }) as HTMLInputElement).checked).toBe(false)

    // Enter still starts and flushes confirmation
    fireEvent.keyDown(window, { key: 'Enter' })
    expect(await screen.findByText(/Saving Good rating/)).toBeTruthy()
  })

  it('uses scrollIntoView behavior auto when prefers-reduced-motion is reduce', async () => {
    vi.stubGlobal('matchMedia', vi.fn().mockImplementation((query: string) => ({
      matches: query.includes('prefers-reduced-motion: reduce'),
      media: query,
      onchange: null,
      addListener: vi.fn(),
      removeListener: vi.fn(),
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
      dispatchEvent: vi.fn(),
    })))
    const originalScrollIntoView = Object.getOwnPropertyDescriptor(Element.prototype, 'scrollIntoView')
    const scrollMock = vi.fn()
    Object.defineProperty(Element.prototype, 'scrollIntoView', {
      configurable: true,
      writable: true,
      value: scrollMock,
    })

    try {
      fetchMock
        .mockResolvedValueOnce(response(session()))
        .mockResolvedValueOnce(response({ detail: 'Evaluation unavailable.' }, 503))

      render(<ReviewFlow token="access" />)
      fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
      const input = await screen.findByLabelText('Your answer')
      fireEvent.change(input, { target: { value: 'Draft answer' } })
      fireEvent.click(screen.getByRole('button', { name: 'Submit answer' }))

      expect(await screen.findByText('Evaluation unavailable.')).toBeTruthy()
      await waitFor(() => {
        expect(scrollMock).toHaveBeenCalledWith({ block: 'nearest', behavior: 'auto' })
      })
    } finally {
      if (originalScrollIntoView) {
        Object.defineProperty(Element.prototype, 'scrollIntoView', originalScrollIntoView)
      } else {
        delete (Element.prototype as { scrollIntoView?: unknown }).scrollIntoView
      }
    }
  })

  it('supports pre-commit rating Undo inline in the rating footer via button and Ctrl+Z without sending /confirm', async () => {
    fetchMock.mockResolvedValueOnce(response(session({ answer: 'A model.', evaluation: evaluation() }, { totalItems: 2 })))

    render(<ReviewFlow token="access" />)
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    const confirmBtn = await screen.findByRole('button', { name: 'Confirm Good' })
    const ratingForm = confirmBtn.closest('form')
    expect(ratingForm).toBeTruthy()

    fireEvent.click(screen.getByLabelText('Again'))
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Again' }))

    // Pending status and Undo / Continue now live inside the rating confirmation footer (Finding 2)
    expect(await within(ratingForm!).findByText(/Saving Again rating/)).toBeTruthy()
    expect(within(ratingForm!).getByRole('button', { name: 'Undo' })).toBeTruthy()
    expect(within(ratingForm!).getByRole('button', { name: 'Continue now' })).toBeTruthy()
    expect((screen.getByRole('radio', { name: 'Again' }) as HTMLInputElement).disabled).toBe(true)
    expect(fetchMock).toHaveBeenCalledTimes(1)

    // Undo button cancels the pending commit and keeps Again selected
    fireEvent.click(within(ratingForm!).getByRole('button', { name: 'Undo' }))
    expect(screen.queryByText(/Saving Again rating/)).toBeNull()
    expect((screen.getByRole('radio', { name: 'Again' }) as HTMLInputElement).checked).toBe(true)
    expect((screen.getByRole('radio', { name: 'Again' }) as HTMLInputElement).disabled).toBe(false)
    expect(fetchMock).toHaveBeenCalledTimes(1)

    // Ctrl+Z also undoes a pending rating
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Again' }))
    expect(await screen.findByText(/Saving Again rating/)).toBeTruthy()
    fireEvent.keyDown(window, { key: 'z', ctrlKey: true })
    expect(screen.queryByText(/Saving Again rating/)).toBeNull()
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('flushes a pending rating commit after the grace timer and flushes safely on End session and closes End dialog if timer completes session', async () => {
    const nextItem = session({
      sessionItemId: 'session-item-2',
      retrievalItemId: 'retrieval-2',
      prompt: 'Next recall prompt?',
      answer: 'Saved second answer',
      evaluation: evaluation(),
      position: 1,
    }, { completedItems: 1, currentItemNumber: 2, totalItems: 2 })
    const completed = session(null, { completedItems: 2, totalItems: 2 })

    fetchMock
      .mockResolvedValueOnce(response(session({ answer: 'First answer', evaluation: evaluation() }, { totalItems: 2 })))
      .mockResolvedValueOnce(response(nextItem))
      .mockResolvedValueOnce(response(completed))

    vi.useFakeTimers({ shouldAdvanceTime: true })
    render(<ReviewFlow token="access" />)
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByRole('button', { name: 'Confirm Good' })

    fireEvent.click(screen.getByRole('button', { name: 'Confirm Good' }))
    expect(await screen.findByText(/Saving Good rating/)).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledTimes(1)

    // Advancing 5 seconds flushes automatically
    vi.advanceTimersByTime(5000)
    expect(await screen.findByText('Next recall prompt?')).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledTimes(2)

    // If the End session dialog is open when the timer completes the final item, it closes cleanly
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Good' }))
    expect(await screen.findByText(/Saving Good rating/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'End session' }))
    expect(await screen.findByRole('dialog')).toBeTruthy()
    vi.advanceTimersByTime(5000)
    expect(await screen.findByRole('heading', { name: 'Session complete' })).toBeTruthy()
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(fetchMock).toHaveBeenNthCalledWith(3, '/api/v1/review-sessions/session-1/confirm', expect.objectContaining({
      method: 'POST',
    }))
    expect(fetchMock).toHaveBeenCalledTimes(3)
  })

  it('flushes a pending final rating and skips redundant /end when confirming End session', async () => {
    fetchMock
      .mockResolvedValueOnce(response(session({ answer: 'Only answer', evaluation: evaluation() }, { totalItems: 1 })))
      .mockResolvedValueOnce(response(session(null, { completedItems: 1, totalItems: 1 })))

    render(<ReviewFlow token="access" />)
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByRole('button', { name: 'Confirm Good' })
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Good' }))
    expect(await screen.findByText(/Saving Good rating/)).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'End session' }))
    const dialog = await screen.findByRole('dialog')
    fireEvent.click(within(dialog).getByRole('button', { name: 'End session' }))
    expect(await screen.findByRole('heading', { name: 'Session complete' })).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(2, '/api/v1/review-sessions/session-1/confirm', expect.objectContaining({
      method: 'POST',
    }))
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it('flushes a pending rating with keepalive on pagehide and visibilitychange (hidden), and flushes on in-app navigation (isVisible false)', async () => {
    fetchMock
      .mockResolvedValueOnce(response(session({ answer: 'First answer', evaluation: evaluation() }, { totalItems: 2 })))
      .mockResolvedValueOnce(response(session({ sessionItemId: 'session-item-2', prompt: 'Next?' }, { completedItems: 1, currentItemNumber: 2 })))

    render(<ReviewFlow token="access" />)
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByRole('button', { name: 'Confirm Good' })
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Good' }))
    expect(await screen.findByText(/Saving Good rating/)).toBeTruthy()

    fireEvent(window, new Event('pagehide'))
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2))
    expect(fetchMock).toHaveBeenNthCalledWith(2, '/api/v1/review-sessions/session-1/confirm', expect.objectContaining({
      keepalive: true,
    }))

    // Verify visibilitychange -> hidden flushes with keepalive: true
    cleanup()
    fetchMock.mockReset()
    fetchMock
      .mockResolvedValueOnce(response(session({ answer: 'First answer', evaluation: evaluation() }, { totalItems: 2 })))
      .mockResolvedValueOnce(response(session({ sessionItemId: 'session-item-2', prompt: 'Next?' }, { completedItems: 1, currentItemNumber: 2 })))
    const originalVisibilityState = Object.getOwnPropertyDescriptor(document, 'visibilityState')
    try {
      render(<ReviewFlow token="access" />)
      fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
      await screen.findByRole('button', { name: 'Confirm Good' })
      fireEvent.click(screen.getByRole('button', { name: 'Confirm Good' }))
      expect(await screen.findByText(/Saving Good rating/)).toBeTruthy()

      Object.defineProperty(document, 'visibilityState', { configurable: true, value: 'hidden' })
      fireEvent(document, new Event('visibilitychange'))
      await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2))
      expect(fetchMock).toHaveBeenNthCalledWith(2, '/api/v1/review-sessions/session-1/confirm', expect.objectContaining({
        keepalive: true,
      }))
    } finally {
      if (originalVisibilityState) {
        Object.defineProperty(document, 'visibilityState', originalVisibilityState)
      } else {
        delete (document as { visibilityState?: DocumentVisibilityState }).visibilityState
      }
    }

    // Verify switching tabs (isVisible: true -> false) flushes immediately
    cleanup()
    fetchMock.mockReset()
    fetchMock
      .mockResolvedValueOnce(response(session({ answer: 'First answer', evaluation: evaluation() }, { totalItems: 2 })))
      .mockResolvedValueOnce(response(session({ sessionItemId: 'session-item-2', prompt: 'Next?' }, { completedItems: 1, currentItemNumber: 2 })))
    const { rerender } = render(<ReviewFlow token="access" isVisible />)
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    await screen.findByRole('button', { name: 'Confirm Good' })
    fireEvent.click(screen.getByRole('button', { name: 'Confirm Good' }))
    expect(await screen.findByText(/Saving Good rating/)).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledTimes(1)

    rerender(<ReviewFlow token="access" isVisible={false} />)
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2))
    expect(fetchMock).toHaveBeenNthCalledWith(2, '/api/v1/review-sessions/session-1/confirm', expect.objectContaining({
      method: 'POST',
    }))
  })

  it('guards unsaved edits when closing the Edit item dialog and resets warning after saving', async () => {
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

    render(<ReviewFlow token="access" />)
    fireEvent.click(screen.getByRole('button', { name: 'Show review history' }))
    await screen.findByText('What does a neural network learn?')
    fireEvent.click(screen.getByRole('button', { name: 'Edit item' }))
    const dialog = await screen.findByRole('dialog')
    await within(dialog).findByDisplayValue('Patterns from training examples.')

    fireEvent.change(within(dialog).getByLabelText('Item prompt'), {
      target: { value: 'Edited unsaved prompt?' },
    })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Close' }))

    expect(within(dialog).getByText(/unsaved changes to this retrieval item/i)).toBeTruthy()
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save item' }))
    expect(await within(dialog).findByText('Question updated.')).toBeTruthy()

    // Editing again after saving must NOT prematurely reopen the stale discard warning (Finding 4)
    fireEvent.change(within(dialog).getByLabelText('Item prompt'), {
      target: { value: 'Second edit after save?' },
    })
    expect(within(dialog).queryByText(/unsaved changes to this retrieval item/i)).toBeNull()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Close' }))
    expect(within(dialog).getByText(/unsaved changes to this retrieval item/i)).toBeTruthy()
    fireEvent.click(within(dialog).getByRole('button', { name: 'Keep editing' }))
    expect(within(dialog).getByDisplayValue('Second edit after save?')).toBeTruthy()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Close' }))
    fireEvent.click(within(dialog).getByRole('button', { name: 'Discard changes' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
  })

  it('debounces sessionStorage draft writes and flushes synchronously on pagehide, visibilitychange (hidden), isVisible false, and unmount', async () => {
    fetchMock.mockResolvedValueOnce(response(session()))
    const { rerender, unmount } = render(<ReviewFlow token="access" userId="user-debounce" isVisible />)
    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    const answerBox = await screen.findByLabelText('Your answer')

    const key = 'learning-platform.review-draft:user-debounce:session-item-1:initial'
    vi.useFakeTimers()
    const setItemSpy = vi.spyOn(Storage.prototype, 'setItem')
    const originalVisibility = Object.getOwnPropertyDescriptor(document, 'visibilityState')
    try {
      // Rapid typing must not call sessionStorage.setItem on every keystroke
      fireEvent.change(answerBox, { target: { value: 'a' } })
      fireEvent.change(answerBox, { target: { value: 'ab' } })
      fireEvent.change(answerBox, { target: { value: 'debounced answer' } })
      expect(setItemSpy).not.toHaveBeenCalled()
      expect(window.sessionStorage.getItem(key)).toBeNull()

      // Debounced write fires after 400ms
      vi.advanceTimersByTime(400)
      expect(setItemSpy).toHaveBeenCalledTimes(2) // owner key + draft key
      expect(window.sessionStorage.getItem(key)).toBe('debounced answer')

      // pagehide flushes pending draft synchronously
      setItemSpy.mockClear()
      fireEvent.change(answerBox, { target: { value: 'pagehide answer' } })
      expect(setItemSpy).not.toHaveBeenCalled()
      fireEvent(window, new Event('pagehide'))
      expect(window.sessionStorage.getItem(key)).toBe('pagehide answer')

      // visibilitychange (hidden) flushes pending draft synchronously
      setItemSpy.mockClear()
      fireEvent.change(answerBox, { target: { value: 'hidden answer' } })
      expect(setItemSpy).not.toHaveBeenCalled()
      Object.defineProperty(document, 'visibilityState', { configurable: true, value: 'hidden' })
      fireEvent(document, new Event('visibilitychange'))
      expect(window.sessionStorage.getItem(key)).toBe('hidden answer')

      // isVisible -> false flushes pending draft synchronously
      setItemSpy.mockClear()
      fireEvent.change(answerBox, { target: { value: 'tab switch answer' } })
      expect(setItemSpy).not.toHaveBeenCalled()
      rerender(<ReviewFlow token="access" userId="user-debounce" isVisible={false} />)
      expect(window.sessionStorage.getItem(key)).toBe('tab switch answer')

      // Unmount flushes pending draft synchronously
      rerender(<ReviewFlow token="access" userId="user-debounce" isVisible />)
      setItemSpy.mockClear()
      fireEvent.change(answerBox, { target: { value: 'unmount answer' } })
      expect(setItemSpy).not.toHaveBeenCalled()
      unmount()
      expect(window.sessionStorage.getItem(key)).toBe('unmount answer')
    } finally {
      if (originalVisibility) {
        Object.defineProperty(document, 'visibilityState', originalVisibility)
      } else {
        delete (document as { visibilityState?: DocumentVisibilityState }).visibilityState
      }
      vi.useRealTimers()
      setItemSpy.mockRestore()
    }
  })
})


