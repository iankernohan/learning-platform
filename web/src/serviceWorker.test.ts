/// <reference types="node" />
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it, vi } from 'vitest'
import {
  normalizeServiceWorkerBaseUrl,
  parsePushNotificationPayload,
  registerServiceWorker,
  resolveSafeNotificationUrl,
} from './serviceWorker'

describe('normalizeServiceWorkerBaseUrl', () => {
  it('normalizes root and subpath base URLs', () => {
    expect(normalizeServiceWorkerBaseUrl(undefined)).toBe('/')
    expect(normalizeServiceWorkerBaseUrl('')).toBe('/')
    expect(normalizeServiceWorkerBaseUrl('/')).toBe('/')
    expect(normalizeServiceWorkerBaseUrl('/learning-platform/')).toBe('/learning-platform/')
    expect(normalizeServiceWorkerBaseUrl('/learning-platform')).toBe('/learning-platform/')
    expect(normalizeServiceWorkerBaseUrl('learning-platform')).toBe('/learning-platform/')
  })
})

describe('registerServiceWorker', () => {
  it('registers sw.js under root base path', async () => {
    const fakeRegistration = { scope: '/' } as ServiceWorkerRegistration
    const register = vi.fn().mockResolvedValue(fakeRegistration)

    const result = await registerServiceWorker({
      mode: 'production',
      baseUrl: '/',
      serviceWorkerContainer: { register },
    })

    expect(register).toHaveBeenCalledWith('/sw.js', { scope: '/' })
    expect(result).toBe(fakeRegistration)
  })

  it('registers sw.js under GitHub Pages subpath BASE_URL', async () => {
    const fakeRegistration = { scope: '/learning-platform/' } as ServiceWorkerRegistration
    const register = vi.fn().mockResolvedValue(fakeRegistration)

    const result = await registerServiceWorker({
      mode: 'production',
      baseUrl: '/learning-platform/',
      serviceWorkerContainer: { register },
    })

    expect(register).toHaveBeenCalledWith('/learning-platform/sw.js', { scope: '/learning-platform/' })
    expect(result).toBe(fakeRegistration)
  })

  it('no-ops in unsupported environments or test mode', async () => {
    const register = vi.fn()

    expect(await registerServiceWorker({
      mode: 'test',
      baseUrl: '/',
      serviceWorkerContainer: { register },
    })).toBeNull()

    expect(await registerServiceWorker({
      mode: 'production',
      baseUrl: '/',
      serviceWorkerContainer: null,
    })).toBeNull()

    expect(register).not.toHaveBeenCalled()
  })

  it('returns null without throwing when registration fails', async () => {
    const register = vi.fn().mockRejectedValue(new Error('SW blocked'))

    const result = await registerServiceWorker({
      mode: 'production',
      baseUrl: '/',
      serviceWorkerContainer: { register },
    })

    expect(result).toBeNull()
  })
})

describe('push payload parsing and safe URL resolution', () => {
  const scopeUrl = 'https://iankernohan.github.io/learning-platform/'

  it('resolves valid same-origin URLs within app scope', () => {
    expect(resolveSafeNotificationUrl('./?tab=review', scopeUrl)).toBe(
      'https://iankernohan.github.io/learning-platform/?tab=review',
    )
    expect(resolveSafeNotificationUrl('/learning-platform/?view=review', scopeUrl)).toBe(
      'https://iankernohan.github.io/learning-platform/?view=review',
    )
  })

  it.each([
    'https://evil.example.test/?tab=review',
    'http://iankernohan.github.io/learning-platform/?tab=review',
    '//evil.example.test/learning-platform/',
    'javascript:alert(1)',
    '/other-repo/?tab=review',
    '',
    null,
    undefined,
  ])('falls back to safe Review URL for untrusted or empty URL: %s', (rawUrl) => {
    expect(resolveSafeNotificationUrl(rawUrl, scopeUrl)).toBe(
      'https://iankernohan.github.io/learning-platform/?tab=review',
    )
  })

  it('parses valid push JSON and falls back cleanly on malformed payloads', () => {
    expect(
      parsePushNotificationPayload(
        JSON.stringify({
          title: '3 reviews due',
          body: 'Open your daily review session.',
          url: './?tab=review',
        }),
        scopeUrl,
      ),
    ).toEqual({
      title: '3 reviews due',
      body: 'Open your daily review session.',
      url: 'https://iankernohan.github.io/learning-platform/?tab=review',
    })

    expect(parsePushNotificationPayload('{not valid json', scopeUrl)).toEqual({
      title: 'Personal Learning & Retention Platform',
      body: 'Time to review',
      url: 'https://iankernohan.github.io/learning-platform/?tab=review',
    })

    expect(parsePushNotificationPayload(null, scopeUrl)).toEqual({
      title: 'Personal Learning & Retention Platform',
      body: 'Time to review',
      url: 'https://iankernohan.github.io/learning-platform/?tab=review',
    })
  })
})

