// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Session } from '@supabase/supabase-js'
import App from './App'
import type { LearningSource } from './sources'
import { DARK_THEME_COLOR, LIGHT_THEME_COLOR } from './theme'

const mocks = vi.hoisted(() => ({
  callback: undefined as ((event: string, session: Session | null) => void) | undefined,
  signInWithPassword: vi.fn(),
  signUp: vi.fn(),
  resetPasswordForEmail: vi.fn(),
  signOut: vi.fn(),
  unsubscribe: vi.fn(),
}))

vi.mock('./auth', () => ({
  auth: {
    onAuthStateChange: (callback: typeof mocks.callback) => {
      mocks.callback = callback
      return { data: { subscription: { unsubscribe: mocks.unsubscribe } } }
    },
    signInWithPassword: mocks.signInWithPassword,
    signUp: mocks.signUp,
    resetPasswordForEmail: mocks.resetPasswordForEmail,
    signOut: mocks.signOut,
  },
}))

const session = (id: string, token: string, email?: string) =>
  ({ user: { id, email }, access_token: token }) as Session
const source = (id: string, originalText: string): LearningSource => ({
  id, originalText, subject: null, topic: null, source: null, tags: null, createdAt: '2026-01-01T00:00:00Z',
})
const page = (items: LearningSource[], totalCount = items.length) =>
  ({ items, totalCount, offset: 0, limit: 20 })
const grantedConsent = {
  isGranted: true,
  disclosureVersion: '1',
  grantedAt: '2026-11-17T12:00:00Z',
  withdrawnAt: null,
}
const ungrantedConsent = {
  isGranted: false,
  disclosureVersion: '1',
  grantedAt: null,
  withdrawnAt: null,
}
const emptyProgress = {
  counts: {
    sources: 0,
    concepts: { total: 0, accepted: 0, needsReview: 0 },
    activeRetrievalItems: 0,
    due: { due: 0, overdue: 0 },
  },
  weeklyAccuracy: [],
  missedConcepts: [],
}
const defaultReviewPreferences = {
  targetDurationMinutes: 10,
  maximumDueItemsPerSession: 20,
  maximumNewItemsPerUtcDay: 5,
  desiredRetention: 0.9,
}
const response = (data: unknown, status = 200) =>
  ({ ok: status >= 200 && status < 300, status, json: async () => data })
const fetchMock = vi.fn()

function authChange(next: Session | null) {
  act(() => mocks.callback?.('SIGNED_IN', next))
}

async function signedIn() {
  render(<App />)
  authChange(session('user-1', 'access-1', 'learner@example.test'))
  await screen.findByRole('heading', { name: 'Capture learning notes' })
}

function mockMobileViewport(isMobile: boolean) {
  vi.stubGlobal('matchMedia', vi.fn().mockImplementation((query: string) => ({
    matches: isMobile && query.includes('max-width'),
    media: query,
    onchange: null,
    addListener: vi.fn(),
    removeListener: vi.fn(),
    addEventListener: vi.fn(),
    removeEventListener: vi.fn(),
    dispatchEvent: vi.fn(),
  })))
}

beforeEach(() => {
  vi.clearAllMocks()
  window.localStorage.clear()
  window.sessionStorage.clear()
  const meta = document.querySelector('meta[name="theme-color"]')
  if (meta) {
    meta.setAttribute('content', LIGHT_THEME_COLOR)
  }
  vi.stubGlobal('fetch', fetchMock)
  fetchMock.mockImplementation((url: string) => {
    if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
    if (url === '/api/v1/dashboard/progress') return Promise.resolve(response(emptyProgress))
    if (url === '/api/v1/review-preferences') return Promise.resolve(response(defaultReviewPreferences))
    return Promise.resolve(response(page([])))
  })
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
  window.localStorage.clear()
  window.sessionStorage.clear()
  document.title = 'Personal Learning & Retention Platform'
  window.history.replaceState({}, '', '/')
})

