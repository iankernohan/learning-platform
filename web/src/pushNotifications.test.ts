// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import {
  detectPushEnvironment,
  deletePushSubscription,
  extractPushSubscriptionPayload,
  getPushSubscriptionConfig,
  inferDeviceLabel,
  isIosDevice,
  isIosNonStandaloneSafari,
  isStandaloneDisplayMode,
  listPushSubscriptions,
  upsertPushSubscription,
  urlBase64ToUint8Array,
} from './pushNotifications'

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
  vi.unstubAllGlobals()
})

describe('urlBase64ToUint8Array', () => {
  it('decodes unpadded base64url strings containing - and _ into a Uint8Array', () => {
    // Bytes [0xfb, 0xff, 0xbf] -> standard base64 "+/+/" -> base64url "-_-_"
    const decoded = urlBase64ToUint8Array('-_-_')
    expect(Array.from(decoded)).toEqual([0xfb, 0xff, 0xbf])
  })

  it('decodes base64url strings requiring padding', () => {
    // "Hello" -> "SGVsbG8=" -> unpadded "SGVsbG8"
    const decoded = urlBase64ToUint8Array('SGVsbG8')
    expect(new TextDecoder().decode(decoded)).toBe('Hello')
  })

  it('throws on empty or invalid base64url strings', () => {
    expect(() => urlBase64ToUint8Array('')).toThrow(/base64url/i)
    expect(() => urlBase64ToUint8Array('   ')).toThrow(/base64url/i)
    expect(() => urlBase64ToUint8Array('not valid!@#')).toThrow(/base64url/i)
  })
})

