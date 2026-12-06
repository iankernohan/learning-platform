// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { KnowledgeReview } from './KnowledgeReview'
import type { KnowledgeGraph } from './knowledge'
import type { LearningSource } from './sources'

const source: LearningSource = {
  id: 'source-1',
  originalText: 'Original source text remains unchanged.',
  subject: 'Learning',
  topic: 'Knowledge',
  source: null,
  tags: null,
  createdAt: '2026-01-01T00:00:00Z',
}

const concept = {
  id: 'concept-1',
  sourceId: source.id,
  name: 'Neural network',
  definition: 'A network of connected units.',
  explanation: 'It learns from examples.',
  evidence: 'A neural network learns from examples.',
  applicationEvidence: null,
  confidence: 0.72,
  reviewFlags: ['LowConfidence'],
  reviewStatus: 'NeedsReview',
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
}

const relationship = {
  id: 'relationship-1',
  sourceId: source.id,
  fromConceptId: concept.id,
  toConceptId: concept.id,
  type: 'Uses',
  evidence: 'A network uses connected units.',
  confidence: 0.8,
  reviewFlags: ['Ambiguous'],
  reviewStatus: 'NeedsReview',
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
}

const graph: KnowledgeGraph = {
  concepts: [concept],
  relationships: [relationship],
  reviewHistory: [{
    id: 'review-1',
    conceptId: concept.id,
    relationshipId: null,
    action: 'AutoAccept',
    actor: 'System',
    oldValue: 'NeedsReview',
    newValue: 'Accepted',
    note: null,
    userId: 'owner',
    createdAt: '2026-01-01T00:00:00Z',
  }],
}

const emptyGraph: KnowledgeGraph = { concepts: [], relationships: [], reviewHistory: [] }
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