describe('authenticated source capture and navigation shell', () => {
  it('shows loading and unauthenticated states and supports sign in, create account, password reset, and pre-auth theme toggle', async () => {
    let resolveSignIn!: (value: { data: object; error: null }) => void
    mocks.signInWithPassword.mockImplementation(() => new Promise((resolve) => { resolveSignIn = resolve }))
    mocks.signUp.mockResolvedValue({ data: { session: null }, error: null })
    mocks.resetPasswordForEmail.mockResolvedValue({ data: {}, error: null })
    render(<App />)
    const loadingStatus = screen.getByRole('status', { name: 'Loading session' })
    expect(loadingStatus).toBeTruthy()
    expect(screen.getByText('Loading session…')).toBeTruthy()
    authChange(null)
    expect(fetchMock).not.toHaveBeenCalled()

    // Pre-auth header has theme toggle and brand is not an h1
    expect(screen.getByText('Learning Workspace').tagName).toBe('SPAN')
    expect(screen.getByRole('heading', { level: 1, name: 'Sign in' })).toBeTruthy()
    const themeToggle = screen.getByRole('button', { name: 'Switch to dark mode' })
    fireEvent.click(themeToggle)
    expect(screen.getByRole('button', { name: 'Switch to light mode' })).toBeTruthy()

    // Sign-in uses current-password and shows busy state
    const passwordInput = screen.getByLabelText(/Password/) as HTMLInputElement
    expect(passwordInput.autocomplete).toBe('current-password')
    fireEvent.change(screen.getByLabelText(/Email/), { target: { value: 'learner@example.test' } })
    fireEvent.change(passwordInput, { target: { value: 'password-for-test' } })
    const signInSubmit = screen.getAllByRole('button', { name: 'Sign in' })
      .find((el) => el.getAttribute('type') === 'submit')!
    fireEvent.click(signInSubmit)
    expect(await screen.findByRole('button', { name: 'Signing in…' })).toBeTruthy()
    await act(async () => resolveSignIn({ data: {}, error: null }))
    await waitFor(() => expect(mocks.signInWithPassword).toHaveBeenCalledWith({ email: 'learner@example.test', password: 'password-for-test' }))

    // Create account toggle switches heading and autoComplete to new-password
    fireEvent.click(screen.getByRole('button', { name: 'Create account' }))
    expect(screen.getByRole('heading', { level: 1, name: 'Create account' })).toBeTruthy()
    expect((screen.getByLabelText(/Password/) as HTMLInputElement).autocomplete).toBe('new-password')
    const createSubmit = screen.getAllByRole('button', { name: 'Create account' })
      .find((el) => el.getAttribute('type') === 'submit')!
    fireEvent.click(createSubmit)
    expect(await screen.findByText(/Check your email/)).toBeTruthy()
    expect(mocks.signUp).toHaveBeenCalledWith({ email: 'learner@example.test', password: 'password-for-test' })

    // Switch back to Sign in and trigger Forgot password reset flow
    fireEvent.click(screen.getByRole('button', { name: 'Sign in', pressed: false }))
    fireEvent.click(screen.getByRole('button', { name: 'Forgot password?' }))
    expect(screen.getByRole('heading', { level: 1, name: 'Reset password' })).toBeTruthy()
    fireEvent.change(screen.getByLabelText(/Email/), { target: { value: 'learner@example.test' } })
    fireEvent.click(screen.getByRole('button', { name: 'Send reset link' }))
    expect(await screen.findByText(/password reset link/i)).toBeTruthy()
    expect(mocks.resetPasswordForEmail).toHaveBeenCalledWith('learner@example.test')
    fireEvent.click(screen.getByRole('button', { name: 'Back to sign in' }))
    expect(screen.getByRole('heading', { level: 1, name: 'Sign in' })).toBeTruthy()
  })

  it('does not render Your sources on the main Capture screen and syncs newly captured sources to Sources page', async () => {
    await signedIn()
    expect(screen.queryByText('Your sources')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Sign out' })).toBeNull()

    const text = '  First line\nSecond line  '
    let resolveSave!: (value: ReturnType<typeof response>) => void
    fetchMock.mockImplementationOnce(() => new Promise((resolve) => { resolveSave = resolve }))
    fireEvent.change(screen.getByLabelText('Study note'), { target: { value: text } })
    fireEvent.click(screen.getByRole('button', { name: 'Add optional details' }))
    fireEvent.change(screen.getByLabelText('Subject'), { target: { value: 'Biology' } })
    fireEvent.change(screen.getByLabelText('Topic'), { target: { value: 'Cells' } })
    fireEvent.change(screen.getByLabelText('Reference'), { target: { value: 'Book' } })
    const tagsInput = screen.getByLabelText('Tags')
    fireEvent.change(tagsInput, { target: { value: 'one, two' } })
    fireEvent.keyDown(tagsInput, { key: 'Enter' })
    fireEvent.click(screen.getByRole('button', { name: 'Save & process' }))
    expect(screen.queryByText(/Source saved/)).toBeNull()
    expect((screen.getByLabelText('Study note') as HTMLInputElement).value).toBe(text)
    expect(fetchMock).toHaveBeenLastCalledWith('/api/v1/sources/capture-and-process', {
      method: 'POST',
      cache: 'no-store',
      signal: expect.any(AbortSignal),
      headers: { Authorization: 'Bearer ' + 'access-1', 'Content-Type': 'application/json' },
      body: JSON.stringify({ originalText: text, subject: 'Biology', topic: 'Cells', source: 'Book', tags: ['one', 'two'] }),
    })
    await act(async () => resolveSave(response({
      source: { ...source('new', text), subject: 'Biology', topic: 'Cells' },
      saved: true,
      extracted: true,
      itemsGenerated: 2,
      needsReviewCount: 1,
      aiUnavailable: false,
      consentRequired: false,
      processingError: null,
    }, 200)))
    expect(await screen.findByText('Source saved and knowledge extracted. Generated 2 recall items · first recall scheduled in 24 hours. 1 concept needs review.')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Inspect extracted concepts' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Practice early' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'View in Sources' })).toBeNull()
    expect((screen.getByLabelText('Study note') as HTMLInputElement).value).toBe('')
    expect(screen.queryByText('Your sources')).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    expect(await screen.findByRole('heading', { name: 'Your sources' })).toBeTruthy()
    const preview = await screen.findByText(/First line/)
    expect(preview.querySelector('br')).toBeTruthy()
    expect(preview.textContent).toContain('First line')
    expect(preview.textContent).toContain('Second line')
  })

  it('shows graceful fallback notice when AI is unconsented or unavailable without losing the saved source', async () => {
    await signedIn()
    fireEvent.change(screen.getByLabelText('Study note'), { target: { value: 'Unconsented notes' } })
    fetchMock.mockResolvedValueOnce(response({
      source: source('src-1', 'Unconsented notes'),
      saved: true,
      extracted: false,
      itemsGenerated: 0,
      needsReviewCount: 0,
      aiUnavailable: false,
      consentRequired: true,
      processingError: null,
    }, 200))
    fireEvent.click(screen.getByRole('button', { name: 'Save & process' }))
    expect(await screen.findByText(/Automatic AI processing was skipped because external AI consent has not been granted/)).toBeTruthy()

    fireEvent.change(screen.getByLabelText('Study note'), { target: { value: 'Unavailable notes' } })
    fetchMock.mockResolvedValueOnce(response({
      source: { ...source('src-2', 'Unavailable notes'), subject: null, topic: null },
      saved: true,
      extracted: false,
      itemsGenerated: 0,
      needsReviewCount: 0,
      aiUnavailable: true,
      consentRequired: false,
      processingError: null,
    }, 200))
    fireEvent.click(screen.getByRole('button', { name: 'Save & process' }))
    expect(await screen.findByText(/AI processing is currently unavailable; you can process this source later/)).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    expect(await screen.findByText('Unconsented notes')).toBeTruthy()
    expect(screen.getByText('Unavailable notes')).toBeTruthy()
  })

  it('lists pages on the Sources page with bearer credentials and signs out from Settings', async () => {
    let sourcePage = 0
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') return Promise.resolve(response(emptyProgress))
      if (url === '/api/v1/review-preferences') return Promise.resolve(response(defaultReviewPreferences))
      if (url.startsWith('/api/v1/sources?')) {
        sourcePage++
        return Promise.resolve(response(sourcePage === 1
          ? page([source('1', 'First')], 2)
          : page([source('2', 'Second')], 2)))
      }
      throw new Error(`Unexpected request: ${url}`)
    })
    mocks.signOut.mockResolvedValue({ error: null })
    render(<App />)
    authChange(session('user-1', 'access-1', 'learner@example.test'))
    await screen.findByRole('heading', { name: 'Capture learning notes' })

    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    expect(await screen.findByText('First')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Load more (1 remaining)' }))
    expect(await screen.findByText('Second')).toBeTruthy()
    expect(fetchMock).toHaveBeenLastCalledWith('/api/v1/sources?offset=1&limit=20', { cache: 'no-store', headers: { Authorization: 'Bearer ' + 'access-1' } })

    fireEvent.click(screen.getByRole('button', { name: 'Settings' }))
    expect(await screen.findByRole('heading', { name: 'Account' })).toBeTruthy()
    expect(screen.getByText('Signed in as learner@example.test.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))
    await waitFor(() => expect(mocks.signOut).toHaveBeenCalled())
    authChange(null)
    expect(screen.queryByText('First')).toBeNull()
    expect(screen.getByRole('heading', { level: 1, name: 'Sign in' })).toBeTruthy()
  })

  it('opens knowledge review for a listed source and returns to list via Sources nav or browser Back', async () => {
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') return Promise.resolve(response(emptyProgress))
      if (url === '/api/v1/sources?offset=0&limit=20') {
        return Promise.resolve(response(page([source('source-1', 'Original source text')])))
      }
      if (url === '/api/v1/sources/source-1/knowledge') {
        return Promise.resolve(response({ concepts: [], relationships: [], reviewHistory: [] }))
      }
      if (url === '/api/v1/sources/source-1/retrieval-items') {
        return Promise.resolve(response([]))
      }
      throw new Error(`Unexpected request: ${url}`)
    })
    render(<App />)
    authChange(session('user-1', 'access-1'))
    await screen.findByRole('heading', { name: 'Capture learning notes' })

    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    expect(await screen.findByText('Original source text')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Review knowledge: Original source text' }))
    expect(await screen.findByText('No concepts or relationships are available for this source yet.')).toBeTruthy()
    expect(window.location.search).toContain('sourceId=source-1')
    expect(fetchMock).toHaveBeenCalledWith('/api/v1/sources/source-1/knowledge', {
      method: 'GET',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'access-1' },
    })

    // Clicking Sources in primary navigation exits KnowledgeReview back to the list
    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Knowledge review' })).toBeNull())
    expect(screen.getByRole('heading', { name: 'Your sources' })).toBeTruthy()

    // Re-open and simulate browser Back via popstate
    fireEvent.click(screen.getByRole('button', { name: 'Review knowledge: Original source text' }))
    expect(await screen.findByRole('heading', { name: 'Knowledge review' })).toBeTruthy()
    window.history.replaceState({}, '', '/?view=sources')
    fireEvent.popState(window)
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Knowledge review' })).toBeNull())
    expect(screen.getByRole('heading', { name: 'Your sources' })).toBeTruthy()
  })

  it('keeps form data on validation, 401, API validation and network errors', async () => {
    await signedIn()
    const initialRequestCount = fetchMock.mock.calls.length
    fireEvent.click(screen.getByRole('button', { name: 'Save & process' }))
    expect(screen.getByText('Study note must not be empty.')).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledTimes(initialRequestCount)
    fireEvent.change(screen.getByLabelText('Study note'), { target: { value: 'Keep me' } })
    expect(screen.queryByText('Study note must not be empty.')).toBeNull()
    fetchMock.mockResolvedValueOnce(response({}, 401))
      .mockResolvedValueOnce(response({ errors: { originalText: ['Invalid source.'] } }, 400))
      .mockRejectedValueOnce(new Error('Network unavailable'))
    fireEvent.click(screen.getByRole('button', { name: 'Save & process' }))
    expect(await screen.findByText(/session was not accepted/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Save & process' }))
    expect(await screen.findByText('Invalid source.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Save & process' }))
    expect(await screen.findByText('Network unavailable')).toBeTruthy()
    expect((screen.getByLabelText('Study note') as HTMLInputElement).value).toBe('Keep me')
    expect(screen.queryByText(/Source saved/)).toBeNull()
  })

  it('retries list errors and ignores an earlier account response on the Sources page', async () => {
    let resolveOld!: (value: ReturnType<typeof response>) => void
    let newAccountCalls = 0
    fetchMock.mockImplementation((url: string, options: { headers: { Authorization: string } }) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') return Promise.resolve(response(emptyProgress))
      if (url.startsWith('/api/v1/sources?') && options.headers.Authorization.includes('old-token')) {
        return new Promise((resolve) => { resolveOld = resolve })
      }
      if (url.startsWith('/api/v1/sources?')) {
        newAccountCalls++
        return newAccountCalls === 1
          ? Promise.reject(new Error('Offline'))
          : Promise.resolve(response(page([source('new', 'New account')])))
      }
      throw new Error(`Unexpected request: ${url}`)
    })
    render(<App />)
    authChange(session('old', 'old-token'))
    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    authChange(session('new', 'new-token'))
    // Account switch returns to Capture; open Sources for the new account
    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    expect(await screen.findByText('Offline')).toBeTruthy()
    await act(async () => resolveOld(response(page([source('old', 'Old account')]))))
    expect(screen.queryByText('Old account')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Retry loading' }))
    expect(await screen.findByText('New account')).toBeTruthy()
    expect(fetchMock).toHaveBeenLastCalledWith('/api/v1/sources?offset=0&limit=20', { cache: 'no-store', headers: { Authorization: 'Bearer ' + 'new-token' } })
  })

  it('shows a one-time AI consent modal only when unconsented and keeps consent accessible in Settings', async () => {
    let consented = false
    fetchMock.mockImplementation((url: string, options?: { method?: string }) => {
      if (url === '/api/v1/provider-consent' && options?.method === 'POST') {
        consented = true
        return Promise.resolve(response(grantedConsent))
      }
      if (url === '/api/v1/provider-consent') {
        return Promise.resolve(response(consented ? grantedConsent : ungrantedConsent))
      }
      if (url === '/api/v1/dashboard/progress') return Promise.resolve(response(emptyProgress))
      if (url === '/api/v1/review-preferences') {
        return Promise.resolve(response(defaultReviewPreferences))
      }
      return Promise.resolve(response(page([])))
    })
    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByRole('dialog')).toBeTruthy()
    expect(screen.getByText('External AI processing disclosure')).toBeTruthy()
    fireEvent.click(screen.getByRole('checkbox'))
    fireEvent.click(screen.getByRole('button', { name: 'Consent to external AI processing' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())

    fireEvent.click(screen.getByRole('button', { name: 'Settings' }))
    expect(await screen.findByRole('heading', { name: 'Appearance' })).toBeTruthy()
    expect(await screen.findByRole('heading', { name: 'Review session' })).toBeTruthy()
    expect(await screen.findByRole('heading', { name: 'Reminders' })).toBeTruthy()
    expect(await screen.findByRole('heading', { name: 'External AI & Privacy' })).toBeTruthy()
    expect(screen.getByRole('heading', { name: 'Account' })).toBeTruthy()
  })

  it('shows due review indicator on the workspace and opens review directly', async () => {
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: {
            ...emptyProgress.counts,
            activeRetrievalItems: 5,
            due: { due: 3, overdue: 1 },
          },
        }))
      }
      if (url === '/api/v1/review-sessions/daily') {
        return Promise.resolve(response({
          id: 'session-1',
          startedAt: '2026-12-01T10:00:00Z',
          completedAt: '2026-12-01T10:00:00Z',
          progress: { currentItemNumber: 0, completedItems: 0, totalItems: 0 },
          currentItem: null,
        }))
      }
      return Promise.resolve(response(page([])))
    })
    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByText('3 items ready for recall')).toBeTruthy()
    expect(screen.getByText('1 overdue')).toBeTruthy()
    expect(document.title).toBe('(3) Personal Learning & Retention Platform')
    fireEvent.click(screen.getByRole('button', { name: 'Start recall' }))
    expect(await screen.findByText('Recall review')).toBeTruthy()
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith('/api/v1/review-sessions/daily', expect.objectContaining({ method: 'POST' })))
  })

  it('renders a compact due-review banner without topic chips and launches recall review directly', async () => {
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: {
            ...emptyProgress.counts,
            activeRetrievalItems: 10,
            due: { due: 6, overdue: 1 },
          },
        }))
      }
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: 6,
          overdueCount: 1,
          newCount: 0,
          estimatedSessionLimit: 20,
          remainingBacklogCount: 0,
          topics: [
            { conceptId: 'concept-mitosis', conceptName: 'Mitosis', subject: 'Biology', topic: 'Cell Division', dueCount: 2, overdueCount: 1, newCount: 0, earliestDueAt: '2026-12-01T10:00:00Z', lowestRetrievability: 0.72 },
            { conceptId: 'concept-2', conceptName: 'Meiosis', subject: 'Biology', topic: 'Cell Division', dueCount: 1, overdueCount: 0, newCount: 0, earliestDueAt: '2026-12-01T10:00:00Z', lowestRetrievability: 0.75 },
          ],
        }))
      }
      if (url === '/api/v1/review-sessions/daily') {
        return Promise.resolve(response({
          id: 'session-compact',
          startedAt: '2026-12-01T10:00:00Z',
          completedAt: '2026-12-01T10:00:00Z',
          progress: { currentItemNumber: 0, completedItems: 0, totalItems: 0 },
          currentItem: null,
        }))
      }
      return Promise.resolve(response(page([])))
    })
    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByText('6 items ready for recall')).toBeTruthy()
    expect(screen.getByText('1 overdue')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Mitosis (2)' })).toBeNull()
    expect(screen.queryByRole('button', { name: /\+\d+ more/ })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Start recall' }))
    expect(await screen.findByText('Recall review')).toBeTruthy()
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(
      '/api/v1/review-sessions/daily',
      expect.objectContaining({ method: 'POST' }),
    ))
  })

  it('keeps consent modal dismissed on same-user token refresh, isolates direct account switches, and preserves capture drafts across views', async () => {
    let resolveUser2Progress!: (value: ReturnType<typeof response>) => void
    fetchMock.mockImplementation((url: string, options?: { headers?: { Authorization?: string } }) => {
      const authHeader = options?.headers?.Authorization ?? ''
      if (url === '/api/v1/provider-consent') {
        return Promise.resolve(response(authHeader.includes('user1') ? ungrantedConsent : grantedConsent))
      }
      if (url === '/api/v1/dashboard/progress') {
        if (authHeader.includes('user2')) {
          return new Promise((resolve) => { resolveUser2Progress = resolve })
        }
        return Promise.resolve(response({
          ...emptyProgress,
          counts: {
            ...emptyProgress.counts,
            activeRetrievalItems: 4,
            due: { due: 2, overdue: 0 },
          },
        }))
      }
      if (url === '/api/v1/review-preferences') {
        return Promise.resolve(response(defaultReviewPreferences))
      }
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'user1-token-a'))
    expect(await screen.findByRole('dialog')).toBeTruthy()
    expect(await screen.findByText('2 items ready for recall')).toBeTruthy()
    expect(document.title).toBe('(2) Personal Learning & Retention Platform')

    fireEvent.click(screen.getByRole('button', { name: 'Not now' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())

    // Same-user token refresh must not re-open dismissed consent modal
    authChange(session('user-1', 'user1-token-b'))
    expect(screen.queryByRole('dialog')).toBeNull()

    // Unsaved draft in Study notes survives switching to Settings and back, and URL resets cleanly to Capture
    fireEvent.change(screen.getByLabelText('Study note'), { target: { value: 'Unsaved multi-page draft' } })
    fireEvent.click(screen.getByRole('button', { name: 'Settings' }))
    expect(await screen.findByRole('heading', { name: 'Review session' })).toBeTruthy()
    expect(window.location.search).toBe('?view=settings')
    fireEvent.click(screen.getByRole('button', { name: 'Capture' }))
    expect(window.location.search).toBe('')
    expect((screen.getByLabelText('Study note') as HTMLInputElement).value).toBe('Unsaved multi-page draft')

    // Direct user-to-user switch immediately clears previous user's due count, title, and capture draft without resurrecting it on unmount
    authChange(session('user-2', 'user2-token'))
    expect(screen.queryByText('2 items ready for recall')).toBeNull()
    expect(document.title).toBe('Personal Learning & Retention Platform')
    expect((screen.getByLabelText('Study note') as HTMLInputElement).value).toBe('')
    expect(window.sessionStorage.getItem('learning-platform.capture-draft:user-1')).toBeNull()
    expect(window.sessionStorage.getItem('learning-platform.capture-draft-owner')).toBe('user-2')
    await act(async () => resolveUser2Progress(response(emptyProgress)))
    expect(screen.queryByText('2 items ready for recall')).toBeNull()

    // Typing a draft for user-2 debounces sessionStorage writes, flushes on visibilitychange, and clears completely on sign-out
    fireEvent.change(screen.getByLabelText('Study note'), { target: { value: 'User 2 private draft' } })
    expect(window.sessionStorage.getItem('learning-platform.capture-draft:user-2')).toBeNull()
    const originalVisibility = Object.getOwnPropertyDescriptor(document, 'visibilityState')
    try {
      Object.defineProperty(document, 'visibilityState', { configurable: true, value: 'hidden' })
      fireEvent(document, new Event('visibilitychange'))
    } finally {
      if (originalVisibility) {
        Object.defineProperty(document, 'visibilityState', originalVisibility)
      } else {
        delete (document as { visibilityState?: DocumentVisibilityState }).visibilityState
      }
    }
    expect(window.sessionStorage.getItem('learning-platform.capture-draft:user-2')).toContain('User 2 private draft')
    fireEvent.change(screen.getByLabelText('Study note'), { target: { value: 'User 2 pending draft' } })
    authChange(null)
    expect(window.sessionStorage.getItem('learning-platform.capture-draft:user-2')).toBeNull()
    expect(window.sessionStorage.getItem('learning-platform.capture-draft-owner')).toBeNull()
  })

  it('opens the Review tab directly when ?tab=review is present in the URL', async () => {
    window.history.replaceState({}, '', '/?tab=review')
    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByText('Recall review')).toBeTruthy()
  })

  it('opens the Sources view directly when ?view=sources or ?tab=sources is present in the URL and clears query when returning to Capture', async () => {
    window.history.replaceState({}, '', '/?view=sources')
    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByRole('heading', { name: 'Your sources' })).toBeTruthy()
    expect(screen.getByRole('link', { name: 'Skip to main content' }).getAttribute('href')).toBe('#main-content')

    fireEvent.click(screen.getByRole('button', { name: 'Capture' }))
    expect(window.location.search).toBe('')
  })

  it('renders mobile bottom navigation with five destinations and accessible due badge on small viewports', async () => {
    mockMobileViewport(true)
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: {
            ...emptyProgress.counts,
            activeRetrievalItems: 4,
            due: { due: 4, overdue: 1 },
          },
        }))
      }
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'access-1'))
    await screen.findByRole('heading', { name: 'Capture learning notes' })

    const nav = screen.getByRole('navigation', { name: 'Primary navigation' })
    const buttons = nav.querySelectorAll('button')
    expect(buttons).toHaveLength(5)
    expect(getComputedStyle(nav).paddingBottom).toBe('0px')
    expect(getComputedStyle(buttons[0]).borderRadius).toBe('0px')
    expect(screen.getByRole('button', { name: 'Capture' }).getAttribute('aria-current')).toBe('page')
    expect(screen.getByRole('button', { name: 'Sources' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Review, 4 due' })).toBeTruthy()
    expect(screen.getByText('4')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Progress' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Settings' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Sign out' })).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    expect(await screen.findByRole('heading', { name: 'Your sources' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Sources' }).getAttribute('aria-current')).toBe('page')
  })

  it('hides mobile bottom navigation while the software keyboard shrinks visualViewport', async () => {
    mockMobileViewport(true)
    const originalVisualViewport = Object.getOwnPropertyDescriptor(window, 'visualViewport')
    const originalInnerHeight = Object.getOwnPropertyDescriptor(window, 'innerHeight')
    const listeners = new Set<() => void>()
    const vv = {
      width: 390,
      height: 844,
      addEventListener: vi.fn((type: string, cb: () => void) => {
        if (type === 'resize') listeners.add(cb)
      }),
      removeEventListener: vi.fn((type: string, cb: () => void) => {
        if (type === 'resize') listeners.delete(cb)
      }),
    }
    Object.defineProperty(window, 'innerHeight', { configurable: true, value: 844 })
    Object.defineProperty(window, 'visualViewport', { configurable: true, value: vv })

    try {
      render(<App />)
      authChange(session('user-1', 'access-1'))
      await screen.findByRole('heading', { name: 'Capture learning notes' })
      expect(screen.getByRole('navigation', { name: 'Primary navigation' })).toBeTruthy()

      act(() => {
        vv.height = 500
        for (const listener of listeners) listener()
      })
      expect(screen.queryByRole('navigation', { name: 'Primary navigation' })).toBeNull()

      act(() => {
        vv.height = 844
        for (const listener of listeners) listener()
      })
      expect(screen.getByRole('navigation', { name: 'Primary navigation' })).toBeTruthy()
    } finally {
      if (originalVisualViewport) {
        Object.defineProperty(window, 'visualViewport', originalVisualViewport)
      } else {
        delete (window as { visualViewport?: unknown }).visualViewport
      }
      if (originalInnerHeight) {
        Object.defineProperty(window, 'innerHeight', originalInnerHeight)
      }
    }
  })

  it('toggles Light and Dark mode from Settings Appearance and persists preference', async () => {
    render(<App />)
    authChange(session('user-1', 'access-1'))
    await screen.findByRole('heading', { name: 'Capture learning notes' })

    fireEvent.click(screen.getByRole('button', { name: 'Settings' }))
    expect(await screen.findByRole('heading', { name: 'Appearance' })).toBeTruthy()

    const meta = document.querySelector('meta[name="theme-color"]')
    expect(meta?.getAttribute('content')).toBe(LIGHT_THEME_COLOR)

    fireEvent.click(screen.getByRole('button', { name: 'Dark mode' }))
    expect(meta?.getAttribute('content')).toBe(DARK_THEME_COLOR)
    expect(window.localStorage.getItem('learning-platform.theme-mode')).toBe('dark')

    fireEvent.click(screen.getByRole('button', { name: 'Light mode' }))
    expect(meta?.getAttribute('content')).toBe(LIGHT_THEME_COLOR)
    expect(window.localStorage.getItem('learning-platform.theme-mode')).toBe('light')
  })

  it('shows caught-up next recall banner with inline date and wires Practice new items and Practice now with includeEarlyNew', async () => {
    const nextDueAt = new Date(Date.now() + 24 * 3_600_000).toISOString()
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: {
            ...emptyProgress.counts,
            activeRetrievalItems: 2,
            due: { due: 0, overdue: 0 },
          },
        }))
      }
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: 0,
          overdueCount: 0,
          newCount: 0,
          estimatedSessionLimit: 0,
          remainingBacklogCount: 0,
          topics: [],
          upcomingNewCount: 2,
          cappedNewCount: 0,
          nextDueAt,
        }))
      }
      if (url === '/api/v1/review-sessions/daily') {
        return Promise.resolve(response({
          id: 'session-early',
          startedAt: '2026-12-11T10:00:00Z',
          completedAt: '2026-12-11T10:00:00Z',
          progress: { currentItemNumber: 0, completedItems: 0, totalItems: 0 },
          currentItem: null,
        }))
      }
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByText(/All caught up · next recall in .+\(.+\)/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Practice new items (2)' }))
    expect(await screen.findByText('Recall review')).toBeTruthy()
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(
      '/api/v1/review-sessions/daily',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ includeEarlyNew: true }),
      }),
    ))

    fetchMock.mockClear()
    fireEvent.click(screen.getByRole('button', { name: 'Capture' }))
    fireEvent.change(screen.getByLabelText('Study note'), { target: { value: 'Fresh capture notes' } })
    fetchMock.mockImplementationOnce(() => Promise.resolve(response({
      source: source('src-early', 'Fresh capture notes'),
      saved: true,
      extracted: true,
      itemsGenerated: 2,
      needsReviewCount: 0,
      aiUnavailable: false,
      consentRequired: false,
      processingError: null,
    }, 200)))
    fireEvent.click(screen.getByRole('button', { name: 'Save & process' }))
    const practiceNow = await screen.findByRole('button', { name: 'Practice early' })
    fireEvent.click(practiceNow)
    expect(await screen.findByText('Recall review')).toBeTruthy()
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(
      '/api/v1/review-sessions/daily',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ includeEarlyNew: true }),
      }),
    ))
  })

  it('deletes a recently captured source from Sources view and refreshes due summary', async () => {
    const captured = source('src-del-1', 'Temporary captured note')
    let dueCount = 2
    let deletedOnServer = false

    fetchMock.mockImplementation((url: string, init?: RequestInit) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/review-preferences') return Promise.resolve(response(defaultReviewPreferences))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: {
            ...emptyProgress.counts,
            due: { due: dueCount, overdue: 0 },
          },
        }))
      }
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: dueCount,
          overdueCount: 0,
          newCount: dueCount,
          estimatedSessionLimit: dueCount,
          remainingBacklogCount: 0,
          topics: [],
          upcomingNewCount: 0,
          cappedNewCount: 0,
          nextDueAt: null,
        }))
      }
      if (url === '/api/v1/sources/capture-and-process' && init?.method === 'POST') {
        return Promise.resolve(response({
          source: captured,
          saved: true,
          extracted: true,
          itemsGenerated: 2,
          needsReviewCount: 0,
          aiUnavailable: false,
          consentRequired: false,
          processingError: null,
        }, 200))
      }
      if (url === '/api/v1/sources/src-del-1' && init?.method === 'DELETE') {
        deletedOnServer = true
        dueCount = 0
        return Promise.resolve({ ok: true, status: 204, json: async () => null })
      }
      if (url.startsWith('/api/v1/sources?')) {
        return Promise.resolve(response(page(deletedOnServer ? [] : [captured])))
      }
      return Promise.resolve(response(page([])))
    })

    await signedIn()

    fireEvent.change(screen.getByLabelText('Study note'), { target: { value: 'Temporary captured note' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save & process' }))
    expect(await screen.findByRole('button', { name: 'Practice early' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: /Review \(2\)/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    expect(await screen.findByText('Temporary captured note')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'More actions for Temporary captured note' }))
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Delete source' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Delete source' }))

    expect(await screen.findByText('No sources yet.')).toBeTruthy()
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(
      '/api/v1/sources/src-del-1',
      expect.objectContaining({ method: 'DELETE' }),
    ))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Review' })).toBeTruthy())
    expect(screen.queryByRole('button', { name: /Review \(2\)/ })).toBeNull()
  })

  it('passes dueSummary context to ReviewFlow for immediate differentiated empty-state feedback and clickable exits', async () => {
    await signedIn()

    fireEvent.click(screen.getByRole('button', { name: 'Review' }))

    const noItemsStatus = await screen.findByRole('status')
    expect(noItemsStatus.textContent).toContain('No active retrieval items yet.')
    expect(screen.getByRole('button', { name: 'Go to Capture' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Open Sources' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Open Sources' }))
    expect(await screen.findByRole('heading', { name: 'Your sources' })).toBeTruthy()

    cleanup()
    const nextDueAt = new Date(Date.now() + 24 * 3_600_000).toISOString()
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: {
            ...emptyProgress.counts,
            activeRetrievalItems: 3,
            due: { due: 0, overdue: 0 },
          },
        }))
      }
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: 0,
          overdueCount: 0,
          newCount: 0,
          estimatedSessionLimit: 0,
          remainingBacklogCount: 0,
          topics: [],
          upcomingNewCount: 2,
          cappedNewCount: 0,
          nextDueAt,
        }))
      }
      if (url === '/api/v1/review-sessions/daily') {
        return Promise.resolve(response(null, 204))
      }
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByText(/All caught up · next recall in/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Review' }))

    const caughtUpStatus = await screen.findByRole('status')
    expect(caughtUpStatus.textContent).toContain('No items are due for recall right now.')
    expect(caughtUpStatus.textContent).toMatch(/All caught up · next recall in/)
    expect(screen.getByRole('button', { name: 'Practice new items (2)' })).toBeTruthy()
  })

  it('auto-starts review when due items exist and preserves an in-progress review answer across tab switches', async () => {
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: {
            ...emptyProgress.counts,
            activeRetrievalItems: 2,
            due: { due: 1, overdue: 0 },
          },
        }))
      }
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: 1,
          overdueCount: 0,
          newCount: 0,
          estimatedSessionLimit: 20,
          remainingBacklogCount: 0,
          topics: [],
          upcomingNewCount: 0,
          cappedNewCount: 0,
          nextDueAt: null,
        }))
      }
      if (url === '/api/v1/review-sessions/daily') {
        return Promise.resolve(response({
          id: 'session-preserve',
          startedAt: '2026-12-11T10:00:00Z',
          completedAt: null,
          progress: { currentItemNumber: 1, completedItems: 0, totalItems: 1 },
          currentItem: {
            sessionItemId: 'item-preserve-1',
            retrievalItemId: 'retrieval-preserve-1',
            prompt: 'Explain spaced repetition.',
            exerciseType: 'Explanation',
            isNew: false,
            position: 0,
            answer: null,
            followUpAnswer: null,
            evaluation: null,
          },
        }))
      }
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByRole('button', { name: 'Review (1)' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Review (1)' }))
    expect(await screen.findByText('Explain spaced repetition.')).toBeTruthy()
    fireEvent.change(screen.getByLabelText('Your answer'), {
      target: { value: 'Spaced repetition schedules recall as memory fades.' },
    })

    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    expect(await screen.findByRole('heading', { name: 'Your sources' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Review (1), active session' }))
    expect((screen.getByLabelText('Your answer') as HTMLInputElement).value).toBe(
      'Spaced repetition schedules recall as memory fades.',
    )
  })

  it('preserves user-scoped review drafts across same-user reload and clears them on sign-out or account switch', async () => {
    window.sessionStorage.clear()
    const makeSessionResponse = (sessionItemId: string) => response({
      id: 'session-reload',
      startedAt: '2026-12-11T10:00:00Z',
      completedAt: null,
      progress: { currentItemNumber: 1, completedItems: 0, totalItems: 1 },
      currentItem: {
        sessionItemId,
        retrievalItemId: 'retrieval-reload-1',
        prompt: 'What is FSRS stability?',
        exerciseType: 'Recall',
        isNew: false,
        position: 0,
        answer: null,
        followUpAnswer: null,
        evaluation: null,
      },
    })

    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: { ...emptyProgress.counts, activeRetrievalItems: 1, due: { due: 1, overdue: 0 } },
        }))
      }
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: 1,
          overdueCount: 0,
          newCount: 0,
          estimatedSessionLimit: 20,
          remainingBacklogCount: 0,
          topics: [],
          upcomingNewCount: 0,
          cappedNewCount: 0,
          nextDueAt: null,
        }))
      }
      if (url === '/api/v1/review-sessions/daily') {
        return Promise.resolve(makeSessionResponse('item-reload-1'))
      }
      return Promise.resolve(response(page([])))
    })

    // First mount: user-1 types an unsaved draft
    const first = render(<App />)
    authChange(session('user-1', 'access-1'))
    fireEvent.click(await screen.findByRole('button', { name: 'Review (1)' }))
    expect(await screen.findByText('What is FSRS stability?')).toBeTruthy()
    fireEvent.change(screen.getByLabelText('Your answer'), {
      target: { value: 'Interval in days for retrievability to drop to 90%.' },
    })

    // Simulate page reload for the SAME user (activeUserIdRef starts null)
    first.unmount()
    const reloaded = render(<App />)
    authChange(session('user-1', 'access-1-reloaded'))
    fireEvent.click(await screen.findByRole('button', { name: 'Review (1)' }))
    expect(await screen.findByText('What is FSRS stability?')).toBeTruthy()
    expect((screen.getByLabelText('Your answer') as HTMLInputElement).value).toBe(
      'Interval in days for retrievability to drop to 90%.',
    )

    // Simulate reload where a DIFFERENT user signs in without explicit sign-out
    reloaded.unmount()
    render(<App />)
    authChange(session('user-2', 'access-2'))
    fireEvent.click(await screen.findByRole('button', { name: 'Review (1)' }))
    expect(await screen.findByText('What is FSRS stability?')).toBeTruthy()
    expect((screen.getByLabelText('Your answer') as HTMLInputElement).value).toBe('')
    window.sessionStorage.clear()
  })

  it('preserves an active early-practice session across tab switches even when dueCount is 0', async () => {
    window.sessionStorage.clear()
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: { ...emptyProgress.counts, activeRetrievalItems: 2, due: { due: 0, overdue: 0 } },
        }))
      }
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: 0,
          overdueCount: 0,
          newCount: 0,
          estimatedSessionLimit: 0,
          remainingBacklogCount: 0,
          topics: [],
          upcomingNewCount: 2,
          cappedNewCount: 0,
          nextDueAt: new Date(Date.now() + 24 * 3_600_000).toISOString(),
        }))
      }
      if (url === '/api/v1/review-sessions/daily') {
        return Promise.resolve(response({
          id: 'session-early-active',
          startedAt: '2026-12-11T10:00:00Z',
          completedAt: null,
          progress: { currentItemNumber: 1, completedItems: 0, totalItems: 1 },
          currentItem: {
            sessionItemId: 'early-item-1',
            retrievalItemId: 'retrieval-early-1',
            prompt: 'Define active recall.',
            exerciseType: 'Recall',
            isNew: true,
            position: 0,
            answer: null,
            followUpAnswer: null,
            evaluation: null,
          },
        }))
      }
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'access-1'))
    fireEvent.click(await screen.findByRole('button', { name: 'Practice new items (2)' }))
    expect(await screen.findByText('Define active recall.')).toBeTruthy()
    expect(screen.getByText('Early practice')).toBeTruthy()
    fireEvent.change(screen.getByLabelText('Your answer'), { target: { value: 'Testing memory directly.' } })

    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    expect(await screen.findByRole('heading', { name: 'Your sources' })).toBeTruthy()

    // Returning via Review tab preserves the active early-practice session instead of dropping to caught-up
    fireEvent.click(screen.getByRole('button', { name: 'Review, active session' }))
    expect(screen.getByText('Define active recall.')).toBeTruthy()
    expect(screen.getByText('Early practice')).toBeTruthy()
    expect((screen.getByLabelText('Your answer') as HTMLInputElement).value).toBe('Testing memory directly.')
    window.sessionStorage.clear()
  })

  it('enforces one h1 per view, Settings section landmark, passive overdue badge, and view-switch focus/announcement', async () => {
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: { ...emptyProgress.counts, activeRetrievalItems: 4, due: { due: 2, overdue: 1 } },
        }))
      }
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: 2,
          overdueCount: 1,
          newCount: 0,
          estimatedSessionLimit: 20,
          remainingBacklogCount: 0,
          topics: [{ conceptId: 'c-1', conceptName: 'Cells', subject: 'Bio', topic: 'Cells', dueCount: 2, overdueCount: 1, newCount: 0, earliestDueAt: '2026-12-01T00:00:00Z', lowestRetrievability: 0.5 }],
        }))
      }
      if (url === '/api/v1/review-preferences') return Promise.resolve(response(defaultReviewPreferences))
      if (url === '/api/v1/review-sessions/daily') {
        return Promise.resolve(response({
          id: 's-empty',
          startedAt: '2026-12-01T10:00:00Z',
          completedAt: '2026-12-01T10:00:00Z',
          progress: { currentItemNumber: 0, completedItems: 0, totalItems: 0 },
          currentItem: null,
        }))
      }
      return Promise.resolve(response(page([])))
    })

    await signedIn()
    expect(screen.getByText('Learning Workspace').tagName).toBe('SPAN')
    expect(screen.getByRole('heading', { level: 1, name: 'Capture learning notes' })).toBeTruthy()
    // Passive overdue status is not rendered as a clickable button/chip
    const overdueBadge = await screen.findByText('1 overdue')
    expect(overdueBadge.closest('button')).toBeNull()
    expect(screen.getByRole('button', { name: 'Start recall' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Cells (2)' })).toBeNull()

    const main = screen.getByRole('main')
    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Your sources' })).toBeTruthy()
    expect(document.activeElement).toBe(main)
    expect(screen.getByText('Sources view')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Progress' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Learning progress' })).toBeTruthy()
    expect(document.activeElement).toBe(main)

    fireEvent.click(screen.getByRole('button', { name: 'Settings' }))
    expect(await screen.findByRole('region', { name: 'Settings' })).toBeTruthy()
    expect(screen.getByRole('heading', { level: 1, name: 'Settings' })).toBeTruthy()
    expect(document.activeElement).toBe(main)

    fireEvent.click(screen.getByRole('button', { name: 'Review (2)' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Recall review' })).toBeTruthy()
  })

  it('prompts for confirmation before signing out when unsaved capture or review drafts exist', async () => {
    mocks.signOut.mockResolvedValue({ error: null })
    await signedIn()
    fireEvent.change(screen.getByLabelText('Study note'), { target: { value: 'Unsaved note draft' } })
    fireEvent.click(screen.getByRole('button', { name: 'Settings' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))
    expect(await screen.findByRole('dialog', { name: 'Sign out with unsaved drafts?' })).toBeTruthy()
    expect(screen.getByText(/unsaved capture notes/i)).toBeTruthy()
    expect(mocks.signOut).not.toHaveBeenCalled()

    // Cancelling keeps user signed in
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Sign out with unsaved drafts?' })).toBeNull())
    expect(mocks.signOut).not.toHaveBeenCalled()

    // Confirming proceeds with sign out
    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Sign out and clear drafts' }))
    await waitFor(() => expect(mocks.signOut).toHaveBeenCalledTimes(1))
  })

  it('shows non-blocking retry banners when due-summary or consent fetches fail and recovers on Retry', async () => {
    let consentFails = true
    let dueFails = true
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') {
        return consentFails ? Promise.resolve(response({}, 500)) : Promise.resolve(response(grantedConsent))
      }
      if (url === '/api/v1/dashboard/progress') {
        return dueFails
          ? Promise.resolve(response({}, 500))
          : Promise.resolve(response({
            ...emptyProgress,
            counts: { ...emptyProgress.counts, activeRetrievalItems: 3, due: { due: 2, overdue: 0 } },
          }))
      }
      if (url === '/api/v1/review-sessions/due') {
        return dueFails
          ? Promise.resolve(response({}, 500))
          : Promise.resolve(response({
            totalDueCount: 2,
            overdueCount: 0,
            newCount: 0,
            estimatedSessionLimit: 20,
            remainingBacklogCount: 0,
            topics: [],
          }))
      }
      return Promise.resolve(response(page([])))
    })

    await signedIn()
    expect(await screen.findByText("Couldn't check due recalls.")).toBeTruthy()
    expect(await screen.findByText("Couldn't check AI privacy settings.")).toBeTruthy()

    dueFails = false
    consentFails = false
    const retryButtons = screen.getAllByRole('button', { name: 'Retry' })
    fireEvent.click(retryButtons[0])
    fireEvent.click(retryButtons[1])
    expect(await screen.findByText('2 items ready for recall')).toBeTruthy()
    await waitFor(() => expect(screen.queryByText("Couldn't check AI privacy settings.")).toBeNull())
  })

  it('refreshes due summary badge when retrieval items are generated or deactivated in Sources -> KnowledgeReview', async () => {
    let dueCount = 0
    const listedSource = { ...source('src-1', 'Mitochondria produce ATP.'), subject: 'Biology', topic: 'Cells', processingStatus: 'Completed', conceptCount: 1, needsReviewCount: 0 }
    fetchMock.mockImplementation((url: string, init?: RequestInit) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: { ...emptyProgress.counts, activeRetrievalItems: dueCount, due: { due: dueCount, overdue: 0 } },
        }))
      }
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: dueCount,
          overdueCount: 0,
          newCount: dueCount,
          estimatedSessionLimit: 20,
          remainingBacklogCount: 0,
          topics: [],
        }))
      }
      if (url.startsWith('/api/v1/sources?')) return Promise.resolve(response(page([listedSource])))
      if (url === '/api/v1/sources/src-1/knowledge') {
        return Promise.resolve(response({
          sourceId: 'src-1',
          concepts: [{
            id: 'c-1',
            name: 'ATP',
            definition: 'Energy currency.',
            explanation: null,
            applicationEvidence: null,
            evidence: 'Mitochondria produce ATP.',
            confidence: 0.95,
            reviewStatus: 'Accepted',
            reviewFlags: [],
            reviewNote: null,
          }],
          relationships: [],
        }))
      }
      if (url === '/api/v1/sources/src-1/retrieval-items' && (!init?.method || init.method === 'GET')) {
        return Promise.resolve(response([]))
      }
      if (url === '/api/v1/sources/src-1/retrieval-items' && init?.method === 'POST') {
        dueCount = 2
        return Promise.resolve(response([{
          id: 'ri-1',
          prompt: 'What produces ATP?',
          exerciseType: 'Recall',
          referenceAnswer: 'Mitochondria',
          evaluationRubric: 'Mentions mitochondria',
          isActive: true,
          concepts: [],
          relationship: null,
          schedule: { state: 'New', due: '2026-12-21T00:00:00Z', lastReview: null, stability: null, difficulty: null, retrievability: null },
        }]))
      }
      return Promise.resolve(response(page([])))
    })

    await signedIn()
    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    fireEvent.click(await screen.findByText('Cells'))
    expect(await screen.findByRole('heading', { level: 1, name: 'Knowledge review' })).toBeTruthy()
    expect(await screen.findByText('No retrieval items have been generated for this source yet.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Generate retrieval items' }))
    expect(await screen.findByText('Retrieval items generated.')).toBeTruthy()
    expect(await screen.findByRole('button', { name: 'Review (2)' })).toBeTruthy()
  })

  it('restores KnowledgeReview on initial load when ?view=sources&sourceId= is in the URL', async () => {
    const deepSource = { ...source('deep-1', 'Deep linked notes'), subject: 'History', topic: 'Renaissance' }
    window.history.replaceState({}, '', '/?view=sources&sourceId=deep-1')
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') return Promise.resolve(response(emptyProgress))
      if (url.startsWith('/api/v1/sources?')) return Promise.resolve(response(page([deepSource])))
      if (url === '/api/v1/sources/deep-1/knowledge') {
        return Promise.resolve(response({ sourceId: 'deep-1', concepts: [], relationships: [] }))
      }
      if (url === '/api/v1/sources/deep-1/retrieval-items') return Promise.resolve(response([]))
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByRole('heading', { level: 1, name: 'Knowledge review' })).toBeTruthy()
    expect(screen.getByRole('heading', { name: 'Original note' })).toBeTruthy()
    expect(screen.getAllByText('Deep linked notes').length).toBeGreaterThanOrEqual(1)
  })

  it('preserves a completed session summary when switching away and returning via Review tab', async () => {
    let dailyCalls = 0
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: { ...emptyProgress.counts, activeRetrievalItems: 1, due: { due: 1, overdue: 0 } },
        }))
      }
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: dailyCalls === 0 ? 1 : 0,
          overdueCount: 0,
          newCount: 0,
          estimatedSessionLimit: 20,
          remainingBacklogCount: 0,
          topics: [],
        }))
      }
      if (url === '/api/v1/review-sessions/daily') {
        dailyCalls += 1
        return Promise.resolve(response({
          id: 'session-complete-1',
          startedAt: '2026-12-11T10:00:00Z',
          completedAt: '2026-12-11T10:05:00Z',
          progress: { currentItemNumber: null, completedItems: 1, totalItems: 1 },
          currentItem: null,
          remainingDueCount: 0,
        }))
      }
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'access-1'))
    fireEvent.click(await screen.findByRole('button', { name: 'Review (1)' }))
    expect(await screen.findByRole('heading', { name: 'Session complete' })).toBeTruthy()
    expect(dailyCalls).toBe(1)

    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Your sources' })).toBeTruthy()

    // Returning via Review tab keeps the completed summary without remounting or refetching
    fireEvent.click(screen.getByRole('button', { name: /^Review/ }))
    expect(screen.getByRole('heading', { name: 'Session complete' })).toBeTruthy()
    expect(dailyCalls).toBe(1)
  })

  it('opens the keyboard shortcuts & FSRS guide on ? outside text inputs and ignores ? while typing', async () => {
    await signedIn()
    const notesInput = screen.getByLabelText('Study note')
    fireEvent.keyDown(notesInput, { key: '?' })
    expect(screen.queryByRole('dialog', { name: 'Keyboard shortcuts & FSRS guide' })).toBeNull()

    fireEvent.keyDown(document.body, { key: '?' })
    expect(await screen.findByRole('dialog', { name: 'Keyboard shortcuts & FSRS guide' })).toBeTruthy()
    expect(screen.getByText(/24-hour first recall/)).toBeTruthy()
    expect(screen.getByText(/Ctrl \/ Cmd \+ Enter/)).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Keyboard shortcuts & FSRS guide' })).toBeNull())

    // Also accessible via the header help icon button
    fireEvent.click(screen.getByRole('button', { name: 'Keyboard shortcuts and FSRS guide' }))
    expect(await screen.findByRole('dialog', { name: 'Keyboard shortcuts & FSRS guide' })).toBeTruthy()
  })

  it('ignores ? shortcut while another modal dialog is open', async () => {
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(ungrantedConsent))
      if (url === '/api/v1/dashboard/progress') return Promise.resolve(response(emptyProgress))
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByRole('dialog', { name: 'External AI processing disclosure' })).toBeTruthy()
    fireEvent.keyDown(document.body, { key: '?' })
    expect(screen.queryByRole('dialog', { name: 'Keyboard shortcuts & FSRS guide' })).toBeNull()
  })

  it('resolves ?sourceId= across 3 pages without cancelling, handles not-found, preserves target on initial error, and handles popstate', async () => {
    const page1 = Array.from({ length: 20 }, (_, idx) => source(`p1-${idx}`, `Page 1 note ${idx}`))
    const page2 = Array.from({ length: 20 }, (_, idx) => source(`p2-${idx}`, `Page 2 note ${idx}`))
    const page3Target = { ...source('p3-target', 'Third page deep link'), subject: 'Physics', topic: 'Optics' }
    const page3 = [page3Target]

    // 1. Deep-link target on page 3 (2nd extra page)
    window.history.replaceState({}, '', '/?view=sources&sourceId=p3-target')
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') return Promise.resolve(response(emptyProgress))
      if (url.startsWith('/api/v1/sources?offset=0&')) return Promise.resolve(response({ items: page1, totalCount: 41, offset: 0, limit: 20 }))
      if (url.startsWith('/api/v1/sources?offset=20&')) return Promise.resolve(response({ items: page2, totalCount: 41, offset: 20, limit: 20 }))
      if (url.startsWith('/api/v1/sources?offset=40&')) return Promise.resolve(response({ items: page3, totalCount: 41, offset: 40, limit: 20 }))
      if (url === '/api/v1/sources/p3-target/knowledge') return Promise.resolve(response({ sourceId: 'p3-target', concepts: [], relationships: [] }))
      if (url === '/api/v1/sources/p3-target/retrieval-items') return Promise.resolve(response([]))
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByRole('heading', { level: 1, name: 'Knowledge review' })).toBeTruthy()
    expect(screen.getByRole('heading', { name: 'Original note' })).toBeTruthy()
    expect(screen.getAllByText('Third page deep link').length).toBeGreaterThanOrEqual(1)

    // 2. Popstate back to ?view=sources&sourceId=p3-target restores KnowledgeReview
    fireEvent.click(screen.getByRole('button', { name: 'Back to Sources' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Your sources' })).toBeTruthy()
    act(() => {
      window.history.replaceState({}, '', '/?view=sources&sourceId=p3-target')
      window.dispatchEvent(new PopStateEvent('popstate'))
    })
    expect(await screen.findByRole('heading', { level: 1, name: 'Knowledge review' })).toBeTruthy()

    // 3. Initial fetch error preserves deep-link target across Retry
    cleanup()
    let failInitial = true
    const retryTarget = { ...source('retry-src', 'Recovered after retry'), subject: 'Math', topic: 'Topology' }
    window.history.replaceState({}, '', '/?view=sources&sourceId=retry-src')
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') return Promise.resolve(response(emptyProgress))
      if (url.startsWith('/api/v1/sources?offset=0&')) {
        return failInitial ? Promise.resolve(response({}, 500)) : Promise.resolve(response(page([retryTarget])))
      }
      if (url === '/api/v1/sources/retry-src/knowledge') return Promise.resolve(response({ sourceId: 'retry-src', concepts: [], relationships: [] }))
      if (url === '/api/v1/sources/retry-src/retrieval-items') return Promise.resolve(response([]))
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByRole('button', { name: 'Retry loading' })).toBeTruthy()
    expect(screen.queryByText(/linked source could not be found/i)).toBeNull()
    failInitial = false
    fireEvent.click(screen.getByRole('button', { name: 'Retry loading' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Knowledge review' })).toBeTruthy()
    expect(screen.getAllByText('Recovered after retry').length).toBeGreaterThanOrEqual(1)

    // 4. Not-found target displays warning notice
    cleanup()
    window.history.replaceState({}, '', '/?view=sources&sourceId=missing-id')
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') return Promise.resolve(response(emptyProgress))
      if (url.startsWith('/api/v1/sources?')) return Promise.resolve(response(page([])))
      return Promise.resolve(response(page([])))
    })
    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByText('The linked source could not be found.')).toBeTruthy()
  })

  it('clears a completed session summary when knowledge mutations make new items due so Review (N) starts fresh', async () => {
    let dueCount = 1
    let dailyCalls = 0
    const listedSource = { ...source('src-regen', 'Synapses transmit signals.'), subject: 'Bio', topic: 'Neurons', processingStatus: 'Completed', conceptCount: 1, needsReviewCount: 0 }
    fetchMock.mockImplementation((url: string, init?: RequestInit) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') {
        return Promise.resolve(response({
          ...emptyProgress,
          counts: { ...emptyProgress.counts, activeRetrievalItems: dueCount, due: { due: dueCount, overdue: 0 } },
        }))
      }
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: dueCount,
          overdueCount: 0,
          newCount: 0,
          estimatedSessionLimit: 20,
          remainingBacklogCount: 0,
          topics: [],
        }))
      }
      if (url === '/api/v1/review-sessions/daily') {
        dailyCalls += 1
        if (dailyCalls === 1) {
          dueCount = 0
          return Promise.resolve(response({
            id: 'session-done',
            startedAt: '2026-12-11T10:00:00Z',
            completedAt: '2026-12-11T10:05:00Z',
            progress: { currentItemNumber: null, completedItems: 1, totalItems: 1 },
            currentItem: null,
            remainingDueCount: 0,
          }))
        }
        return Promise.resolve(response({
          id: 'session-fresh',
          startedAt: '2026-12-11T11:00:00Z',
          completedAt: null,
          progress: { currentItemNumber: 1, completedItems: 0, totalItems: 2 },
          currentItem: {
            sessionItemId: 'fresh-1',
            retrievalItemId: 'ret-1',
            prompt: 'How do synapses transmit signals?',
            exerciseType: 'Recall',
            isNew: false,
            position: 0,
            answer: null,
            followUpAnswer: null,
            evaluation: null,
          },
        }))
      }
      if (url.startsWith('/api/v1/sources?')) return Promise.resolve(response(page([listedSource])))
      if (url === '/api/v1/sources/src-regen/knowledge') {
        return Promise.resolve(response({
          sourceId: 'src-regen',
          concepts: [{
            id: 'c-1',
            name: 'Synapse',
            definition: 'Junction between neurons.',
            explanation: null,
            applicationEvidence: null,
            evidence: 'Synapses transmit signals.',
            confidence: 0.95,
            reviewStatus: 'Accepted',
            reviewFlags: [],
            reviewNote: null,
          }],
          relationships: [],
        }))
      }
      if (url === '/api/v1/sources/src-regen/retrieval-items' && (!init?.method || init.method === 'GET')) {
        return Promise.resolve(response([]))
      }
      if (url === '/api/v1/sources/src-regen/retrieval-items' && init?.method === 'POST') {
        dueCount = 2
        return Promise.resolve(response([]))
      }
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'access-1'))
    fireEvent.click(await screen.findByRole('button', { name: 'Review (1)' }))
    expect(await screen.findByRole('heading', { name: 'Session complete' })).toBeTruthy()
    expect(dailyCalls).toBe(1)

    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    fireEvent.click(await screen.findByText('Neurons'))
    expect(await screen.findByText('No retrieval items have been generated for this source yet.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Generate retrieval items' }))
    expect(await screen.findByRole('button', { name: 'Review (2)' })).toBeTruthy()

    // Clicking Review (2) starts a fresh session rather than showing stale "Session complete"
    fireEvent.click(screen.getByRole('button', { name: 'Review (2)' }))
    expect(await screen.findByText('How do synapses transmit signals?')).toBeTruthy()
    expect(dailyCalls).toBe(2)
  })

  it('prompts for confirmation before signing out when an unsaved review draft exists', async () => {
    mocks.signOut.mockResolvedValue({ error: null })
    window.sessionStorage.setItem('learning-platform.review-draft:user-1:item-1:initial', 'Draft answer in progress')
    await signedIn()
    fireEvent.click(screen.getByRole('button', { name: 'Settings' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))
    expect(await screen.findByRole('dialog', { name: 'Sign out with unsaved drafts?' })).toBeTruthy()
    expect(screen.getByText(/unsaved review answer/i)).toBeTruthy()
    expect(mocks.signOut).not.toHaveBeenCalled()

    fireEvent.click(screen.getByRole('button', { name: 'Sign out and clear drafts' }))
    await waitFor(() => expect(mocks.signOut).toHaveBeenCalledTimes(1))
  })

  it('wires ProgressDashboard missed-concept review (without earlyNew), flagged Sources, and empty-state Capture', async () => {
    const richProgress = {
      counts: {
        sources: 2,
        concepts: { total: 4, accepted: 2, needsReview: 2 },
        activeRetrievalItems: 3,
        due: { due: 1, overdue: 0 },
      },
      weeklyAccuracy: [
        { weekStart: '2026-11-16', reviewedCount: 2, evaluatedCount: 2, correctCount: 1, accuracy: 0.5 },
      ],
      missedConcepts: [{ conceptId: 'c-mitosis', name: 'Mitosis', againCount: 2 }],
    }
    const conceptSession = {
      id: 'session-concept',
      startedAt: '2026-12-21T10:00:00Z',
      completedAt: null,
      progress: { currentItemNumber: 1, completedItems: 0, totalItems: 1 },
      currentItem: {
        sessionItemId: 'si-1',
        retrievalItemId: 'ri-1',
        prompt: 'What happens during metaphase?',
        exerciseType: 'Recall',
        isNew: false,
        position: 0,
        answer: null,
        followUpAnswer: null,
        evaluation: null,
      },
    }

    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') return Promise.resolve(response(richProgress))
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: 1,
          overdueCount: 0,
          newCount: 0,
          estimatedSessionLimit: 20,
          remainingBacklogCount: 0,
          topics: [],
        }))
      }
      if (url.startsWith('/api/v1/review-sessions/daily')) {
        return Promise.resolve(response(conceptSession))
      }
      if (url.startsWith('/api/v1/sources?')) {
        return Promise.resolve(response(page([
          { ...source('src-flagged', 'Flagged note.'), processingStatus: 'Completed', conceptCount: 2, needsReviewCount: 2 },
        ])))
      }
      return Promise.resolve(response(page([])))
    })

    render(<App />)
    authChange(session('user-1', 'access-1'))

    fireEvent.click(await screen.findByRole('button', { name: 'Progress' }))
    fireEvent.click(await screen.findByRole('button', { name: /Mitosis/ }))

    expect(await screen.findByText('What happens during metaphase?')).toBeTruthy()
    expect(screen.getByText('Topic: Mitosis')).toBeTruthy()
    expect(screen.queryByText('Early practice')).toBeNull()
    const dailyCall = fetchMock.mock.calls.find(([url]) => String(url) === '/api/v1/review-sessions/daily')
    expect(dailyCall?.[1]?.method).toBe('POST')
    expect(JSON.parse(String(dailyCall?.[1]?.body))).toEqual({ conceptId: 'c-mitosis' })

    fireEvent.click(screen.getByRole('button', { name: 'Progress' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Review 2 flagged' }))
    expect(await screen.findByText('Flagged note.')).toBeTruthy()
    expect(
      fetchMock.mock.calls.some(([url]) => String(url).includes('/api/v1/sources?') && String(url).includes('status=needs-review')),
    ).toBe(true)

    // Empty-state Capture notes CTA
    cleanup()
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/provider-consent') return Promise.resolve(response(grantedConsent))
      if (url === '/api/v1/dashboard/progress') return Promise.resolve(response(emptyProgress))
      if (url === '/api/v1/review-sessions/due') {
        return Promise.resolve(response({
          totalDueCount: 0,
          overdueCount: 0,
          newCount: 0,
          estimatedSessionLimit: 20,
          remainingBacklogCount: 0,
          topics: [],
        }))
      }
      return Promise.resolve(response(page([])))
    })
    render(<App />)
    authChange(session('user-1', 'access-1'))
    fireEvent.click(await screen.findByRole('button', { name: 'Progress' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Capture notes' }))
    expect(await screen.findByLabelText('Study note')).toBeTruthy()
  })

  it('resolves all lazy-loaded workspace views and Settings panels inside Suspense boundaries', async () => {
    await signedIn()

    fireEvent.click(screen.getByRole('button', { name: 'Sources' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Your sources' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Review' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Recall review' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Progress' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Learning progress' })).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Settings' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeTruthy()
    expect(await screen.findByRole('heading', { level: 2, name: 'Appearance' })).toBeTruthy()
    expect(await screen.findByRole('heading', { level: 2, name: 'Review session' })).toBeTruthy()
    expect(await screen.findByRole('heading', { level: 2, name: 'External AI & Privacy' })).toBeTruthy()
  })
})



