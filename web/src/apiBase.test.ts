import { afterEach, describe, expect, it, vi } from 'vitest'
import { apiUrl, getApiBaseUrl, resolveApiBaseUrl } from './apiBase'
import { getSourceKnowledge } from './knowledge'
import { getProgressDashboard } from './progress'
import { getProviderConsent } from './providerConsent'
import { listRetrievalItems } from './retrievalItems'
import { getReviewPreferences } from './reviewPreferences'
import { getReviewHistory } from './reviewSessions'
import { listSources } from './sources'

describe('apiBase', () => {
  afterEach(() => {
    vi.unstubAllEnvs()
    vi.unstubAllGlobals()
  })

  it('defaults to empty string and relative /api/v1 URLs when unset or blank', () => {
    expect(resolveApiBaseUrl(undefined)).toBe('')
    expect(resolveApiBaseUrl('')).toBe('')
    expect(resolveApiBaseUrl('   ')).toBe('')
    expect(getApiBaseUrl()).toBe('')
    expect(apiUrl('/api/v1/sources')).toBe('/api/v1/sources')
  })

  it('accepts https origins with or without a trailing slash', () => {
    expect(resolveApiBaseUrl('https://api.example.test')).toBe('https://api.example.test')
    expect(resolveApiBaseUrl('https://api.example.test/')).toBe('https://api.example.test')
    expect(resolveApiBaseUrl('  https://api.example.test:8443/  ')).toBe('https://api.example.test:8443')

    vi.stubEnv('VITE_API_BASE_URL', 'https://api.example.test/')
    expect(apiUrl('/api/v1/sources')).toBe('https://api.example.test/api/v1/sources')
  })

  it('accepts http://localhost and http://127.0.0.1 for local development', () => {
    expect(resolveApiBaseUrl('http://localhost:5000')).toBe('http://localhost:5000')
    expect(resolveApiBaseUrl('http://localhost:5000/')).toBe('http://localhost:5000')
    expect(resolveApiBaseUrl('http://127.0.0.1:5000')).toBe('http://127.0.0.1:5000')
    expect(resolveApiBaseUrl('http://127.0.0.1:5000/')).toBe('http://127.0.0.1:5000')
  })

  it.each([
    'http://api.example.test',
    'http://localhost.evil.test:5000',
    'ftp://api.example.test',
    'javascript:alert(1)',
    '/api/v1',
    'not-a-url',
    'https://api.example.test/v1',
    'https://api.example.test//',
    'https://api.example.test?foo=bar',
    'https://api.example.test#frag',
    'https://user:pass@api.example.test',
  ])('rejects invalid or insecure base URL %s', (invalidUrl) => {
    expect(() => resolveApiBaseUrl(invalidUrl)).toThrow()
  })

  it('routes all frontend API clients through VITE_API_BASE_URL and fails safely when invalid', async () => {
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: async () => ({}),
    })
    vi.stubGlobal('fetch', fetchMock)

    vi.stubEnv('VITE_API_BASE_URL', 'https://api.example.test/')
    await listSources('token-1', 0)
    await getSourceKnowledge('token-1', 'source-1')
    await listRetrievalItems('token-1', 'source-1')
    await getReviewHistory('token-1')
    await getProgressDashboard('token-1')
    await getReviewPreferences('token-1')
    await getProviderConsent('token-1')

    expect(fetchMock.mock.calls.map((call) => call[0])).toEqual([
      'https://api.example.test/api/v1/sources?offset=0&limit=20',
      'https://api.example.test/api/v1/sources/source-1/knowledge',
      'https://api.example.test/api/v1/sources/source-1/retrieval-items',
      'https://api.example.test/api/v1/review-sessions/history?limit=20',
      'https://api.example.test/api/v1/dashboard/progress',
      'https://api.example.test/api/v1/review-preferences',
      'https://api.example.test/api/v1/provider-consent',
    ])

    fetchMock.mockClear()
    vi.stubEnv('VITE_API_BASE_URL', 'http://insecure.example.test')
    await expect(listSources('token-1', 0)).rejects.toThrow(/VITE_API_BASE_URL/)
    expect(fetchMock).not.toHaveBeenCalled()
  })
})
