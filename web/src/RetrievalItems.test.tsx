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
  it('loads persisted items and generates an authenticated source snapshot', async () => {
    let resolveList!: (value: ReturnType<typeof response>) => void
    fetchMock.mockImplementationOnce(() => new Promise((resolve) => { resolveList = resolve }))
    render(<RetrievalItems token="test-token" sourceId="source-1" approvedConceptCount={1} />)

    fireEvent.click(screen.getByRole('button', { name: 'Load existing retrieval items' }))
    expect(screen.getByRole('status').textContent).toBe('Loading retrieval items…')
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
    expect(screen.getByText('Reference answer: A model that learns patterns.')).toBeTruthy()
    expect(screen.getByText('Approved source evidence: Neural networks learn patterns.')).toBeTruthy()
    expect(fetchMock).toHaveBeenLastCalledWith('/api/v1/sources/source-1/retrieval-items', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })
  })

  it('shows unavailable and validation errors while keeping prior items visible', async () => {
    fetchMock.mockResolvedValueOnce(response([item]))
    render(<RetrievalItems token="test-token" sourceId="source-1" approvedConceptCount={1} />)

    fireEvent.click(screen.getByRole('button', { name: 'Load existing retrieval items' }))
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
    fireEvent.click(screen.getByRole('button', { name: 'Load existing retrieval items' }))
    expect(await screen.findByText(/session was not accepted/)).toBeTruthy()

    fetchMock.mockResolvedValueOnce(response([]))
    fireEvent.click(screen.getByRole('button', { name: 'Retry loading retrieval items' }))
    expect(await screen.findByText('No retrieval items have been generated for this source yet.')).toBeTruthy()
  })
})