describe('public/sw.js runtime behavior', () => {
  function loadServiceWorker(scopeUrl: string) {
    const listeners = new Map<string, (event: unknown) => void>()
    const showNotification = vi.fn().mockResolvedValue(undefined)
    const matchAll = vi.fn().mockResolvedValue([])
    const openWindow = vi.fn().mockResolvedValue(undefined)

    const fakeSelf = {
      registration: {
        scope: scopeUrl,
        showNotification,
      },
      clients: {
        matchAll,
        openWindow,
      },
      addEventListener: (type: string, handler: (event: unknown) => void) => {
        listeners.set(type, handler)
      },
    }

    const swSource = readFileSync(resolve(process.cwd(), 'public/sw.js'), 'utf8')
    const factory = new Function('self', swSource) as (selfObj: typeof fakeSelf) => void
    factory(fakeSelf)

    return { listeners, showNotification, matchAll, openWindow }
  }

  it('handles push events with valid JSON and malformed fallback', async () => {
    const { listeners, showNotification } = loadServiceWorker('https://iankernohan.github.io/learning-platform/')
    const pushHandler = listeners.get('push')
    expect(pushHandler).toBeTypeOf('function')

    const pending: Promise<unknown>[] = []
    pushHandler?.({
      data: {
        json: () => ({
          title: 'Reviews ready',
          body: '4 items due today',
          url: 'https://evil.example.test/phish',
        }),
      },
      waitUntil: (promise: Promise<unknown>) => pending.push(promise),
    })
    await Promise.all(pending)

    expect(showNotification).toHaveBeenCalledWith('Reviews ready', {
      body: '4 items due today',
      icon: 'https://iankernohan.github.io/learning-platform/icons/icon-192.png',
      data: { url: 'https://iankernohan.github.io/learning-platform/?tab=review' },
    })

    showNotification.mockClear()
    const fallbackPending: Promise<unknown>[] = []
    pushHandler?.({
      data: {
        json: () => {
          throw new SyntaxError('Unexpected token')
        },
      },
      waitUntil: (promise: Promise<unknown>) => fallbackPending.push(promise),
    })
    await Promise.all(fallbackPending)

    expect(showNotification).toHaveBeenCalledWith('Personal Learning & Retention Platform', {
      body: 'Time to review',
      icon: 'https://iankernohan.github.io/learning-platform/icons/icon-192.png',
      data: { url: 'https://iankernohan.github.io/learning-platform/?tab=review' },
    })
  })

  it('focuses an existing in-scope window client or opens a new window on notificationclick', async () => {
    const { listeners, matchAll, openWindow } = loadServiceWorker('https://iankernohan.github.io/learning-platform/')
    const clickHandler = listeners.get('notificationclick')
    expect(clickHandler).toBeTypeOf('function')

    const close = vi.fn()
    const navigate = vi.fn().mockResolvedValue(undefined)
    const focus = vi.fn().mockResolvedValue(undefined)
    matchAll.mockResolvedValueOnce([
      {
        url: 'https://iankernohan.github.io/learning-platform/',
        navigate,
        focus,
      },
    ])

    const pending: Promise<unknown>[] = []
    clickHandler?.({
      notification: {
        close,
        data: { url: './?tab=review' },
      },
      waitUntil: (promise: Promise<unknown>) => pending.push(promise),
    })
    await Promise.all(pending)

    expect(close).toHaveBeenCalled()
    expect(navigate).toHaveBeenCalledWith('https://iankernohan.github.io/learning-platform/?tab=review')
    expect(focus).toHaveBeenCalled()
    expect(openWindow).not.toHaveBeenCalled()

    // When no matching client exists, openWindow is called with safe same-origin URL
    matchAll.mockResolvedValueOnce([])
    const openPending: Promise<unknown>[] = []
    clickHandler?.({
      notification: {
        close,
        data: { url: 'https://evil.example.test/steal' },
      },
      waitUntil: (promise: Promise<unknown>) => openPending.push(promise),
    })
    await Promise.all(openPending)

    expect(openWindow).toHaveBeenCalledWith('https://iankernohan.github.io/learning-platform/?tab=review')
  })
})
