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
  item: Partial<NonNullable<ReviewSession['currentItem']>> = {},
  progress: Partial<ReviewSession['progress']> = {},
): ReviewSession => ({
  id: 'session-1',
  startedAt: '2026-01-01T00:00:00Z',
  completedAt: null,
  currentItem: {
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
  progress: { currentItemNumber: 1, completedItems: 0, totalItems: 2, ...progress },
})

const response = (data: unknown, status = 200) => ({
  ok: status >= 200 && status < 300,
  status,
  json: async () => data,
})
const fetchMock = vi.fn()

function a2ui(prompt: string, withFeedback = false) {
  const children = ['progress', 'question']
  const components: Record<string, unknown>[] = [
    { id: 'root', component: 'Card', child: 'layout' },
    { id: 'layout', component: 'Column', children },
    { id: 'progress', component: 'Text', text: '0 of 1 items complete' },
    { id: 'question', component: 'Text', text: prompt },
  ]
  if (withFeedback) {
    children.push(
      'feedback',
      'evaluationDimensions',
      'misconceptionQuote',
      'misconception',
      'suggestedRating',
      'ratingPicker',
      'confirm',
    )
    components.push(
      { id: 'feedback', component: 'Text', text: 'Answer feedback.' },
      {
        id: 'evaluationDimensions',
        component: 'Text',
        text: 'Correctness: PartiallyCorrect · Completeness: Partial · Conceptual understanding: Partial · Relevance: Relevant',
      },
      { id: 'misconceptionQuote', component: 'Text', text: 'You wrote: “It memorizes each example.”.' },
      { id: 'misconception', component: 'Text', text: 'Approved-material correction: Networks do not store exact examples.' },
      { id: 'suggestedRating', component: 'Text', text: 'Suggested recall rating (advisory): Good' },
      {
        id: 'ratingPicker',
        component: 'ChoicePicker',
        label: 'Final rating',
        variant: 'mutuallyExclusive',
        options: ['Again', 'Hard', 'Good', 'Easy'].map((value) => ({ label: value, value })),
        value: { '@path': '/rating' },
      },
      { id: 'confirmLabel', component: 'Text', text: 'Confirm rating' },
      {
        id: 'confirm',
        component: 'Button',
        child: 'confirmLabel',
        variant: 'primary',
        action: { event: { name: 'confirmRating' } },
      },
    )
  } else {
    children.push('answerInput', 'submit')
    components.push(
      {
        id: 'answerInput',
        component: 'TextField',
        label: 'Your answer',
        value: { '@path': '/answer' },
        variant: 'longText',
      },
      { id: 'submitLabel', component: 'Text', text: 'Submit answer' },
      {
        id: 'submit',
        component: 'Button',
        child: 'submitLabel',
        variant: 'primary',
        action: { event: { name: 'submitAnswer' } },
      },
    )
  }
  return [{
    version: '1.0',
    createSurface: {
      surfaceId: 'review-session-1',
      catalogId: 'https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json',
      components,
      dataModel: { answer: '', rating: ['Good'] },
    },
  }]
}

beforeEach(() => {
  vi.resetAllMocks()
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

describe('review flow', () => {
  it('shows one question, asks only purposeful follow-ups, and confirms an overridden rating', async () => {
    const evaluated = session({ answer: 'A model that learns.', evaluation: evaluation('Why does it use examples?') })
    const readyToConfirm = session({
      answer: 'A model that learns.',
      followUpAnswer: 'Examples help it find patterns.',
      evaluation: evaluation(),
    }, { completedItems: 0, currentItemNumber: 1 })
    readyToConfirm.a2ui = a2ui('What does a neural network learn?', true)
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

    expect(screen.getByText(/active answer and the current question/)).toBeTruthy()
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
    expect(screen.getByText(/Correctness: PartiallyCorrect · Completeness: Partial/)).toBeTruthy()
    expect(screen.getByText('You wrote: “It memorizes each example.”.')).toBeTruthy()
    expect(screen.getByText(
      'Approved-material correction: Networks do not store exact examples.',
    )).toBeTruthy()
    expect(screen.getByText('Suggested recall rating (advisory): Good')).toBeTruthy()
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
    expect(screen.getByText(/Your answer: Saved answer/)).toBeTruthy()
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

  it('falls back to the ordinary review UI without losing saved session progress', async () => {
    fetchMock.mockResolvedValueOnce(response({
      ...session({ answer: 'Saved answer', evaluation: evaluation() }),
      a2ui: [{
        version: '1.0',
        createSurface: {
          surfaceId: 'review-session-1',
          catalogId: 'https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json',
          components: [{ id: 'root', component: 'Script', code: 'not rendered' }],
          dataModel: { answer: 'untrusted', rating: ['Good'] },
        },
      }],
    }))
    render(<ReviewFlow token="access" />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))

    expect(await screen.findByText(/You recalled the main idea/)).toBeTruthy()
    expect(screen.getByText(/Your answer: Saved answer/)).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Confirm rating' })).toBeTruthy()
  })

  it('completes answer evaluation and an overridden rating through A2UI actions', async () => {
    const answered = session({ answer: 'A learned model.', evaluation: evaluation() })
    const next = session({
      sessionItemId: 'session-item-2',
      prompt: 'What is backpropagation?',
      position: 1,
      answer: null,
      followUpAnswer: null,
      evaluation: null,
    }, { completedItems: 1, totalItems: 2, currentItemNumber: 2 })
    fetchMock.mockResolvedValueOnce(response({ ...session(), a2ui: a2ui('What does a neural network learn?') }))
      .mockResolvedValueOnce(response({ ...answered, a2ui: a2ui('What does a neural network learn?', true) }))
      .mockResolvedValueOnce(response({ ...next, a2ui: a2ui('What is backpropagation?') }))
    render(<ReviewFlow token="access" />)

    fireEvent.click(screen.getByRole('button', { name: 'Start or resume review' }))
    expect(await screen.findByText('What does a neural network learn?')).toBeTruthy()
    fireEvent.change(screen.getByLabelText('Your answer'), { target: { value: 'A learned model.' } })
    fireEvent.click(screen.getByRole('button', { name: 'Submit answer' }))
    expect(await screen.findByText('Answer feedback.')).toBeTruthy()
    fireEvent.click(screen.getByLabelText('Hard'))
    fireEvent.click(screen.getByRole('button', { name: 'Confirm rating' }))

    expect(await screen.findByText('What is backpropagation?')).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(2, '/api/v1/review-sessions/session-1/answers', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'access', 'Content-Type': 'application/json' },
      body: JSON.stringify({
        sessionItemId: 'session-item-1',
        answer: 'A learned model.',
        isFollowUp: false,
      }),
    })
    expect(fetchMock).toHaveBeenNthCalledWith(3, '/api/v1/review-sessions/session-1/confirm', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'access', 'Content-Type': 'application/json' },
      body: JSON.stringify({ sessionItemId: 'session-item-1', rating: 'Hard' }),
    })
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
})
