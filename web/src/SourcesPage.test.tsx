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
  vi.resetAllMocks()
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

describe('SourcesPage', () => {
  it('renders skeleton loading state with status role and actionable empty state with Capture notes CTA', async () => {
    let resolvePage!: (value: ReturnType<typeof response>) => void
    fetchMock.mockImplementationOnce(() => new Promise((resolve) => { resolvePage = resolve }))
    const onNavigateToCapture = vi.fn()
    render(<SourcesPage token="tok-1" onNavigateToCapture={onNavigateToCapture} />)

    expect(screen.getByRole('status', { name: 'Loading sources' })).toBeTruthy()
    resolvePage(response({ items: [], totalCount: 0, offset: 0, limit: 20 }))

    expect(await screen.findByText('No sources yet.')).toBeTruthy()
    expect(screen.getByText(/re-read original text, review extracted concepts/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Capture notes' }))
    expect(onNavigateToCapture).toHaveBeenCalledTimes(1)
  })

  it('renders semantic list without hr children, pipeline status, metadata, deduplication, and paginated Load more with counts', async () => {
    const s1 = makeSource('s1', 'Recently captured note', {
      subject: 'Physics',
      topic: 'Optics',
      source: 'Textbook',
      tags: ['waves', 'light', 'refraction', 'lenses'],
      conceptCount: 4,
      needsReviewCount: 2,
      activeRetrievalItemCount: 6,
    })
    const s2 = makeSource('s2', 'Older server note', {
      processingStatus: 'Pending',
      conceptCount: 0,
    })

    fetchMock
      .mockResolvedValueOnce(response({ items: [s1], totalCount: 2, offset: 0, limit: 20 }))
      .mockResolvedValueOnce(response({ items: [s2], totalCount: 2, offset: 1, limit: 20 }))

    render(<SourcesPage token="tok-1" recentlyCaptured={[s1]} />)

    expect(await screen.findByText('Recently captured note')).toBeTruthy()
    expect(screen.getAllByText('Recently captured note')).toHaveLength(1)
    expect(screen.getByRole('heading', { level: 3, name: 'Optics' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Filter by subject: Physics' })).toBeTruthy()
    expect(screen.getByText('Reference: Textbook')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Filter by tag: #waves' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Filter by tag: #light' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Filter by tag: #refraction' })).toBeTruthy()
    expect(screen.getByText('+1 more')).toBeTruthy()
    expect(screen.getByText('2 need review')).toBeTruthy()
    expect(screen.getByText('4 concepts · 6 recall items')).toBeTruthy()
    expect(screen.getByText('Showing 1 of 2')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'All (2)' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Needs review (1+)' })).toBeTruthy()

    const list = screen.getByRole('list')
    expect(list.querySelectorAll(':scope > hr')).toHaveLength(0)
    expect(document.querySelector('time[datetime="2026-12-01T12:00:00Z"]')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Load more (1 remaining)' }))
    expect(await screen.findByText('Older server note')).toBeTruthy()
    expect(screen.getByText('Not processed yet')).toBeTruthy()
    expect(screen.queryByRole('button', { name: /Load more/ })).toBeNull()
    expect(screen.getByRole('button', { name: 'Unprocessed (1)' })).toBeTruthy()
  })

  it('opens KnowledgeReview via row heading button or contextual button and returns cleanly via Escape', async () => {
    const s1 = makeSource('s1', 'Cell biology summary\nSecond line of detail')
    fetchMock.mockImplementation((url: string) => {
      if (url.startsWith('/api/v1/sources?')) {
        return Promise.resolve(response({ items: [s1], totalCount: 1, offset: 0, limit: 20 }))
      }
      if (url === '/api/v1/sources/s1/knowledge') {
        return Promise.resolve(response({ concepts: [], relationships: [], reviewHistory: [] }))
      }
      if (url === '/api/v1/sources/s1/retrieval-items') {
        return Promise.resolve(response([]))
      }
      throw new Error(`Unexpected request: ${url}`)
    })

    render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText(/Cell biology summary/)).toBeTruthy()

    const heading = screen.getByRole('heading', { level: 3 })
    const headingButton = heading.querySelector('button')
    expect(headingButton).toBeTruthy()
    expect(headingButton?.querySelector('h1, h2, h3, h4, h5, h6')).toBeNull()
    fireEvent.click(headingButton!)

    expect(await screen.findByText('No concepts or relationships are available for this source yet.')).toBeTruthy()
    expect(screen.getByRole('heading', { name: 'Original note' })).toBeTruthy()

    fireEvent.keyDown(window, { key: 'Escape' })
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Knowledge review' })).toBeNull())
    expect(screen.getByRole('heading', { name: 'Your sources' })).toBeTruthy()
  })

  it('offers Load more in the empty filtered state when exact tag matches live on later server pages', async () => {
    const page1OnlyTextMatch = makeSource('s1', 'Mentioned waves in prose only', { tags: ['optics'] })
    const page2ExactTagMatch = makeSource('s2', 'Tagged waves note', { tags: ['waves'] })
    fetchMock.mockImplementation((url: string) => {
      if (url.includes('q=waves') && url.includes('offset=0')) {
        return Promise.resolve(response({ items: [page1OnlyTextMatch], totalCount: 2, offset: 0, limit: 20 }))
      }
      if (url.includes('q=waves') && url.includes('offset=1')) {
        return Promise.resolve(response({ items: [page2ExactTagMatch], totalCount: 2, offset: 1, limit: 20 }))
      }
      return Promise.resolve(response({ items: [page2ExactTagMatch], totalCount: 2, offset: 0, limit: 20 }))
    })

    render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText('Tagged waves note')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Filter by tag: #waves' }))
    expect(await screen.findByText('No matching sources in loaded pages yet')).toBeTruthy()
    expect(screen.getByText('Showing 0 loaded matches (1 more to check)')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Load more (1 remaining)' }))
    expect(await screen.findByText('Tagged waves note')).toBeTruthy()
  })

  it('retries initial list errors and retries loadMore errors without wiping page 1', async () => {
    const s1 = makeSource('s1', 'First page note')
    const s2 = makeSource('s2', 'Second page note')
    fetchMock
      .mockRejectedValueOnce(new Error('Network down'))
      .mockResolvedValueOnce(response({ items: [s1], totalCount: 2, offset: 0, limit: 20 }))
      .mockRejectedValueOnce(new Error('Page 2 failed'))
      .mockResolvedValueOnce(response({ items: [s2], totalCount: 2, offset: 1, limit: 20 }))

    render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText('Network down')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Retry loading' }))
    expect(await screen.findByText('First page note')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Load more (1 remaining)' }))
    expect(await screen.findByText('Page 2 failed')).toBeTruthy()
    expect(screen.getByText('First page note')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Retry loading more' }))
    expect(await screen.findByText('Second page note')).toBeTruthy()
    expect(screen.getByText('First page note')).toBeTruthy()
    expect(fetchMock).toHaveBeenLastCalledWith('/api/v1/sources?offset=1&limit=20', expect.any(Object))
  })

  it('supports search, status counts, isolated clickable tag/subject filters, keyboard / hint, and clearing filters', async () => {
    const s1 = makeSource('s1', 'Wave interference notes', {
      subject: 'Physics',
      topic: 'Optics',
      tags: ['waves'],
      needsReviewCount: 1,
      conceptCount: 2,
    })
    const s2 = makeSource('s2', 'Unprocessed history draft', {
      processingStatus: 'Pending',
      conceptCount: 0,
    })

    fetchMock.mockImplementation((url: string) => {
      if (url.includes('status=needs-review')) {
        return Promise.resolve(response({ items: [s1], totalCount: 1, offset: 0, limit: 20 }))
      }
      if (url.includes('q=waves')) {
        return Promise.resolve(response({ items: [s1], totalCount: 1, offset: 0, limit: 20 }))
      }
      return Promise.resolve(response({ items: [s1, s2], totalCount: 2, offset: 0, limit: 20 }))
    })

    render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText('Wave interference notes')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'All (2)' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Needs review (1)' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Unprocessed (1)' })).toBeTruthy()
    expect(screen.getByText('/', { selector: '.MuiChip-label' })).toBeTruthy()

    fireEvent.keyDown(window, { key: '/' })
    const searchInput = screen.getByLabelText('Search sources') as HTMLInputElement
    expect(document.activeElement).toBe(searchInput)

    fireEvent.change(searchInput, { target: { value: 'interference' } })
    fireEvent.click(screen.getByRole('button', { name: 'Filter by tag: #waves' }))
    expect(searchInput.value).toBe('interference')
    expect(await screen.findByText('Tag: #waves')).toBeTruthy()
    expect(screen.queryByRole('heading', { name: 'Knowledge review' })).toBeNull()
    expect(screen.queryByText('Unprocessed history draft')).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Clear filters' }))
    expect(await screen.findByText('Unprocessed history draft')).toBeTruthy()
    expect((screen.getByLabelText('Search sources') as HTMLInputElement).value).toBe('')

    fireEvent.click(screen.getByRole('button', { name: 'Needs review (1)' }))
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(
      '/api/v1/sources?offset=0&limit=20&status=needs-review',
      expect.any(Object),
    ))
    expect(screen.queryByText('Unprocessed history draft')).toBeNull()
    expect(screen.getByRole('button', { name: 'All (2)' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Unprocessed (1)' })).toBeTruthy()
    expect(screen.getAllByText(/^Showing /)).toHaveLength(1)
  })

  it('hides the / hint and ignores the / shortcut when single-key shortcuts are disabled', async () => {
    window.localStorage.setItem('learning-platform.single-key-shortcuts', 'false')
    try {
      const s1 = makeSource('s1', 'Focus safety note')
      fetchMock.mockResolvedValueOnce(response({ items: [s1], totalCount: 1, offset: 0, limit: 20 }))

      render(<SourcesPage token="tok-1" />)
      expect(await screen.findByText('Focus safety note')).toBeTruthy()
      expect(screen.queryByText('/', { selector: '.MuiChip-label' })).toBeNull()

      fireEvent.keyDown(window, { key: '/' })
      expect(document.activeElement).not.toBe(screen.getByLabelText('Search sources'))
    } finally {
      window.localStorage.removeItem('learning-platform.single-key-shortcuts')
    }
  })

  it('applies initialStatusFilter on mount when deep-linking from Progress', async () => {
    const flagged = makeSource('s-flagged', 'Flagged cell notes', { needsReviewCount: 2, conceptCount: 3 })
    fetchMock.mockResolvedValueOnce(response({ items: [flagged], totalCount: 1, offset: 0, limit: 20 }))

    render(<SourcesPage token="tok-1" initialStatusFilter="needs-review" />)
    expect(await screen.findByText('Flagged cell notes')).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledWith(
      '/api/v1/sources?offset=0&limit=20&status=needs-review',
      expect.any(Object),
    )
    expect(
      screen.getByRole('button', { name: /Needs review/i }).getAttribute('aria-pressed'),
    ).toBe('true')
  })

  it('opens delete confirmation from overflow menu with cascade counts, cancels cleanly, and preserves pagination on token refresh', async () => {
    const s1 = makeSource('s1', 'Keep this note', {
      subject: 'Math',
      conceptCount: 3,
      activeRetrievalItemCount: 5,
      reviewCount: 7,
    })
    fetchMock.mockResolvedValueOnce(response({ items: [s1], totalCount: 1, offset: 0, limit: 20 }))

    const { rerender } = render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText('Keep this note')).toBeTruthy()

    // Silent JWT refresh must not trigger a cold reload
    rerender(<SourcesPage token="tok-2" />)
    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect(screen.getByText('Keep this note')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Math' }))
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Delete source' }))
    expect(await screen.findByRole('dialog')).toBeTruthy()
    expect(screen.getByText(/This action is permanent and cannot be undone/)).toBeTruthy()
    expect(screen.getByText('This will permanently remove 3 concepts, 5 recall items, 7 completed reviews.')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(screen.getByText('Keep this note')).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('deletes source via overflow menu, announces confirmation, updates count, and shows empty state', async () => {
    const s1 = makeSource('s1', 'Note to delete', { conceptCount: 0, activeRetrievalItemCount: 0, reviewCount: 0 })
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

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Note to delete' }))
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Delete source' }))
    expect(await screen.findByText('This source has no extracted concepts, recall items, or reviews yet.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Delete source' }))

    expect(await screen.findByText('Source deleted.')).toBeTruthy()
    expect(screen.getByText('No sources yet.')).toBeTruthy()
    expect(screen.queryByText('1 source')).toBeNull()
    expect(onSourceDeleted).toHaveBeenCalledWith('s1')
  })

  it('supports batch selection and deleting multiple sources with one summary confirmation', async () => {
    const s1 = makeSource('s1', 'Scratch note one')
    const s2 = makeSource('s2', 'Scratch note two')
    const onSourceDeleted = vi.fn()
    fetchMock.mockImplementation((url: string, init?: RequestInit) => {
      if (url.startsWith('/api/v1/sources?') && !init?.method) {
        return Promise.resolve(response({ items: [s1, s2], totalCount: 2, offset: 0, limit: 20 }))
      }
      if ((url === '/api/v1/sources/s1' || url === '/api/v1/sources/s2') && init?.method === 'DELETE') {
        return Promise.resolve({ ok: true, status: 204, json: async () => null })
      }
      throw new Error(`Unexpected request: ${init?.method ?? 'GET'} ${url}`)
    })

    render(<SourcesPage token="tok-1" onSourceDeleted={onSourceDeleted} />)
    expect(await screen.findByText('Scratch note one')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Select' }))
    fireEvent.click(screen.getByRole('button', { name: 'Select all shown' }))
    expect(screen.getByText('2 selected')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Delete selected' }))
    expect(await screen.findByText('Delete 2 learning sources?')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Delete 2 sources' }))

    expect(await screen.findByText('2 sources deleted.')).toBeTruthy()
    expect(screen.getByText('No sources yet.')).toBeTruthy()
    expect(onSourceDeleted).toHaveBeenCalledWith('s1')
    expect(onSourceDeleted).toHaveBeenCalledWith('s2')
  })

  it('tracks sequential bulk-delete progress and reports exact deleted vs remaining counts on mid-batch error', async () => {
    const s1 = makeSource('s1', 'Batch item one')
    const s2 = makeSource('s2', 'Batch item two')
    let resolveFirstDelete!: (value: { ok: boolean; status: number; json: () => Promise<null> }) => void
    fetchMock.mockImplementation((url: string, init?: RequestInit) => {
      if (url.startsWith('/api/v1/sources?') && !init?.method) {
        return Promise.resolve(response({ items: [s1, s2], totalCount: 2, offset: 0, limit: 20 }))
      }
      if (url === '/api/v1/sources/s1' && init?.method === 'DELETE') {
        return new Promise((resolve) => { resolveFirstDelete = resolve })
      }
      if (url === '/api/v1/sources/s2' && init?.method === 'DELETE') {
        return Promise.resolve(response({}, 500))
      }
      throw new Error(`Unexpected request: ${init?.method ?? 'GET'} ${url}`)
    })

    render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText('Batch item one')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Select' }))
    fireEvent.click(screen.getByRole('button', { name: 'Select all shown' }))
    fireEvent.click(screen.getByRole('button', { name: 'Delete selected' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Delete 2 sources' }))

    expect(await screen.findByRole('status')).toBeTruthy()
    expect(screen.getAllByText('Deleting 1 of 2…').length).toBeGreaterThanOrEqual(1)

    resolveFirstDelete({ ok: true, status: 204, json: async () => null })

    expect(await screen.findByText(/Deleted 1 of 2 sources\. 1 source remains\./)).toBeTruthy()
    expect(screen.getByRole('dialog')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByText('Batch item one')).toBeNull()
    expect(screen.getByText('Batch item two')).toBeTruthy()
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

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Protected note' }))
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Delete source' }))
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
      if (url === '/api/v1/sources/s1/retrieval-items') {
        return Promise.resolve(response([]))
      }
      if (url === '/api/v1/sources/s1' && init?.method === 'DELETE') {
        return Promise.resolve({ ok: true, status: 204, json: async () => null })
      }
      throw new Error(`Unexpected request: ${init?.method ?? 'GET'} ${url}`)
    })

    render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText('Detail view note')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Review knowledge: Detail view note' }))
    expect(await screen.findByText('No concepts or relationships are available for this source yet.')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Delete' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Delete source' }))

    expect(await screen.findByText('No sources yet.')).toBeTruthy()
  })

  it('renders Markdown formatting in source card previews for both untitled and titled sources', async () => {
    const untitled = makeSource(
      's-md-1',
      '# Photosynthesis\n- **Light reactions** in *thylakoid*\n  - Produces `ATP`',
    )
    const titled = makeSource(
      's-md-2',
      '> Remember: `n1 sin(θ1) = n2 sin(θ2)`\nSee [reference](https://example.test)',
      { subject: 'Physics', topic: 'Optics' },
    )
    fetchMock.mockResolvedValueOnce(response({ items: [untitled, titled], totalCount: 2, offset: 0, limit: 20 }))

    render(<SourcesPage token="tok-1" />)
    expect(await screen.findByText('Photosynthesis')).toBeTruthy()

    const listItems = screen.getAllByRole('listitem')
    expect(listItems).toHaveLength(2)

    const untitledHeading = listItems[0].querySelector('h3')
    expect(untitledHeading).toBeTruthy()
    expect(untitledHeading?.querySelector('[data-md-heading]')?.textContent).toBe('Photosynthesis')
    expect(untitledHeading?.querySelector('strong')?.textContent).toBe('Light reactions')
    expect(untitledHeading?.querySelector('em')?.textContent).toBe('thylakoid')
    expect(untitledHeading?.querySelector('code')?.textContent).toBe('ATP')
    expect(untitledHeading?.querySelector('h1, ul, li')).toBeNull()
    expect(untitledHeading?.textContent).not.toContain('# ')
    expect(untitledHeading?.textContent).not.toContain('**')

    expect(screen.getByRole('heading', { level: 3, name: 'Optics' })).toBeTruthy()
    expect(listItems[1].querySelector('[data-md-blockquote]')?.textContent).toContain('n1 sin(θ1) = n2 sin(θ2)')
    expect(listItems[1].querySelector('a')).toBeNull()
    expect(listItems[1].querySelector('[data-md-link]')?.textContent).toBe('reference')
  })
})
