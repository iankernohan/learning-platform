// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ReviewPreferencesSettings } from './ReviewPreferencesSettings'

const response = (data: unknown, status = 200) => ({
  ok: status >= 200 && status < 300,
  status,
  json: async () => data,
})

const noContent = () => ({
  ok: true,
  status: 204,
  json: async () => null,
})

const defaults = {
  targetDurationMinutes: 10,
  maximumDueItemsPerSession: 20,
  maximumNewItemsPerUtcDay: 5,
  desiredRetention: 0.9,
  emailRemindersEnabled: false,
  reminderEmail: null,
  reminderTimeZone: 'UTC',
  reminderHourLocal: 9,
  pushRemindersEnabled: false,
}

const defaultPushConfig = {
  enabled: true,
  vapidPublicKey: 'SGVsbG8',
}

const fetchMock = vi.fn()

function mockPushApis(options?: {
  config?: { enabled: boolean; vapidPublicKey: string | null }
  devices?: Array<{
    id: string
    endpointHost: string
    deviceLabel: string | null
    createdAt: string
    lastUsedAt: string | null
  }>
  onPreferencesGet?: () => ReturnType<typeof response> | Promise<ReturnType<typeof response>>
  onPreferencesPut?: (body: string) => ReturnType<typeof response>
  onPushPut?: (body: string) => ReturnType<typeof response>
  onPushDelete?: (url: string) => ReturnType<typeof noContent>
}) {
  fetchMock.mockImplementation((url: string, init?: { method?: string; body?: string }) => {
    if (url === '/api/v1/review-preferences' && init?.method === 'PUT') {
      return Promise.resolve(
        options?.onPreferencesPut ? options.onPreferencesPut(init.body ?? '') : response(defaults),
      )
    }
    if (url === '/api/v1/review-preferences') {
      return Promise.resolve(options?.onPreferencesGet ? options.onPreferencesGet() : response(defaults))
    }
    if (url === '/api/v1/push-subscriptions/config') {
      return Promise.resolve(response(options?.config ?? defaultPushConfig))
    }
    if (url === '/api/v1/push-subscriptions' && init?.method === 'PUT') {
      return Promise.resolve(
        options?.onPushPut
          ? options.onPushPut(init.body ?? '')
          : response({
              id: 'sub-new',
              endpointHost: 'push.example.test',
              deviceLabel: 'Browser',
              createdAt: '2026-12-06T12:00:00Z',
              lastUsedAt: null,
            }),
      )
    }
    if (url.startsWith('/api/v1/push-subscriptions/') && init?.method === 'DELETE') {
      return Promise.resolve(options?.onPushDelete ? options.onPushDelete(url) : noContent())
    }
    if (url === '/api/v1/push-subscriptions') {
      return Promise.resolve(response({ items: options?.devices ?? [] }))
    }
    return Promise.resolve(response({}, 404))
  })
}

function stubSupportedPushBrowser(options?: {
  permission?: NotificationPermission
  requestPermissionResult?: NotificationPermission
  existingSubscription?: PushSubscription | null
  subscribeResult?: PushSubscription
}) {
  const requestPermission = vi.fn().mockResolvedValue(options?.requestPermissionResult ?? 'granted')
  const getSubscription = vi.fn().mockResolvedValue(options?.existingSubscription ?? null)
  const subscribe = vi.fn().mockResolvedValue(
    options?.subscribeResult ?? {
      endpoint: 'https://push.example.test/sub/1',
      toJSON: () => ({
        endpoint: 'https://push.example.test/sub/1',
        keys: { p256dh: 'p256dh-val', auth: 'auth-val' },
      }),
      getKey: () => null,
      unsubscribe: vi.fn().mockResolvedValue(true),
    },
  )

  vi.stubGlobal('Notification', {
    permission: options?.permission ?? 'default',
    requestPermission,
  })
  vi.stubGlobal('PushManager', function PushManager() {})
  vi.stubGlobal('navigator', {
    userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) Chrome/125.0.0.0',
    platform: 'MacIntel',
    maxTouchPoints: 0,
    serviceWorker: {
      ready: Promise.resolve({
        pushManager: {
          getSubscription,
          subscribe,
        },
      }),
    },
  })

  return { requestPermission, getSubscription, subscribe }
}

