// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Session } from '@supabase/supabase-js'
import App from './App'

const mocks = vi.hoisted(() => ({
  callback: undefined as ((event: string, session: Session | null) => void) | undefined,
  signInWithPassword: vi.fn(),
  signUp: vi.fn(),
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
    signOut: mocks.signOut,
  },
}))

const session = (id: string, token: string) => ({ user: { id }, access_token: token }) as Session
const source = (id: string, originalText: string) => ({
  id, originalText, subject: null, topic: null, source: null, tags: null, createdAt: '2026-01-01T00:00:00Z',
})
const page = (items: ReturnType<typeof source>[], totalCount = items.length) =>
  ({ items, totalCount, offset: 0, limit: 20 })
const response = (data: unknown, status = 200) =>
  ({ ok: status >= 200 && status < 300, status, json: async () => data })
const fetchMock = vi.fn()

function authChange(next: Session | null) {
  act(() => mocks.callback?.('SIGNED_IN', next))
}

async function signedIn() {
  render(<App />)
  authChange(session('user-1', 'access-1'))
  await screen.findByText('No sources yet.')
}

beforeEach(() => {
  vi.clearAllMocks()
  vi.stubGlobal('fetch', fetchMock)
  fetchMock.mockResolvedValue(response(page([])))
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

describe('authenticated source capture', () => {
  it('shows loading and unauthenticated states and supports sign in and sign up', async () => {
    mocks.signInWithPassword.mockResolvedValue({ data: {}, error: null })
    mocks.signUp.mockResolvedValue({ data: { session: null }, error: null })
    render(<App />)
    expect(screen.getByText('Loading session…')).toBeTruthy()
    authChange(null)
    expect(fetchMock).not.toHaveBeenCalled()
    fireEvent.change(screen.getByLabelText(/Email/), { target: { value: 'learner@example.test' } })
    fireEvent.change(screen.getByLabelText(/Password/), { target: { value: 'password-for-test' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    await waitFor(() => expect(mocks.signInWithPassword).toHaveBeenCalledWith({ email: 'learner@example.test', password: 'password-for-test' }))
    fireEvent.click(screen.getByRole('button', { name: 'Sign up' }))
    expect(await screen.findByText(/Check your email/)).toBeTruthy()
    expect(mocks.signUp).toHaveBeenCalledWith({ email: 'learner@example.test', password: 'password-for-test' })
  })

  it('sends exact source text and metadata and shows only the confirmed result', async () => {
    await signedIn()
    const text = '  First line\nSecond line  '
    let resolveSave!: (value: ReturnType<typeof response>) => void
    fetchMock.mockImplementationOnce(() => new Promise((resolve) => { resolveSave = resolve }))
    fireEvent.change(screen.getByLabelText('Original text'), { target: { value: text } })
    fireEvent.change(screen.getByLabelText('Subject'), { target: { value: 'Biology' } })
    fireEvent.change(screen.getByLabelText('Topic'), { target: { value: 'Cells' } })
    fireEvent.change(screen.getByLabelText('Source'), { target: { value: 'Book' } })
    fireEvent.change(screen.getByLabelText('Tags (comma-separated)'), { target: { value: 'one, two' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save source' }))
    expect(screen.queryByText('Source saved.')).toBeNull()
    expect((screen.getByLabelText('Original text') as HTMLInputElement).value).toBe(text)
    expect(fetchMock).toHaveBeenLastCalledWith('/api/v1/sources', {
      method: 'POST',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'access-1', 'Content-Type': 'application/json' },
      body: JSON.stringify({ originalText: text, subject: 'Biology', topic: 'Cells', source: 'Book', tags: ['one', 'two'] }),
    })
    await act(async () => resolveSave(response(source('new', text), 201)))
    expect(await screen.findByText('Source saved.')).toBeTruthy()
    expect(screen.getByText(text, { normalizer: (value) => value })).toBeTruthy()
    expect((screen.getByLabelText('Original text') as HTMLInputElement).value).toBe('')
  })

  it('lists pages with bearer credentials and signs out', async () => {
    fetchMock.mockResolvedValueOnce(response(page([source('1', 'First')], 2)))
      .mockResolvedValueOnce(response(page([source('2', 'Second')], 2)))
    mocks.signOut.mockResolvedValue({ error: null })
    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByText('First')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Load more' }))
    expect(await screen.findByText('Second')).toBeTruthy()
    expect(fetchMock).toHaveBeenLastCalledWith('/api/v1/sources?offset=1&limit=20', { cache: 'no-store', headers: { Authorization: 'Bearer ' + 'access-1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))
    await waitFor(() => expect(mocks.signOut).toHaveBeenCalled())
    authChange(null)
    expect(screen.queryByText('First')).toBeNull()
    expect(screen.getByRole('button', { name: 'Sign in' })).toBeTruthy()
  })

  it('opens knowledge review for a listed source', async () => {
    fetchMock.mockResolvedValueOnce(response(page([source('source-1', 'Original source text')])))
      .mockResolvedValueOnce(response({ concepts: [], relationships: [], reviewHistory: [] }))
    render(<App />)
    authChange(session('user-1', 'access-1'))
    expect(await screen.findByText('Original source text')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Review knowledge' }))
    expect(await screen.findByText('No concepts or relationships are available for this source yet.')).toBeTruthy()
    expect(fetchMock).toHaveBeenNthCalledWith(2, '/api/v1/sources/source-1/knowledge', {
      method: 'GET',
      cache: 'no-store',
      headers: { Authorization: 'Bearer ' + 'access-1' },
    })
  })

  it('keeps form data on validation, 401, API validation and network errors', async () => {
    await signedIn()
    fireEvent.click(screen.getByRole('button', { name: 'Save source' }))
    expect(screen.getByText('Original text must not be empty.')).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledTimes(1)
    fireEvent.change(screen.getByLabelText('Original text'), { target: { value: 'Keep me' } })
    fetchMock.mockResolvedValueOnce(response({}, 401))
      .mockResolvedValueOnce(response({ errors: { originalText: ['Invalid source.'] } }, 400))
      .mockRejectedValueOnce(new Error('Network unavailable'))
    fireEvent.click(screen.getByRole('button', { name: 'Save source' }))
    expect(await screen.findByText(/session was not accepted/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Save source' }))
    expect(await screen.findByText('Invalid source.')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Save source' }))
    expect(await screen.findByText('Network unavailable')).toBeTruthy()
    expect((screen.getByLabelText('Original text') as HTMLInputElement).value).toBe('Keep me')
    expect(screen.queryByText('Source saved.')).toBeNull()
  })

  it('retries list errors and ignores an earlier account response', async () => {
    let resolveOld!: (value: ReturnType<typeof response>) => void
    fetchMock.mockImplementationOnce(() => new Promise((resolve) => { resolveOld = resolve }))
      .mockRejectedValueOnce(new Error('Offline'))
      .mockResolvedValueOnce(response(page([source('new', 'New account')])))
    render(<App />)
    authChange(session('old', 'old-token'))
    authChange(session('new', 'new-token'))
    expect(await screen.findByText('Offline')).toBeTruthy()
    await act(async () => resolveOld(response(page([source('old', 'Old account')]))))
    expect(screen.queryByText('Old account')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Retry loading' }))
    expect(await screen.findByText('New account')).toBeTruthy()
    expect(fetchMock).toHaveBeenLastCalledWith('/api/v1/sources?offset=0&limit=20', { cache: 'no-store', headers: { Authorization: 'Bearer ' + 'new-token' } })
  })
})