describe('source-linked knowledge review', () => {
  it('loads a source graph and processes a source with authenticated uncached requests', async () => {
    fetchMock.mockResolvedValueOnce(response(emptyGraph)).mockResolvedValueOnce(response(graph))
    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)

    expect(screen.getByText(/only the original source text/)).toBeTruthy()
    expect(await screen.findByText('No concepts or relationships are available for this source yet.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Process source' }))

    expect(await screen.findByText('Needs Review (2)')).toBeTruthy()
    expect(screen.getByText('Topic: Knowledge')).toBeTruthy()
    expect(screen.getByText('Neural network')).toBeTruthy()
    expect(screen.getByText(/A neural network learns from examples\./)).toBeTruthy()
    expect(screen.getByText('LowConfidence')).toBeTruthy()

    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    expect(screen.getByText(/^AutoAccept · System/)).toBeTruthy()

    expect(fetchMock).toHaveBeenNthCalledWith(1, `/api/v1/sources/${source.id}/knowledge`, {
      method: 'GET',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })
    expect(fetchMock).toHaveBeenNthCalledWith(2, `/api/v1/sources/${source.id}/process`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })
    expect(document.querySelector('script')).toBeNull()
  })

  it('keeps accepted items collapsed into summary rows until expanded to inspect provenance or edit', async () => {
    const acceptedConcept = {
      ...concept,
      id: 'concept-accepted',
      name: 'Gradient descent',
      definition: 'An optimization algorithm.',
      evidence: 'Gradient descent minimizes loss.',
      confidence: 0.94,
      reviewFlags: [],
      reviewStatus: 'Accepted',
    }
    const acceptedRelationship = {
      ...relationship,
      id: 'relationship-accepted',
      fromConceptId: acceptedConcept.id,
      toConceptId: concept.id,
      evidence: 'Gradient descent trains a neural network.',
      confidence: 0.91,
      reviewFlags: [],
      reviewStatus: 'Accepted',
    }
    const mixedGraph: KnowledgeGraph = {
      concepts: [concept, acceptedConcept],
      relationships: [acceptedRelationship],
      reviewHistory: [{
        id: 'review-accepted',
        conceptId: acceptedConcept.id,
        relationshipId: null,
        action: 'AutoAccept',
        actor: 'System',
        oldValue: 'NeedsReview',
        newValue: 'Accepted',
        note: null,
        userId: 'owner',
        createdAt: '2026-01-01T00:00:00Z',
      }],
    }

    fetchMock.mockResolvedValueOnce(response(mixedGraph))
    const onClose = vi.fn()
    render(<KnowledgeReview token="test-token" source={source} onClose={onClose} />)

    expect(await screen.findByText('Needs Review (1)')).toBeTruthy()
    expect(screen.getByText('Accepted (2)')).toBeTruthy()
    expect(screen.getByText('Gradient descent')).toBeTruthy()
    expect(screen.queryByText('Gradient descent minimizes loss.')).toBeNull()
    expect(screen.queryByLabelText('Concept name')).toBeNull()

    const acceptedToggle = screen.getByRole('button', { name: 'Hide' })
    expect(acceptedToggle.getAttribute('aria-expanded')).toBe('true')
    fireEvent.click(acceptedToggle)
    expect(screen.getByRole('button', { name: 'Show' }).getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(screen.getByRole('button', { name: 'Show' }))

    fireEvent.click(screen.getAllByRole('button', { name: 'Inspect / edit' })[0])
    expect(screen.getByText('Gradient descent minimizes loss.')).toBeTruthy()
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Gradient descent')
    expect(screen.getByText(/^AutoAccept · System/)).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: '← Back to Sources' }))
    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('supports bulk Accept all for Needs Review items', async () => {
    const allAcceptedGraph: KnowledgeGraph = {
      ...graph,
      concepts: [{ ...concept, reviewStatus: 'Accepted' }],
      relationships: [{ ...relationship, reviewStatus: 'Accepted' }],
    }
    fetchMock
      .mockResolvedValueOnce(response(graph))
      .mockResolvedValueOnce(response(null, 204))
      .mockResolvedValueOnce(response(null, 204))
      .mockResolvedValueOnce(response(allAcceptedGraph))

    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    expect(await screen.findByText('Needs Review (2)')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Accept all' }))

    expect(await screen.findByText('All pending knowledge items accepted.')).toBeTruthy()
    expect(screen.getByText('Needs Review (0)')).toBeTruthy()
    expect(screen.getByText('Accepted (2)')).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(2, `/api/v1/knowledge/concepts/${concept.id}/accept`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })
    expect(fetchMock).toHaveBeenNthCalledWith(3, `/api/v1/knowledge/relationships/${relationship.id}/accept`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })
  })

  it('keeps unsaved concept text after validation failure and refreshes after correction and review', async () => {
    const correctedGraph: KnowledgeGraph = {
      ...graph,
      concepts: [{ ...concept, name: 'Corrected name', definition: 'Corrected definition.', applicationEvidence: 'A neural network learns from examples.' }],
    }
    const acceptedGraph: KnowledgeGraph = {
      ...correctedGraph,
      concepts: [{ ...correctedGraph.concepts[0], reviewStatus: 'Accepted' }],
    }
    fetchMock.mockResolvedValueOnce(response(graph))
    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    await screen.findByText('Neural network')
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])

    fireEvent.change(screen.getByLabelText('Concept name'), { target: { value: 'Corrected name' } })
    fireEvent.change(screen.getByLabelText('Definition'), { target: { value: 'Corrected definition.' } })
    fireEvent.change(screen.getByLabelText('Application evidence (optional exact source excerpt)'), {
      target: { value: 'A neural network learns from examples.' },
    })
    fetchMock.mockResolvedValueOnce(response({ errors: { applicationEvidence: ['Evidence must match the source.'] } }, 400))
    fireEvent.click(screen.getByRole('button', { name: 'Save concept correction' }))

    expect(await screen.findByText('Evidence must match the source.')).toBeTruthy()
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Corrected name')
    expect((screen.getByLabelText('Definition') as HTMLInputElement).value).toBe('Corrected definition.')

    fetchMock.mockResolvedValueOnce(response(null, 204)).mockResolvedValueOnce(response(correctedGraph))
    fireEvent.click(screen.getByRole('button', { name: 'Save concept correction' }))
    expect(await screen.findByText('Knowledge updated.')).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(3, `/api/v1/knowledge/concepts/${concept.id}`, {
      method: 'PATCH',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token', 'Content-Type': 'application/json' },
      body: JSON.stringify({
        name: 'Corrected name',
        definition: 'Corrected definition.',
        explanation: 'It learns from examples.',
        applicationEvidence: 'A neural network learns from examples.',
      }),
    })

    fireEvent.change(screen.getByLabelText('Definition'), { target: { value: 'Unsaved text stays here.' } })
    fetchMock.mockResolvedValueOnce(response(null, 204)).mockResolvedValueOnce(response(acceptedGraph))
    fireEvent.click(screen.getAllByRole('button', { name: 'Accept' })[0])
    expect(await screen.findByText('Accepted')).toBeTruthy()
    expect((screen.getByLabelText('Definition') as HTMLInputElement).value).toBe('Unsaved text stays here.')
  })

  it('corrects relationships and supports clarification and rejection', async () => {
    const corrected = { ...relationship, type: 'DependsOn' }
    const revisedGraph: KnowledgeGraph = { ...graph, relationships: [corrected] }
    fetchMock.mockResolvedValueOnce(response(graph))
    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    await screen.findByText(/Neural network — Uses/)
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])

    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Relationship type' }))
    fireEvent.click(screen.getByRole('option', { name: 'DependsOn' }))
    fetchMock.mockResolvedValueOnce(response(null, 204)).mockResolvedValueOnce(response(revisedGraph))
    fireEvent.click(screen.getByRole('button', { name: 'Save relationship correction' }))
    expect(await screen.findByText(/Neural network — DependsOn/)).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(2, `/api/v1/knowledge/relationships/${relationship.id}`, {
      method: 'PATCH',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token', 'Content-Type': 'application/json' },
      body: JSON.stringify({ type: 'DependsOn' }),
    })

    fireEvent.change(screen.getAllByLabelText('Clarification note')[1], {
      target: { value: 'Explain this connection.' },
    })
    fetchMock.mockResolvedValueOnce(response(null, 204)).mockResolvedValueOnce(response(revisedGraph))
    fireEvent.click(screen.getByRole('button', { name: 'Request relationship clarification' }))
    await screen.findByText('Knowledge updated.')
    expect(fetchMock).toHaveBeenNthCalledWith(4, `/api/v1/knowledge/relationships/${relationship.id}/clarify`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token', 'Content-Type': 'application/json' },
      body: JSON.stringify({ note: 'Explain this connection.' }),
    })

    fetchMock.mockResolvedValueOnce(response(null, 204)).mockResolvedValueOnce(response(revisedGraph))
    fireEvent.click(screen.getAllByRole('button', { name: 'Reject' })[1])
    await screen.findByText('Knowledge updated.')
    expect(fetchMock).toHaveBeenNthCalledWith(6, `/api/v1/knowledge/relationships/${relationship.id}/reject`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })

    fetchMock.mockResolvedValueOnce(response(null, 204)).mockResolvedValueOnce(response(revisedGraph))
    fireEvent.click(screen.getAllByRole('button', { name: 'Accept' })[1])
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(9))
    expect(fetchMock).toHaveBeenNthCalledWith(8, `/api/v1/knowledge/relationships/${relationship.id}/accept`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })

    fireEvent.change(screen.getAllByLabelText('Clarification note')[0], {
      target: { value: 'Clarify the concept.' },
    })
    fetchMock.mockResolvedValueOnce(response(null, 204)).mockResolvedValueOnce(response(revisedGraph))
    fireEvent.click(screen.getByRole('button', { name: 'Request concept clarification' }))
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(11))
    expect(fetchMock).toHaveBeenNthCalledWith(10, `/api/v1/knowledge/concepts/${concept.id}/clarify`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token', 'Content-Type': 'application/json' },
      body: JSON.stringify({ note: 'Clarify the concept.' }),
    })

    fetchMock.mockResolvedValueOnce(response(null, 204)).mockResolvedValueOnce(response(revisedGraph))
    fireEvent.click(screen.getAllByRole('button', { name: 'Reject' })[0])
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(13))
    expect(fetchMock).toHaveBeenNthCalledWith(12, `/api/v1/knowledge/concepts/${concept.id}/reject`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })
  })

  it('shows a relationship draft selection and retains it after a failed save', async () => {
    fetchMock.mockResolvedValueOnce(response(graph))
    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    await screen.findByText(/Neural network — Uses/)
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[1])
    await screen.findByRole('combobox', { name: 'Relationship type' })

    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Relationship type' }))
    fireEvent.click(screen.getByRole('option', { name: 'DependsOn' }))
    expect(screen.getByRole('combobox', { name: 'Relationship type' }).textContent).toContain('DependsOn')

    fetchMock.mockResolvedValueOnce(response({ errors: { type: ['Relationship type is invalid.'] } }, 400))
    fireEvent.click(screen.getByRole('button', { name: 'Save relationship correction' }))
    expect(await screen.findByText('Relationship type is invalid.')).toBeTruthy()
    expect(screen.getByRole('combobox', { name: 'Relationship type' }).textContent).toContain('DependsOn')
  })

  it('preserves unrelated dirty drafts when another concept correction succeeds', async () => {
    const secondConcept = {
      ...concept,
      id: 'concept-2',
      name: 'Backpropagation',
      definition: 'A method for adjusting weights.',
    }
    const multiGraph: KnowledgeGraph = {
      ...graph,
      concepts: [concept, secondConcept],
      relationships: [{ ...relationship, toConceptId: secondConcept.id }],
    }
    const refreshedGraph: KnowledgeGraph = {
      ...multiGraph,
      concepts: [concept, { ...secondConcept, name: 'Corrected backpropagation' }],
      relationships: [{ ...relationship, toConceptId: secondConcept.id }],
    }
    fetchMock.mockResolvedValueOnce(response(multiGraph))
    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    await screen.findByText('Backpropagation')
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])

    const conceptNames = screen.getAllByLabelText('Concept name')
    fireEvent.change(conceptNames[0], { target: { value: 'Unsubmitted neural network' } })
    fetchMock.mockResolvedValueOnce(response({ errors: { name: ['Correction failed.'] } }, 400))
    fireEvent.click(screen.getAllByRole('button', { name: 'Save concept correction' })[0])
    expect(await screen.findByText('Correction failed.')).toBeTruthy()

    fireEvent.change(screen.getAllByLabelText('Concept name')[1], {
      target: { value: 'Corrected backpropagation' },
    })
    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Relationship type' }))
    fireEvent.click(screen.getByRole('option', { name: 'DependsOn' }))
    fetchMock.mockResolvedValueOnce(response(null, 204)).mockResolvedValueOnce(response(refreshedGraph))
    fireEvent.click(screen.getAllByRole('button', { name: 'Save concept correction' })[1])

    expect(await screen.findByText('Knowledge updated.')).toBeTruthy()
    expect((screen.getAllByLabelText('Concept name')[0] as HTMLInputElement).value).toBe('Unsubmitted neural network')
    expect((screen.getAllByLabelText('Concept name')[1] as HTMLInputElement).value).toBe('Corrected backpropagation')
    expect(screen.getByRole('combobox', { name: 'Relationship type' }).textContent).toContain('DependsOn')
  })

  it('preserves dirty concept and relationship drafts when the session token refreshes', async () => {
    fetchMock.mockResolvedValueOnce(response(graph))
    const { rerender } = render(<KnowledgeReview token="old-token" source={source} onClose={() => undefined} />)
    await screen.findByText('Neural network')
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])

    fireEvent.change(screen.getByLabelText('Concept name'), { target: { value: 'Unsaved across refresh' } })
    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Relationship type' }))
    fireEvent.click(screen.getByRole('option', { name: 'DependsOn' }))
    fetchMock.mockResolvedValueOnce(response(graph))
    rerender(<KnowledgeReview token="new-token" source={source} onClose={() => undefined} />)

    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2))
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Unsaved across refresh')
    expect(screen.getByRole('combobox', { name: 'Relationship type' }).textContent).toContain('DependsOn')
    expect(fetchMock).toHaveBeenNthCalledWith(2, `/api/v1/sources/${source.id}/knowledge`, {
      method: 'GET',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'new-token' },
    })
  })

  it('reports unavailable processing, validation, authentication, and network errors without clearing drafts', async () => {
    fetchMock.mockResolvedValueOnce(response(graph))
    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    await screen.findByText('Neural network')
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    fireEvent.change(screen.getByLabelText('Concept name'), { target: { value: 'Keep my correction' } })

    fetchMock.mockResolvedValueOnce(response({ detail: 'Knowledge processing is not configured.' }, 503))
    fireEvent.click(screen.getByRole('button', { name: 'Process source' }))
    expect(await screen.findByText(/unavailable until an approved processor is configured/)).toBeTruthy()
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Keep my correction')

    fetchMock.mockResolvedValueOnce(response({ errors: { name: ['Name is invalid.'] } }, 400))
    fireEvent.click(screen.getByRole('button', { name: 'Save concept correction' }))
    expect(await screen.findByText('Name is invalid.')).toBeTruthy()
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Keep my correction')

    fetchMock.mockRejectedValueOnce(new Error('Network unavailable'))
    fireEvent.click(screen.getByRole('button', { name: 'Save concept correction' }))
    expect(await screen.findByText('Network unavailable')).toBeTruthy()
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Keep my correction')

    fetchMock.mockResolvedValueOnce(response({}, 401))
    fireEvent.click(screen.getByRole('button', { name: 'Save concept correction' }))
    expect(await screen.findByText(/session was not accepted/)).toBeTruthy()
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Keep my correction')
  })
})
