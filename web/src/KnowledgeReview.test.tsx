// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { KnowledgeReview } from './KnowledgeReview'
import type { KnowledgeGraph } from './knowledge'
import type { LearningSource } from './sources'

const source: LearningSource = {
  id: 'source-1',
  originalText: 'Original source text remains unchanged.\nLine two of the study note.\nLine three.\nLine four beyond preview.',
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

function queueKnowledgeResponses(...entries: Array<ReturnType<typeof response> | Error>) {
  const queue = [...entries]
  fetchMock.mockImplementation((url: string) => {
    if (url.endsWith('/retrieval-items')) {
      return Promise.resolve(response([]))
    }
    const next = queue.shift()
    if (!next) throw new Error(`Unexpected request: ${url}`)
    if (next instanceof Error) return Promise.reject(next)
    return Promise.resolve(next)
  })
}

beforeEach(() => {
  vi.resetAllMocks()
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

describe('source-linked knowledge review', () => {
  it('renders original note provenance, human-readable header without raw ISO timestamp, and processes a source', async () => {
    const metadataFreeSource: LearningSource = {
      ...source,
      subject: null,
      topic: null,
      source: null,
    }
    queueKnowledgeResponses(response(emptyGraph), response(graph))
    render(<KnowledgeReview token="test-token" source={metadataFreeSource} onClose={() => undefined} />)

    expect(screen.getAllByText(/only your study note text/).length).toBeGreaterThanOrEqual(1)
    expect(screen.getAllByText(/accepted concept and connection text/).length).toBeGreaterThanOrEqual(1)
    expect(screen.getByText(/Captured /)).toBeTruthy()
    expect(screen.queryByText(/2026-01-01T00:00:00Z/)).toBeNull()
    expect(screen.getByText(/Line four beyond preview\./)).toBeTruthy()
    expect(await screen.findByText('No concepts or relationships are available for this source yet.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Process source' }))

    expect(await screen.findByText('Needs Review (2)')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Re-process source' })).toBeTruthy()
    expect(screen.getByText('Topic: General')).toBeTruthy()
    expect(screen.getByText('Neural network')).toBeTruthy()
    expect(screen.getByText('72% confidence')).toBeTruthy()
    expect(screen.getByText(/A neural network learns from examples\./)).toBeTruthy()
    expect(screen.getByText('Low confidence')).toBeTruthy()

    const noteToggle = screen.getByRole('button', { name: 'Show full note' })
    expect(noteToggle.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(noteToggle)
    expect(screen.getByRole('button', { name: 'Collapse note' }).getAttribute('aria-expanded')).toBe('true')

    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    expect(screen.getByText(/^Auto-accepted · System · /)).toBeTruthy()

    // Ensure only a single Privacy details disclosure is rendered (no stacked duplicate notice)
    expect(screen.getAllByRole('button', { name: 'Privacy details' })).toHaveLength(1)

    expect(fetchMock).toHaveBeenCalledWith(`/api/v1/sources/${source.id}/knowledge`, {
      method: 'GET',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })
    expect(fetchMock).toHaveBeenCalledWith(`/api/v1/sources/${source.id}/process`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })
    expect(document.querySelector('script')).toBeNull()
  })

  it('renders Original note with Markdown preview and toggles raw verbatim text', async () => {
    const markdownSource: LearningSource = {
      ...source,
      originalText: '# Cellular respiration\n- **ATP** is generated in *mitochondria*',
    }
    queueKnowledgeResponses(response(emptyGraph))
    render(<KnowledgeReview token="test-token" source={markdownSource} onClose={() => undefined} />)
    expect(await screen.findByText('No concepts or relationships are available for this source yet.')).toBeTruthy()

    const section = screen.getByRole('region', { name: 'Original note' })
    expect(section.querySelector('[data-md-heading]')?.textContent).toBe('Cellular respiration')
    expect(section.querySelector('strong')?.textContent).toBe('ATP')
    expect(section.querySelector('em')?.textContent).toBe('mitochondria')
    expect(section.textContent).not.toContain('# Cellular respiration')

    const rawToggle = screen.getByRole('button', { name: 'View raw text' })
    expect(rawToggle.getAttribute('aria-pressed')).toBe('false')
    fireEvent.click(rawToggle)
    expect(screen.getByRole('button', { name: 'View raw text' }).getAttribute('aria-pressed')).toBe('true')
    expect(section.textContent).toContain('# Cellular respiration')
  })

  it('defaults accepted items collapsed when pending items exist and expands on toggle to inspect provenance or edit', async () => {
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

    queueKnowledgeResponses(response(mixedGraph))
    const onClose = vi.fn()
    render(<KnowledgeReview token="test-token" source={source} onClose={onClose} />)

    expect(await screen.findByText('Needs Review (1)')).toBeTruthy()
    expect(screen.getByText('Accepted (2)')).toBeTruthy()
    expect(screen.queryByText('Gradient descent minimizes loss.')).toBeNull()
    expect(screen.queryByLabelText('Concept name')).toBeNull()

    const acceptedToggle = screen.getByRole('button', { name: 'Show accepted knowledge' })
    expect(acceptedToggle.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(acceptedToggle)
    expect(screen.getByRole('button', { name: 'Hide accepted knowledge' }).getAttribute('aria-expanded')).toBe('true')
    expect(screen.getByText('Gradient descent')).toBeTruthy()

    fireEvent.click(screen.getAllByRole('button', { name: 'Inspect / edit' })[0])
    expect(screen.getByText('Gradient descent minimizes loss.')).toBeTruthy()
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Gradient descent')
    expect(screen.getByText(/^Auto-accepted · System · /)).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Back to Sources' }))
    expect(onClose).toHaveBeenCalledTimes(1)
  })

  it('supports bulk Accept all for Needs Review items', async () => {
    const allAcceptedGraph: KnowledgeGraph = {
      ...graph,
      concepts: [{ ...concept, reviewStatus: 'Accepted' }],
      relationships: [{ ...relationship, reviewStatus: 'Accepted' }],
    }
    queueKnowledgeResponses(
      response(graph),
      response(null, 204),
      response(null, 204),
      response(allAcceptedGraph),
    )

    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    expect(await screen.findByText('Needs Review (2)')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Accept all' }))

    expect(await screen.findByText('All pending knowledge items accepted.')).toBeTruthy()
    expect(screen.getByText('Needs Review (0)')).toBeTruthy()
    expect(screen.getByText('Accepted (2)')).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledWith(`/api/v1/knowledge/concepts/${concept.id}/accept`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })
    expect(fetchMock).toHaveBeenCalledWith(`/api/v1/knowledge/relationships/${relationship.id}/accept`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    })
  })

  it('declutters concept editor, disables Save until dirty, resets on Cancel, and preserves unsaved text on validation failure', async () => {
    const conceptWithExample = {
      ...concept,
      applicationEvidence: 'Existing example excerpt from note.',
    }
    const graphWithExample: KnowledgeGraph = {
      ...graph,
      concepts: [conceptWithExample],
    }
    const correctedGraph: KnowledgeGraph = {
      ...graphWithExample,
      concepts: [{ ...conceptWithExample, name: 'Corrected name', definition: 'Corrected definition.', applicationEvidence: 'A neural network learns from examples.' }],
    }
    const acceptedGraph: KnowledgeGraph = {
      ...correctedGraph,
      concepts: [{ ...correctedGraph.concepts[0], reviewStatus: 'Accepted' }],
    }
    queueKnowledgeResponses(
      response(graphWithExample),
      response({ errors: { applicationEvidence: ['Evidence must match the source.'] } }, 400),
      response(null, 204),
      response(correctedGraph),
      response(null, 204),
      response(acceptedGraph),
    )
    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    await screen.findByText('Neural network')
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])

    // Duplicate example excerpt line is removed
    expect(screen.queryByText(/Current example excerpt:/)).toBeNull()
    // Save button disabled until dirty
    expect((screen.getByRole('button', { name: 'Save concept correction' }) as HTMLButtonElement).disabled).toBe(true)

    fireEvent.change(screen.getByLabelText('Concept name'), { target: { value: 'Temp edit' } })
    expect((screen.getByRole('button', { name: 'Save concept correction' }) as HTMLButtonElement).disabled).toBe(false)
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByLabelText('Concept name')).toBeNull()

    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Neural network')

    fireEvent.change(screen.getByLabelText('Concept name'), { target: { value: 'Corrected name' } })
    fireEvent.change(screen.getByLabelText('Definition'), { target: { value: 'Corrected definition.' } })
    fireEvent.change(screen.getByLabelText('Real-world example from your notes (optional)'), {
      target: { value: 'A neural network learns from examples.' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Save concept correction' }))

    expect(await screen.findByText('Evidence must match the source.')).toBeTruthy()
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Corrected name')
    expect((screen.getByLabelText('Definition') as HTMLInputElement).value).toBe('Corrected definition.')

    fireEvent.click(screen.getByRole('button', { name: 'Save concept correction' }))
    expect(await screen.findByText('Knowledge updated.')).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledWith(`/api/v1/knowledge/concepts/${concept.id}`, {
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
    fireEvent.click(screen.getAllByRole('button', { name: 'Accept' })[0])
    expect(await screen.findByText('Accepted (1)')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Show accepted knowledge' }))
    expect((screen.getByLabelText('Definition') as HTMLInputElement).value).toBe('Unsaved text stays here.')
  })

  it('corrects relationships and supports plain-wording flagging and rejection with Undo', async () => {
    const corrected = { ...relationship, type: 'DependsOn' }
    const revisedGraph: KnowledgeGraph = { ...graph, relationships: [corrected] }
    queueKnowledgeResponses(
      response(graph),
      response(null, 204),
      response(revisedGraph),
      response(null, 204),
      response(revisedGraph),
      response(null, 204),
      response(revisedGraph),
      response(null, 204),
      response(revisedGraph),
      response(null, 204),
      response(revisedGraph),
      response(null, 204),
      response(revisedGraph),
      response(null, 204),
      response(revisedGraph),
      response(null, 204),
      response(revisedGraph),
    )
    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    await screen.findByText(/Neural network — Uses/)
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])

    expect((screen.getByRole('button', { name: 'Save relationship correction' }) as HTMLButtonElement).disabled).toBe(true)
    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Relationship type' }))
    fireEvent.click(screen.getByRole('option', { name: 'Depends on' }))
    fireEvent.click(screen.getByRole('button', { name: 'Save relationship correction' }))
    expect(await screen.findByText(/Neural network — Depends on/)).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledWith(`/api/v1/knowledge/relationships/${relationship.id}`, {
      method: 'PATCH',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token', 'Content-Type': 'application/json' },
      body: JSON.stringify({ type: 'DependsOn' }),
    })

    // Flag disclosure starts collapsed with plain personal-workflow copy
    const flagToggles = screen.getAllByRole('button', { name: 'Flag for later review' })
    expect(flagToggles[1].getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(flagToggles[1])
    fireEvent.change(screen.getByLabelText('Personal note'), {
      target: { value: 'Explain this connection.' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Flag relationship for review' }))
    await screen.findByText('Knowledge updated.')
    expect(fetchMock).toHaveBeenCalledWith(`/api/v1/knowledge/relationships/${relationship.id}/clarify`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token', 'Content-Type': 'application/json' },
      body: JSON.stringify({ note: 'Explain this connection.' }),
    })

    fireEvent.click(screen.getAllByRole('button', { name: 'Reject' })[1])
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(`/api/v1/knowledge/relationships/${relationship.id}/reject`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    }))
    // Inline Undo restores NeedsReview/ClarificationRequested item via clarify (not promote to Accepted)
    fireEvent.click(await screen.findByRole('button', { name: 'Undo' }))
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(`/api/v1/knowledge/relationships/${relationship.id}/clarify`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token', 'Content-Type': 'application/json' },
      body: JSON.stringify({ note: 'Explain this connection.' }),
    }))
    expect(await screen.findByText(/Restored "/)).toBeTruthy()

    fireEvent.click(screen.getAllByRole('button', { name: 'Accept' })[1])
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(`/api/v1/knowledge/relationships/${relationship.id}/accept`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    }))

    fireEvent.click(flagToggles[0])
    fireEvent.change(screen.getAllByLabelText('Personal note')[0], {
      target: { value: 'Clarify the concept.' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Flag concept for review' }))
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(`/api/v1/knowledge/concepts/${concept.id}/clarify`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token', 'Content-Type': 'application/json' },
      body: JSON.stringify({ note: 'Clarify the concept.' }),
    }))

    fireEvent.click(screen.getAllByRole('button', { name: 'Reject' })[0])
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(`/api/v1/knowledge/concepts/${concept.id}/reject`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    }))
  })

  it('restores an accepted concept via Undo after rejection', async () => {
    const acceptedGraph: KnowledgeGraph = {
      ...graph,
      concepts: [{ ...concept, reviewStatus: 'Accepted' }],
      relationships: [],
    }
    const rejectedGraph: KnowledgeGraph = {
      ...graph,
      concepts: [{ ...concept, reviewStatus: 'Rejected' }],
      relationships: [],
    }
    queueKnowledgeResponses(
      response(acceptedGraph),
      response(null, 204),
      response(rejectedGraph),
      response(null, 204),
      response(acceptedGraph),
    )
    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    expect(await screen.findByText('Neural network')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Reject' }))
    expect(await screen.findByText('Rejected "Neural network".')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Undo' }))
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(`/api/v1/knowledge/concepts/${concept.id}/accept`, {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'test-token' },
    }))
    expect(await screen.findByText('Restored "Neural network".')).toBeTruthy()
  })

  it('shows a relationship draft selection and retains it after a failed save', async () => {
    queueKnowledgeResponses(
      response(graph),
      response({ errors: { type: ['Relationship type is invalid.'] } }, 400),
    )
    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    await screen.findByText(/Neural network — Uses/)
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[1])
    await screen.findByRole('combobox', { name: 'Relationship type' })

    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Relationship type' }))
    fireEvent.click(screen.getByRole('option', { name: 'Depends on' }))
    expect(screen.getByRole('combobox', { name: 'Relationship type' }).textContent).toContain('Depends on')

    fireEvent.click(screen.getByRole('button', { name: 'Save relationship correction' }))
    expect(await screen.findByText('Relationship type is invalid.')).toBeTruthy()
    expect(screen.getByRole('combobox', { name: 'Relationship type' }).textContent).toContain('Depends on')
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
    queueKnowledgeResponses(
      response(multiGraph),
      response({ errors: { name: ['Correction failed.'] } }, 400),
      response(null, 204),
      response(refreshedGraph),
    )
    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    await screen.findByText('Backpropagation')
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])

    const conceptNames = screen.getAllByLabelText('Concept name')
    fireEvent.change(conceptNames[0], { target: { value: 'Unsubmitted neural network' } })
    fireEvent.click(screen.getAllByRole('button', { name: 'Save concept correction' })[0])
    expect(await screen.findByText('Correction failed.')).toBeTruthy()

    fireEvent.change(screen.getAllByLabelText('Concept name')[1], {
      target: { value: 'Corrected backpropagation' },
    })
    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Relationship type' }))
    fireEvent.click(screen.getByRole('option', { name: 'Depends on' }))
    fireEvent.click(screen.getAllByRole('button', { name: 'Save concept correction' })[1])

    expect(await screen.findByText('Knowledge updated.')).toBeTruthy()
    expect((screen.getAllByLabelText('Concept name')[0] as HTMLInputElement).value).toBe('Unsubmitted neural network')
    expect((screen.getAllByLabelText('Concept name')[1] as HTMLInputElement).value).toBe('Corrected backpropagation')
    expect(screen.getByRole('combobox', { name: 'Relationship type' }).textContent).toContain('Depends on')
  })

  it('preserves dirty concept and relationship drafts when the session token refreshes', async () => {
    queueKnowledgeResponses(response(graph), response(graph))
    const { rerender } = render(<KnowledgeReview token="old-token" source={source} onClose={() => undefined} />)
    await screen.findByText('Neural network')
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])

    fireEvent.change(screen.getByLabelText('Concept name'), { target: { value: 'Unsaved across refresh' } })
    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Relationship type' }))
    fireEvent.click(screen.getByRole('option', { name: 'Depends on' }))
    rerender(<KnowledgeReview token="new-token" source={source} onClose={() => undefined} />)

    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(`/api/v1/sources/${source.id}/knowledge`, {
      method: 'GET',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'new-token' },
    }))
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Unsaved across refresh')
    expect(screen.getByRole('combobox', { name: 'Relationship type' }).textContent).toContain('Depends on')
  })

  it('requires confirmation before re-processing and reports errors without clearing drafts', async () => {
    queueKnowledgeResponses(
      response(graph),
      response({ detail: 'Knowledge processing is not configured.' }, 503),
      response({ errors: { name: ['Name is invalid.'] } }, 400),
      new Error('Network unavailable'),
      response({}, 401),
    )
    render(<KnowledgeReview token="test-token" source={source} onClose={() => undefined} />)
    await screen.findByText('Neural network')
    fireEvent.click(screen.getAllByRole('button', { name: 'Edit' })[0])
    fireEvent.change(screen.getByLabelText('Concept name'), { target: { value: 'Keep my correction' } })

    fireEvent.click(screen.getByRole('button', { name: 'Re-process source' }))
    expect(screen.getByText(/Existing review decisions or unsaved edits may be replaced/)).toBeTruthy()
    fireEvent.click(screen.getAllByRole('button', { name: 'Cancel' })[0])
    expect(screen.queryByText(/Existing review decisions or unsaved edits may be replaced/)).toBeNull()
    expect(fetchMock).toHaveBeenCalledTimes(2)

    fireEvent.click(screen.getByRole('button', { name: 'Re-process source' }))
    fireEvent.click(screen.getByRole('button', { name: 'Confirm re-process' }))
    expect(await screen.findByText(/unavailable until an approved processor is configured/)).toBeTruthy()
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Keep my correction')

    fireEvent.click(screen.getByRole('button', { name: 'Save concept correction' }))
    expect(await screen.findByText('Name is invalid.')).toBeTruthy()
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Keep my correction')

    fireEvent.click(screen.getByRole('button', { name: 'Save concept correction' }))
    expect(await screen.findByText('Network unavailable')).toBeTruthy()
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Keep my correction')

    fireEvent.click(screen.getByRole('button', { name: 'Save concept correction' }))
    expect(await screen.findByText(/session was not accepted/)).toBeTruthy()
    expect((screen.getByLabelText('Concept name') as HTMLInputElement).value).toBe('Keep my correction')
  })
})