describe('iOS and browser push capability detection', () => {
  it('detects iPhone/iPad user agents and iPadOS MacIntel touch devices', () => {
    expect(isIosDevice({ userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 17_4 like Mac OS X)' })).toBe(true)
    expect(isIosDevice({ userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', platform: 'MacIntel', maxTouchPoints: 5 })).toBe(true)
    expect(isIosDevice({ userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', platform: 'MacIntel', maxTouchPoints: 0 })).toBe(false)
  })

  it('detects standalone display mode via navigator.standalone or matchMedia', () => {
    expect(isStandaloneDisplayMode({ standalone: true })).toBe(true)
    expect(isStandaloneDisplayMode({ matchMedia: (q) => ({ matches: q === '(display-mode: standalone)' }) })).toBe(true)
    expect(isStandaloneDisplayMode({ standalone: false, matchMedia: () => ({ matches: false }) })).toBe(false)
  })

  it('flags iOS non-standalone Safari and reports unsupported until installed', () => {
    const iosSafari = {
      userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 17_4 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.4 Mobile/15E148 Safari/604.1',
      standalone: false,
      matchMedia: () => ({ matches: false }),
      hasServiceWorker: true,
      hasPushManager: false,
      hasNotification: false,
    }
    expect(isIosNonStandaloneSafari(iosSafari)).toBe(true)
    expect(detectPushEnvironment(iosSafari)).toEqual({
      supported: false,
      isIosNonStandalone: true,
      permission: 'unsupported',
    })

    const iosStandalone = {
      ...iosSafari,
      standalone: true,
      hasPushManager: true,
      hasNotification: true,
      notificationPermission: 'default' as NotificationPermission,
    }
    expect(isIosNonStandaloneSafari(iosStandalone)).toBe(false)
    expect(detectPushEnvironment(iosStandalone)).toEqual({
      supported: true,
      isIosNonStandalone: false,
      permission: 'default',
    })
  })

  it('detects supported desktop browsers and unsupported browsers', () => {
    expect(
      detectPushEnvironment({
        userAgent: 'Mozilla/5.0 (X11; Linux x86_64) Chrome/125.0.0.0',
        hasServiceWorker: true,
        hasPushManager: true,
        hasNotification: true,
        notificationPermission: 'denied',
      }),
    ).toEqual({
      supported: true,
      isIosNonStandalone: false,
      permission: 'denied',
    })

    expect(
      detectPushEnvironment({
        userAgent: 'Mozilla/5.0 (X11; Linux x86_64)',
        hasServiceWorker: true,
        hasPushManager: false,
        hasNotification: true,
        notificationPermission: 'default',
      }),
    ).toEqual({
      supported: false,
      isIosNonStandalone: false,
      permission: 'default',
    })
  })
})

describe('extractPushSubscriptionPayload and inferDeviceLabel', () => {
  it('extracts endpoint and keys from PushSubscription.toJSON()', () => {
    const payload = extractPushSubscriptionPayload(
      {
        endpoint: 'https://push.example.test/sub/123',
        toJSON: () => ({
          endpoint: 'https://push.example.test/sub/123',
          keys: { p256dh: 'p256dh-key', auth: 'auth-key' },
        }),
        getKey: () => null,
      },
      'iPhone (Safari)',
    )
    expect(payload).toEqual({
      endpoint: 'https://push.example.test/sub/123',
      p256dh: 'p256dh-key',
      auth: 'auth-key',
      deviceLabel: 'iPhone (Safari)',
    })
  })

  it('falls back to getKey() when toJSON().keys is absent', () => {
    const p256dhBytes = new Uint8Array([1, 2, 3]).buffer
    const authBytes = new Uint8Array([4, 5, 6]).buffer
    const payload = extractPushSubscriptionPayload({
      endpoint: 'https://push.example.test/sub/456',
      toJSON: () => ({}),
      getKey: (name) => (name === 'p256dh' ? p256dhBytes : name === 'auth' ? authBytes : null),
    })
    expect(payload.p256dh).toBe('AQID')
    expect(payload.auth).toBe('BAUG')
  })

  it('infers concise device labels from user agents', () => {
    expect(inferDeviceLabel('Mozilla/5.0 (iPhone; CPU iPhone OS 17_4) AppleWebKit/605.1.15 Safari/604.1')).toBe('iPhone (Safari)')
    expect(inferDeviceLabel('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) Chrome/125.0.0.0 Safari/537.36')).toBe('Mac (Chrome)')
  })
})

describe('pushNotifications API client', () => {
  it('fetches config, lists devices, upserts, and deletes subscriptions', async () => {
    fetchMock
      .mockResolvedValueOnce(response({ enabled: true, vapidPublicKey: 'SGVsbG8' }))
      .mockResolvedValueOnce(response({
        items: [
          {
            id: 'sub-1',
            endpointHost: 'push.example.test',
            deviceLabel: 'Mac (Chrome)',
            createdAt: '2026-12-06T10:00:00Z',
            lastUsedAt: null,
          },
        ],
      }))
      .mockResolvedValueOnce(response({
        id: 'sub-2',
        endpointHost: 'web.push.apple.com',
        deviceLabel: 'iPhone (Safari)',
        createdAt: '2026-12-06T10:05:00Z',
        lastUsedAt: null,
      }))
      .mockResolvedValueOnce({ ok: true, status: 204, json: async () => null })

    const config = await getPushSubscriptionConfig('tok')
    expect(config).toEqual({ enabled: true, vapidPublicKey: 'SGVsbG8' })

    const items = await listPushSubscriptions('tok')
    expect(items).toHaveLength(1)
    expect(items[0].id).toBe('sub-1')

    const created = await upsertPushSubscription('tok', {
      endpoint: 'https://web.push.apple.com/sub/abc',
      p256dh: 'key1',
      auth: 'key2',
      deviceLabel: 'iPhone (Safari)',
    })
    expect(created.id).toBe('sub-2')

    await deletePushSubscription('tok', 'sub-1')

    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/push-subscriptions/config')
    expect(fetchMock.mock.calls[1][0]).toBe('/api/v1/push-subscriptions')
    expect(fetchMock.mock.calls[2][0]).toBe('/api/v1/push-subscriptions')
    expect(fetchMock.mock.calls[2][1]).toMatchObject({ method: 'PUT' })
    expect(fetchMock.mock.calls[3][0]).toBe('/api/v1/push-subscriptions/sub-1')
    expect(fetchMock.mock.calls[3][1]).toMatchObject({ method: 'DELETE' })
  })

  it('treats 404 on delete as already removed and surfaces API error messages', async () => {
    fetchMock
      .mockResolvedValueOnce({ ok: false, status: 404, json: async () => null })
      .mockResolvedValueOnce(response({ message: 'Subscription limit reached.' }, 409))

    await expect(deletePushSubscription('tok', 'missing-id')).resolves.toBeUndefined()
    await expect(
      upsertPushSubscription('tok', { endpoint: 'https://push.example.test', p256dh: 'a', auth: 'b' }),
    ).rejects.toThrow('Subscription limit reached.')
  })
})
