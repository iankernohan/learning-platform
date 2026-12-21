// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { RetrievalItems } from './RetrievalItems'
import type { RetrievalItem } from './retrievalItems'

const item: RetrievalItem = {
  id: 'item-1',
  sourceId: 'source-1',
  prompt: 'What is a neural network?',
  exerciseType: 'Recall',
  referenceAnswer: 'A model that learns patterns.',
  evaluationRubric: 'Look for the approved definition.',
  concepts: [{ conceptId: 'concept-1', evidence: 'Neural networks learn patterns.' }],
  relationship: null,
  isActive: true,
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
}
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

describe('source-linked retrieval items', () => {
  it('auto-loads persisted items on mount and generates an authenticated source snapshot', async () => {
    let resolveList!: (value: ReturnType<typeof response>) => void
    fetchMock.mockImplementationOnce(() => new Promise((resolve) => { resolveList = resolve }))
    render(<RetrievalItems token="test-token" sourceId="source-1" approvedConceptCount={1} />)

    expect(screen.getByText(/accepted concept and connection text/)).toBeTruthy()
    expect(screen.getByRole('status', { name: 'Loading retrieval items' }).textContent).toContain('Loading retrieval items…')
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(1))
    expect(fetchMock).toHaveBeenCalledWith('/api/v1/sources/source-1/retrieval-items', {
      method: 'GET',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })
    await act(async () => resolveList(response([])))
    expect(await screen.findByText('No retrieval items have been generated for this source yet.')).toBeTruthy()

    fetchMock.mockResolvedValueOnce(response([item]))
    fireEvent.click(screen.getByRole('button', { name: 'Generate retrieval items' }))
    expect(await screen.findByText('Retrieval items generated.')).toBeTruthy()
    expect(screen.getByText('What is a neural network?')).toBeTruthy()
    expect(screen.queryByText('Reference answer: A model that learns patterns.')).toBeNull()
    expect(screen.queryByText('Evaluation rubric: Look for the approved definition.')).toBeNull()
    expect(screen.queryByText('Approved source evidence: Neural networks learn patterns.')).toBeNull()

    const revealToggle = screen.getByRole('button', { name: 'Show answer & rubric' })
    expect(revealToggle.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(revealToggle)
    expect(screen.getByRole('button', { name: 'Hide answer & rubric' }).getAttribute('aria-expanded')).toBe('true')
    expect(screen.getByText('Reference answer: A model that learns patterns.')).toBeTruthy()
    expect(screen.getByText('Evaluation rubric: Look for the approved definition.')).toBeTruthy()
    expect(screen.getByText('Approved source evidence: Neural networks learn patterns.')).toBeTruthy()
    const list = screen.getByRole('list')
    expect(getComputedStyle(list).listStyleType).toBe('none')
    expect(fetchMock).toHaveBeenLastCalledWith('/api/v1/sources/source-1/retrieval-items', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })
  })

  it('hides transmission notice when showTransmissionNotice is false', async () => {
    fetchMock.mockResolvedValueOnce(response([]))
    render(
      <RetrievalItems
        token="test-token"
        sourceId="source-1"
        approvedConceptCount={1}
        showTransmissionNotice={false}
      />,
    )
    expect(await screen.findByText('No retrieval items have been generated for this source yet.')).toBeTruthy()
    expect(screen.queryByText(/accepted concept and connection text/)).toBeNull()
  })

  it('shows unavailable and validation errors while keeping prior items visible', async () => {
    fetchMock.mockResolvedValueOnce(response([item]))
    render(<RetrievalItems token="test-token" sourceId="source-1" approvedConceptCount={1} />)

    expect(await screen.findByText('What is a neural network?')).toBeTruthy()

    fetchMock.mockResolvedValueOnce(response({}, 503))
    fireEvent.click(screen.getByRole('button', { name: 'Generate retrieval items' }))
    expect(await screen.findByText(/unavailable until an approved provider is configured/)).toBeTruthy()
    expect(screen.getByText('What is a neural network?')).toBeTruthy()

    fetchMock.mockResolvedValueOnce(response({ detail: 'The generated items did not pass validation.' }, 422))
    fireEvent.click(screen.getByRole('button', { name: 'Generate retrieval items' }))
    expect(await screen.findByText('The generated items did not pass validation.')).toBeTruthy()
    expect(screen.getByText('What is a neural network?')).toBeTruthy()
  })

  it('requires accepted concepts and retries a failed listing', async () => {
    fetchMock.mockResolvedValueOnce(response({}, 401))
    render(<RetrievalItems token="test-token" sourceId="source-1" approvedConceptCount={0} />)

    expect((screen.getByRole('button', { name: 'Generate retrieval items' }) as HTMLButtonElement).disabled).toBe(true)
    expect(await screen.findByText(/session was not accepted/)).toBeTruthy()

    fetchMock.mockResolvedValueOnce(response([]))
    fireEvent.click(screen.getByRole('button', { name: 'Retry loading retrieval items' }))
    expect(await screen.findByText('No retrieval items have been generated for this source yet.')).toBeTruthy()
  })

  it('edits and saves supported fields before refreshing the source listing', async () => {
    const updatedItem = {
      ...item,
      prompt: 'Explain how neural networks learn.',
      exerciseType: 'Explanation',
      referenceAnswer: 'They learn patterns from examples.',
      evaluationRubric: 'Credit an accurate explanation.',
      updatedAt: '2026-01-02T00:00:00Z',
    }
    fetchMock.mockResolvedValueOnce(response([item]))
    render(<RetrievalItems token="test-token" sourceId="source-1" approvedConceptCount={1} />)

    await screen.findByText('What is a neural network?')
    fireEvent.click(screen.getByRole('button', { name: 'Edit' }))
    fireEvent.change(screen.getByLabelText('Prompt'), { target: { value: updatedItem.prompt } })
    fireEvent.mouseDown(screen.getByRole('combobox'))
    fireEvent.click(await screen.findByRole('option', { name: 'Explanation' }))
    fireEvent.change(screen.getByLabelText('Reference answer'), { target: { value: updatedItem.referenceAnswer } })
    fireEvent.change(screen.getByLabelText('Evaluation rubric'), { target: { value: updatedItem.evaluationRubric } })
    fetchMock.mockResolvedValueOnce(response(undefined, 204))
    fetchMock.mockResolvedValueOnce(response([updatedItem]))

    fireEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByText(updatedItem.prompt)).toBeTruthy()
    expect(screen.getByText('Retrieval item updated.')).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(2, '/api/v1/retrieval-items/item-1', {
      method: 'PATCH',
      cache: 'no-store',
      headers: {
        Authorization: expect.any(String),
        'Content-Type': 'application/json',
      },
      body: JSON.stringify({
        prompt: updatedItem.prompt,
        exerciseType: updatedItem.exerciseType,
        referenceAnswer: updatedItem.referenceAnswer,
        evaluationRubric: updatedItem.evaluationRubric,
      }),
    })
    expect(fetchMock).toHaveBeenNthCalledWith(3, '/api/v1/sources/source-1/retrieval-items', {
      method: 'GET',
      cache: 'no-store',
      headers: { Authorization: expect.any(String) },
    })
  })

  it('cancels editing without saving the draft', async () => {
    fetchMock.mockResolvedValueOnce(response([item]))
    render(<RetrievalItems token="test-token" sourceId="source-1" approvedConceptCount={1} />)

    await screen.findByText('What is a neural network?')
    fireEvent.click(screen.getByRole('button', { name: 'Edit' }))
    fireEvent.change(screen.getByLabelText('Prompt'), { target: { value: 'Unsaved change.' } })
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))

    expect(screen.getByText('What is a neural network?')).toBeTruthy()
    expect(screen.queryByText('Unsaved change.')).toBeNull()
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('only offers Connection for an item with relationship provenance', async () => {
    const connectedItem = {
      ...item,
      exerciseType: 'Connection',
      relationship: { relationshipId: 'relationship-1', evidence: 'The source evidence.' },
    }
    fetchMock.mockResolvedValueOnce(response([connectedItem]))
    render(<RetrievalItems token="test-token" sourceId="source-1" approvedConceptCount={1} />)

    await screen.findByText('What is a neural network?')
    fireEvent.click(screen.getByRole('button', { name: 'Edit' }))
    fireEvent.mouseDown(screen.getByRole('combobox'))

    expect(await screen.findByRole('option', { name: 'Connection' })).toBeTruthy()
    expect(screen.queryByRole('option', { name: 'Recall' })).toBeNull()
    expect(screen.queryByRole('option', { name: 'Explanation' })).toBeNull()
    expect(screen.queryByRole('option', { name: 'Application' })).toBeNull()
  })

  it('preserves the draft and displays validation errors when saving fails', async () => {
    fetchMock.mockResolvedValueOnce(response([item]))
    render(<RetrievalItems token="test-token" sourceId="source-1" approvedConceptCount={1} />)

    await screen.findByText('What is a neural network?')
    fireEvent.click(screen.getByRole('button', { name: 'Edit' }))
    fireEvent.change(screen.getByLabelText('Prompt'), { target: { value: 'A draft to keep.' } })
    fetchMock.mockResolvedValueOnce(response({ errors: { prompt: ['Prompt is too long.'] } }, 400))

    fireEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByText('Prompt is too long.')).toBeTruthy()
    expect((screen.getByLabelText('Prompt') as HTMLInputElement).value).toBe('A draft to keep.')
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it('preserves the draft and explains how to resolve an unfinished-session conflict', async () => {
    fetchMock.mockResolvedValueOnce(response([item]))
    render(<RetrievalItems token="test-token" sourceId="source-1" approvedConceptCount={1} />)

    await screen.findByText('What is a neural network?')
    fireEvent.click(screen.getByRole('button', { name: 'Edit' }))
    fireEvent.change(screen.getByLabelText('Prompt'), { target: { value: 'Draft while reviewing.' } })
    fetchMock.mockResolvedValueOnce(response({
      detail: 'This retrieval item is in an unfinished review session. Complete the session before editing or changing its status.',
    }, 409))

    fireEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByText(/Complete the session before editing/)).toBeTruthy()
    expect((screen.getByLabelText('Prompt') as HTMLInputElement).value).toBe('Draft while reviewing.')
  })

  it('requires inline confirmation before deactivating items and supports reactivating', async () => {
    const inactiveItem = { ...item, isActive: false }
    fetchMock.mockResolvedValueOnce(response([item]))
    render(<RetrievalItems token="test-token" sourceId="source-1" approvedConceptCount={1} />)

    await screen.findByText('What is a neural network?')
    fireEvent.click(screen.getByRole('button', { name: 'Deactivate' }))
    expect(screen.getByText(/Deactivating pauses future FSRS recalls/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByText(/Deactivating pauses future FSRS recalls/)).toBeNull()
    expect(fetchMock).toHaveBeenCalledTimes(1)

    fireEvent.click(screen.getByRole('button', { name: 'Deactivate' }))
    fetchMock.mockResolvedValueOnce(response(undefined, 204))
    fetchMock.mockResolvedValueOnce(response([inactiveItem]))
    fireEvent.click(screen.getByRole('button', { name: 'Confirm deactivate' }))

    expect(await screen.findByText('Inactive')).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(2, '/api/v1/retrieval-items/item-1/deactivate', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: expect.any(String) },
    })
    fetchMock.mockResolvedValueOnce(response(undefined, 204))
    fetchMock.mockResolvedValueOnce(response([item]))
    fireEvent.click(screen.getByRole('button', { name: 'Reactivate' }))

    expect(await screen.findByText('Active')).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(4, '/api/v1/retrieval-items/item-1/reactivate', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: expect.any(String) },
    })
  })

  it('displays each retrieval item FSRS state and next recall date or Due now status', async () => {
    const futureItem: RetrievalItem = {
      ...item,
      id: 'item-future',
      prompt: 'Future scheduled prompt?',
      schedule: {
        state: 'New',
        due: '2099-12-15T12:00:00Z',
        lastReview: null,
        stability: null,
        difficulty: null,
      },
    }
    const dueItem: RetrievalItem = {
      ...item,
      id: 'item-due',
      prompt: 'Due review prompt?',
      schedule: {
        state: 'Review',
        due: '2020-01-01T12:00:00Z',
        lastReview: '2019-12-20T12:00:00Z',
        stability: 10,
        difficulty: 5,
      },
    }
    fetchMock.mockResolvedValueOnce(response([futureItem, dueItem]))
    render(<RetrievalItems token="test-token" sourceId="source-1" approvedConceptCount={1} />)

    expect(await screen.findByText('New')).toBeTruthy()
    expect(screen.getByText('Review')).toBeTruthy()
    expect(screen.getByText(/Next recall:.*2099/)).toBeTruthy()
    expect(screen.getByText('Due now')).toBeTruthy()
  })
})