beforeEach(() => {
  vi.resetAllMocks()
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

describe('review preference settings', () => {
  it('loads current values, edits them including pushRemindersEnabled, and shows a successful save', async () => {
    mockPushApis({
      onPreferencesPut: () =>
        response({
          targetDurationMinutes: 25,
          maximumDueItemsPerSession: 12,
          maximumNewItemsPerUtcDay: 2,
          desiredRetention: 0.85,
          emailRemindersEnabled: true,
          reminderEmail: 'learner@example.com',
          reminderTimeZone: 'America/New_York',
          reminderHourLocal: 8,
          pushRemindersEnabled: true,
        }),
    })
    render(<ReviewPreferencesSettings token="access" />)

    expect(await screen.findByDisplayValue('10')).toBeTruthy()
    fireEvent.change(screen.getByLabelText(/Target session duration/), { target: { value: '25' } })
    fireEvent.change(screen.getByLabelText(/Maximum due items per session/), { target: { value: '12' } })
    fireEvent.change(screen.getByLabelText(/Maximum new items per UTC day/), { target: { value: '2' } })
    fireEvent.change(screen.getByLabelText(/Desired retention/), { target: { value: '85' } })
    fireEvent.click(screen.getByRole('switch', { name: /Enable daily email digest/ }))
    fireEvent.change(screen.getByLabelText(/Reminder email address/), { target: { value: 'learner@example.com' } })
    fireEvent.change(screen.getByLabelText(/Reminder timezone/), { target: { value: 'America/New_York' } })
    fireEvent.change(screen.getByLabelText(/Preferred reminder hour/), { target: { value: '8' } })
    fireEvent.click(screen.getByRole('switch', { name: /Enable push notifications/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Save review settings' }))

    expect(await screen.findByText('Review preferences saved.')).toBeTruthy()
    const putCall = fetchMock.mock.calls.find(
      ([url, init]) => url === '/api/v1/review-preferences' && init?.method === 'PUT',
    )
    expect(putCall).toBeTruthy()
    expect(putCall?.[1]).toMatchObject({
      method: 'PUT',
      cache: 'no-store',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        targetDurationMinutes: 25,
        maximumDueItemsPerSession: 12,
        maximumNewItemsPerUtcDay: 2,
        desiredRetention: 0.85,
        emailRemindersEnabled: true,
        reminderEmail: 'learner@example.com',
        reminderTimeZone: 'America/New_York',
        reminderHourLocal: 8,
        pushRemindersEnabled: true,
      }),
    })
    expect(putCall?.[1].headers).toHaveProperty('Authorization')
  })

  it('requires an email address when daily email digest is enabled', async () => {
    mockPushApis()
    render(<ReviewPreferencesSettings token="access" />)

    expect(await screen.findByDisplayValue('10')).toBeTruthy()
    fireEvent.click(screen.getByRole('switch', { name: /Enable daily email digest/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Save review settings' }))

    expect(await screen.findByText(/Enter a reminder email address/)).toBeTruthy()
    const putCalls = fetchMock.mock.calls.filter(
      ([url, init]) => url === '/api/v1/review-preferences' && init?.method === 'PUT',
    )
    expect(putCalls).toHaveLength(0)
  })

  it('reports load failures and preserves edits through retry and save failures', async () => {
    let prefAttempts = 0
    mockPushApis({
      onPreferencesGet: () => {
        prefAttempts += 1
        if (prefAttempts === 1) {
          return Promise.reject(new Error('Network unavailable'))
        }
        return response(defaults)
      },
      onPreferencesPut: () => response({ message: 'Desired retention must be 70%-99%.' }, 400),
    })
    render(<ReviewPreferencesSettings token="access" />)

    expect(await screen.findByText(/Could not load review preferences: Network unavailable/)).toBeTruthy()
    const duration = screen.getByLabelText(/Target session duration/) as HTMLInputElement
    fireEvent.change(duration, { target: { value: '35' } })
    fireEvent.click(screen.getByRole('button', { name: 'Retry loading' }))
    await waitFor(() => {
      expect((screen.getByRole('button', { name: 'Save review settings' }) as HTMLButtonElement).disabled).toBe(false)
    })
    expect(duration.value).toBe('35')

    fireEvent.click(screen.getByRole('button', { name: 'Save review settings' }))
    expect(await screen.findByText('Desired retention must be 70%-99%.')).toBeTruthy()
    expect(duration.value).toBe('35')
    expect(screen.queryByText('Review preferences saved.')).toBeNull()
  })

  it('does not save until settings load successfully', async () => {
    let resolveLoad!: (value: ReturnType<typeof response>) => void
    mockPushApis({
      onPreferencesGet: () => new Promise((resolve) => { resolveLoad = resolve }),
    })
    render(<ReviewPreferencesSettings token="access" />)

    expect(screen.getByRole('button', { name: 'Save review settings' }).hasAttribute('disabled')).toBe(true)
    await act(async () => resolveLoad(response(defaults)))
    expect(screen.getByRole('button', { name: 'Save review settings' }).hasAttribute('disabled')).toBe(false)
  })

  it('never calls Notification.requestPermission on mount and subscribes/unsubscribes on user click', async () => {
    const unsubscribeMock = vi.fn().mockResolvedValue(true)
    const { requestPermission, subscribe } = stubSupportedPushBrowser({
      subscribeResult: {
        endpoint: 'https://push.example.test/sub/1',
        toJSON: () => ({
          endpoint: 'https://push.example.test/sub/1',
          keys: { p256dh: 'p256dh-val', auth: 'auth-val' },
        }),
        getKey: () => null,
        unsubscribe: unsubscribeMock,
      } as unknown as PushSubscription,
    })

    mockPushApis({
      onPushPut: () =>
        response({
          id: 'sub-1',
          endpointHost: 'push.example.test',
          deviceLabel: 'Mac (Chrome)',
          createdAt: '2026-12-06T12:00:00Z',
          lastUsedAt: null,
        }),
    })

    render(<ReviewPreferencesSettings token="access" />)

    await waitFor(() => {
      expect(
        (screen.getByRole('button', { name: 'Enable push on this device' }) as HTMLButtonElement).disabled,
      ).toBe(false)
    })
    expect(requestPermission).not.toHaveBeenCalled()

    fireEvent.click(screen.getByRole('button', { name: 'Enable push on this device' }))

    expect(await screen.findByText('Push notifications enabled on this device.')).toBeTruthy()
    expect(requestPermission).toHaveBeenCalledTimes(1)
    expect(subscribe).toHaveBeenCalledWith({
      userVisibleOnly: true,
      applicationServerKey: expect.any(Uint8Array),
    })
    expect(screen.getByText('Mac (Chrome)')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Disable push on this device' }))

    expect(await screen.findByText('Push notifications disabled on this device.')).toBeTruthy()
    expect(unsubscribeMock).toHaveBeenCalledTimes(1)
    expect(screen.queryByText('Mac (Chrome)')).toBeNull()
    const deleteCall = fetchMock.mock.calls.find(
      ([url, init]) => url === '/api/v1/push-subscriptions/sub-1' && init?.method === 'DELETE',
    )
    expect(deleteCall).toBeTruthy()
  })

  it('removes a registered device from the device list', async () => {
    stubSupportedPushBrowser()
    mockPushApis({
      devices: [
        {
          id: 'sub-a',
          endpointHost: 'web.push.apple.com',
          deviceLabel: 'iPhone (Safari)',
          createdAt: '2026-12-05T10:00:00Z',
          lastUsedAt: '2026-12-06T08:00:00Z',
        },
      ],
    })

    render(<ReviewPreferencesSettings token="access" />)

    expect(await screen.findByText('iPhone (Safari)')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Remove iPhone (Safari)' }))

    expect(await screen.findByText('Registered device removed.')).toBeTruthy()
    expect(screen.queryByText('iPhone (Safari)')).toBeNull()
    const deleteCall = fetchMock.mock.calls.find(
      ([url, init]) => url === '/api/v1/push-subscriptions/sub-a' && init?.method === 'DELETE',
    )
    expect(deleteCall).toBeTruthy()
  })

  it('shows iOS Add to Home Screen guidance when opened in non-standalone iOS Safari', async () => {
    vi.stubGlobal('navigator', {
      userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 17_4 like Mac OS X) AppleWebKit/605.1.15 Safari/604.1',
      platform: 'iPhone',
      maxTouchPoints: 5,
      standalone: false,
    })
    mockPushApis()

    render(<ReviewPreferencesSettings token="access" />)

    expect(
      await screen.findByText(/tap Share → Add to Home Screen, then reopen the app from your Home Screen/),
    ).toBeTruthy()
    expect(
      (screen.getByRole('button', { name: 'Enable push on this device' }) as HTMLButtonElement).disabled,
    ).toBe(true)
  })

  it('shows permission-denied banner and backend-disabled state cleanly', async () => {
    stubSupportedPushBrowser({ permission: 'denied' })
    mockPushApis({ config: { enabled: false, vapidPublicKey: null } })

    render(<ReviewPreferencesSettings token="access" />)

    expect(await screen.findByText('Push notifications are currently disabled on the server.')).toBeTruthy()
    expect(
      screen.getByText(/Notifications are blocked in your browser or iOS Settings/),
    ).toBeTruthy()
    expect(
      (screen.getByRole('button', { name: 'Enable push on this device' }) as HTMLButtonElement).disabled,
    ).toBe(true)
  })
})
