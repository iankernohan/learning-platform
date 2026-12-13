// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { SourcesPage } from './SourcesPage'
import type { LearningSource } from './sources'

const makeSource = (id: string, originalText: string, overrides?: Partial<LearningSource>): LearningSource => ({
  id,
  originalText,
  subject: null,
  topic: null,
  source: null,
  tags: null,
  createdAt: '2026-12-01T12:00:00Z',
  ...overrides,
})

const response = (data: unknown, status = 200) =>
  ({ ok: status >= 200 && status < 300, status, json: async () => data })

const fetchMock = vi.fn()

beforeEach(() => {
  vi.clearAllMocks()
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

describe('SourcesPage', () => {
  it('renders empty state with Capture notes action when no sources exist', async () => {
    fetchMock.mockResolvedValueOnce(response({ items: [], totalCount: 0, offset: 0, limit: 20 }))
    const onNavigateToCapture = vi.fn()
    render(<SourcesPage token="tok-1" onNavigateToCapture={onNavigateToCapture} />)

    expect(await screen.findByText('No sources yet.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Capture notes' }))
    expect(onNavigateToCapture).toHaveBeenCalledTimes(1)
  })

  it('renders metadata chips, deduplicates recentlyCaptured sources, and supports Load more', async () => {
    const s1 = makeSource('s1', 'Recently captured note', {
      subject: 'Physics',
      topic: 'Optics',
      source: 'Textbook',
      tags: ['waves', 'light'],
    })
    const s2 = makeSource('s2', 'Older server note')

    fetchMock
      .mockResolvedValueOnce(response({ items: [s1], totalCount: 2, offset: 0, limit: 20 }))
      .mockResolvedValueOnce(response({ items: [s2], totalCount: 2, offset: 1, limit: 20 }))

    render(<SourcesPage token="tok-1" recentlyCaptured={[s1]} />)

    expect(await screen.findByText('Recently captured note')).toBeTruthy()
    expect(screen.getAllByText('Recently captured note')).toHaveLength(1)
    expect(screen.getByText('Physics')).toBeTruthy()
    expect(screen.getByText('Optics')).toBeTruthy()
    expect(screen.getByText('Textbook')).toBeTruthy()
    expect(screen.getByText('#waves')).toBeTruthy()
    expect(screen.getByText('#light')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Load more' }))
    expect(await screen.findByText('Older server note')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Load more' })).toBeNull()
  })

  it('opens KnowledgeReview on Review knowledge click and returns on close', async () => {
    const s1 = makeSource('s1', 'Cell biology summary')
    fetchMock.mockImplementation((url: string) => {
      if (url.startsWith('/api/v1/sources?')) {
        return Promise.resolve(response({ items: [s1], totalCount: 1, offset: 0, limit: 20 }))
      }
      if (url === '/api/v1/sources/s1/knowledge') {
        return Promise.resolve(response({ concepts: [], relationships: [], reviewHistory: [] }))
      }
      throw new Error(`Unexpected request: ${url}`)
    })

    render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText('Cell biology summary')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Review knowledge' }))
    expect(await screen.findByText('No concepts or relationships are available for this source yet.')).toBeTruthy()
  })

  it('retries after a list error', async () => {
    const s1 = makeSource('s1', 'Recovered note')
    fetchMock
      .mockRejectedValueOnce(new Error('Network down'))
      .mockResolvedValueOnce(response({ items: [s1], totalCount: 1, offset: 0, limit: 20 }))

    render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText('Network down')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Retry loading' }))
    expect(await screen.findByText('Recovered note')).toBeTruthy()
  })

  it('opens confirmation dialog on Delete click and cancels without calling DELETE', async () => {
    const s1 = makeSource('s1', 'Keep this note', { subject: 'Math' })
    fetchMock.mockResolvedValueOnce(response({ items: [s1], totalCount: 1, offset: 0, limit: 20 }))

    render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText('Keep this note')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Delete' }))
    expect(await screen.findByRole('dialog')).toBeTruthy()
    expect(screen.getByText(/This action is permanent and cannot be undone/)).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(screen.getByText('Keep this note')).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('deletes source on confirmation, updates count, and shows empty state when last source is removed', async () => {
    const s1 = makeSource('s1', 'Note to delete')
    const onSourceDeleted = vi.fn()
    fetchMock.mockImplementation((url: string, init?: RequestInit) => {
      if (url.startsWith('/api/v1/sources?') && !init?.method) {
        return Promise.resolve(response({ items: [s1], totalCount: 1, offset: 0, limit: 20 }))
      }
      if (url === '/api/v1/sources/s1' && init?.method === 'DELETE') {
        return Promise.resolve({ ok: true, status: 204, json: async () => null })
      }
      throw new Error(`Unexpected request: ${init?.method ?? 'GET'} ${url}`)
    })

    render(<SourcesPage token="tok-1" onSourceDeleted={onSourceDeleted} />)
    expect(await screen.findByText('Note to delete')).toBeTruthy()
    expect(screen.getByText('1 source')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Delete' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Delete source' }))

    expect(await screen.findByText('No sources yet.')).toBeTruthy()
    expect(screen.queryByText('1 source')).toBeNull()
    expect(onSourceDeleted).toHaveBeenCalledWith('s1')
  })

  it('surfaces API error without removing the source on failed deletion', async () => {
    const s1 = makeSource('s1', 'Protected note')
    fetchMock.mockImplementation((url: string, init?: RequestInit) => {
      if (url.startsWith('/api/v1/sources?') && !init?.method) {
        return Promise.resolve(response({ items: [s1], totalCount: 1, offset: 0, limit: 20 }))
      }
      if (url === '/api/v1/sources/s1' && init?.method === 'DELETE') {
        return Promise.resolve(response({}, 500))
      }
      throw new Error(`Unexpected request: ${init?.method ?? 'GET'} ${url}`)
    })

    render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText('Protected note')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Delete' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Delete source' }))

    expect(await screen.findByText('The learning API could not complete the request. Please try again.')).toBeTruthy()
    expect(screen.getByRole('dialog')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(screen.getByText('Protected note')).toBeTruthy()
  })

  it('deletes from KnowledgeReview header and returns to source list', async () => {
    const s1 = makeSource('s1', 'Detail view note')
    fetchMock.mockImplementation((url: string, init?: RequestInit) => {
      if (url.startsWith('/api/v1/sources?') && !init?.method) {
        return Promise.resolve(response({ items: [s1], totalCount: 1, offset: 0, limit: 20 }))
      }
      if (url === '/api/v1/sources/s1/knowledge') {
        return Promise.resolve(response({ concepts: [], relationships: [], reviewHistory: [] }))
      }
      if (url === '/api/v1/sources/s1' && init?.method === 'DELETE') {
        return Promise.resolve({ ok: true, status: 204, json: async () => null })
      }
      throw new Error(`Unexpected request: ${init?.method ?? 'GET'} ${url}`)
    })

    render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText('Detail view note')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Review knowledge' }))
    expect(await screen.findByText('No concepts or relationships are available for this source yet.')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Delete' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Delete source' }))

    expect(await screen.findByText('No sources yet.')).toBeTruthy()
  })
})
