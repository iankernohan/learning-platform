// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ReviewPreferencesSettings } from './ReviewPreferencesSettings'
import { readSingleKeyShortcutsEnabled } from './keyboardShortcuts'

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
  window.localStorage.clear()
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

describe('review preference settings', () => {
  it('shows skeleton placeholders while loading instead of flashing default numbers', async () => {
    let resolveLoad!: (value: ReturnType<typeof response>) => void
    mockPushApis({
      onPreferencesGet: () => new Promise((resolve) => { resolveLoad = resolve }),
    })
    render(<ReviewPreferencesSettings token="access" />)

    expect(screen.getByRole('status', { name: 'Loading review session preferences' })).toBeTruthy()
    expect(screen.getByRole('status', { name: 'Loading reminder preferences' })).toBeTruthy()
    expect(screen.queryByLabelText(/Target session duration/)).toBeNull()
    expect(screen.queryByRole('button', { name: 'Save session settings' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Save reminder settings' })).toBeNull()

    await act(async () => resolveLoad(response(defaults)))

    expect(await screen.findByDisplayValue('10')).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Save session settings' }) as HTMLButtonElement).disabled).toBe(true)
    expect((screen.getByRole('button', { name: 'Save reminder settings' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it('saves Review session independently with dirty-state tracking and numeric guardrails', async () => {
    mockPushApis({
      onPreferencesPut: (body) => response(JSON.parse(body)),
    })
    render(<ReviewPreferencesSettings token="access" />)

    const duration = await screen.findByLabelText(/Target session duration/) as HTMLInputElement
    const maxDue = screen.getByLabelText(/Maximum due items per session/) as HTMLInputElement
    const maxNew = screen.getByLabelText(/Maximum new items per day/) as HTMLInputElement
    const retention = screen.getByLabelText(/Desired retention/) as HTMLInputElement

    expect(screen.queryByLabelText(/UTC day/)).toBeNull()
    expect(screen.getByText(/Default 90%\. Higher retention increases daily reviews\./)).toBeTruthy()
    expect(duration.getAttribute('min')).toBe('1')
    expect(duration.getAttribute('max')).toBe('120')
    expect(duration.getAttribute('step')).toBe('1')
    expect(maxDue.getAttribute('min')).toBe('1')
    expect(maxDue.getAttribute('max')).toBe('100')
    expect(maxNew.getAttribute('min')).toBe('0')
    expect(maxNew.getAttribute('max')).toBe('50')
    expect(retention.getAttribute('min')).toBe('70')
    expect(retention.getAttribute('max')).toBe('99')
    expect(retention.getAttribute('step')).toBe('1')

    const sessionSave = screen.getByRole('button', { name: 'Save session settings' }) as HTMLButtonElement
    const remindersSave = screen.getByRole('button', { name: 'Save reminder settings' }) as HTMLButtonElement
    expect(sessionSave.disabled).toBe(true)
    expect(remindersSave.disabled).toBe(true)

    // Client-side range check blocks invalid submission
    fireEvent.change(retention, { target: { value: '105' } })
    expect(sessionSave.disabled).toBe(false)
    expect(remindersSave.disabled).toBe(true)
    fireEvent.click(sessionSave)
    expect(await screen.findByText(/Desired retention must be between 70% and 99%/)).toBeTruthy()
    expect(fetchMock.mock.calls.filter(([u, i]) => u === '/api/v1/review-preferences' && i?.method === 'PUT')).toHaveLength(0)

    // Also dirty reminders unsaved; saving session must send saved reminder values only
    fireEvent.click(screen.getByRole('switch', { name: /Enable email recall reminders/ }))
    expect(remindersSave.disabled).toBe(false)

    fireEvent.change(duration, { target: { value: '25' } })
    fireEvent.change(maxDue, { target: { value: '12' } })
    fireEvent.change(maxNew, { target: { value: '2' } })
    fireEvent.change(retention, { target: { value: '85' } })
    fireEvent.click(sessionSave)

    const savedAlert = await screen.findByText('Review session settings saved.')
    expect(savedAlert.closest('[role="status"]')).toBeTruthy()
    expect(sessionSave.disabled).toBe(true)
    expect(remindersSave.disabled).toBe(false)

    const putCall = fetchMock.mock.calls.find(
      ([url, init]) => url === '/api/v1/review-preferences' && init?.method === 'PUT',
    )
    expect(putCall?.[1]).toMatchObject({
      method: 'PUT',
      cache: 'no-store',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        targetDurationMinutes: 25,
        maximumDueItemsPerSession: 12,
        maximumNewItemsPerUtcDay: 2,
        desiredRetention: 0.85,
        emailRemindersEnabled: false,
        reminderEmail: null,
        reminderTimeZone: 'UTC',
        reminderHourLocal: 9,
        pushRemindersEnabled: false,
      }),
    })
  })

  it('collapses disabled reminder fields, provides IANA timezone autocomplete + formatted hour select, and saves independently', async () => {
    mockPushApis({
      onPreferencesPut: (body) => response(JSON.parse(body)),
    })
    render(<ReviewPreferencesSettings token="access" />)

    await screen.findByDisplayValue('10')
    expect(screen.getByRole('heading', { name: 'Email recall reminders' })).toBeTruthy()
    expect(screen.getByText(/Receive an email only when FSRS schedules items for recall/i)).toBeTruthy()
    expect(screen.queryByText(/daily email digest/i)).toBeNull()

    // Both reminder switches off -> email and shared schedule fields are collapsed
    expect(screen.queryByLabelText(/Reminder email address/)).toBeNull()
    expect(screen.queryByLabelText(/Reminder timezone/)).toBeNull()
    expect(screen.queryByLabelText(/Preferred reminder hour/)).toBeNull()

    // Enabling push shows shared schedule fields, but keeps email hidden
    fireEvent.click(screen.getByRole('switch', { name: /Enable push notifications/ }))
    expect(await screen.findByLabelText(/Reminder timezone/)).toBeTruthy()
    expect(screen.getByLabelText(/Preferred reminder hour/)).toBeTruthy()
    expect(screen.queryByLabelText(/Reminder email address/)).toBeNull()

    // Enabling email shows email address field
    fireEvent.click(screen.getByRole('switch', { name: /Enable email recall reminders/ }))
    const emailInput = await screen.findByLabelText(/Reminder email address/)
    fireEvent.change(emailInput, { target: { value: 'learner@example.com' } })

    const timezoneInput = screen.getByLabelText(/Reminder timezone/)
    fireEvent.change(timezoneInput, { target: { value: 'America/New_York' } })

    // Select formatted hour 8:00 AM via MUI Select
    fireEvent.mouseDown(screen.getByLabelText(/Preferred reminder hour/))
    const listbox = await screen.findByRole('listbox')
    fireEvent.click(within(listbox).getByRole('option', { name: '8:00 AM' }))

    const remindersSave = screen.getByRole('button', { name: 'Save reminder settings' })
    fireEvent.click(remindersSave)

    const savedAlert = await screen.findByText('Reminder settings saved.')
    expect(savedAlert.closest('[role="status"]')).toBeTruthy()

    const putCall = fetchMock.mock.calls.find(
      ([url, init]) => url === '/api/v1/review-preferences' && init?.method === 'PUT',
    )
    expect(putCall?.[1]).toMatchObject({
      method: 'PUT',
      cache: 'no-store',
      body: JSON.stringify({
        targetDurationMinutes: 10,
        maximumDueItemsPerSession: 20,
        maximumNewItemsPerUtcDay: 5,
        desiredRetention: 0.9,
        emailRemindersEnabled: true,
        reminderEmail: 'learner@example.com',
        reminderTimeZone: 'America/New_York',
        reminderHourLocal: 8,
        pushRemindersEnabled: true,
      }),
    })
  })

  it('offers Use detected timezone button when current timezone differs from browser timezone', async () => {
    const detected = Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC'
    const initialZone = detected === 'UTC' ? 'America/New_York' : 'UTC'
    mockPushApis({
      onPreferencesGet: () =>
        response({
          ...defaults,
          emailRemindersEnabled: true,
          reminderEmail: 'learner@example.com',
          reminderTimeZone: initialZone,
        }),
    })
    render(<ReviewPreferencesSettings token="access" />)

    const tzInput = await screen.findByLabelText(/Reminder timezone/) as HTMLInputElement
    expect(tzInput.value).toBe(initialZone)

    fireEvent.click(screen.getByRole('button', { name: `Use detected timezone (${detected})` }))
    expect(tzInput.value).toBe(detected)
  })

  it('does not add partial or invalid keystrokes to timezone Autocomplete options', async () => {
    mockPushApis({
      onPreferencesGet: () =>
        response({
          ...defaults,
          emailRemindersEnabled: true,
          reminderEmail: 'learner@example.com',
          reminderTimeZone: 'UTC',
        }),
    })
    render(<ReviewPreferencesSettings token="access" />)

    const tzInput = await screen.findByLabelText(/Reminder timezone/)
    fireEvent.focus(tzInput)
    fireEvent.change(tzInput, { target: { value: 'America/NotARealZone' } })

    expect(screen.queryByRole('option', { name: 'America/NotARealZone' })).toBeNull()
  })

  it('disables both Save buttons while either Settings form PUT request is in flight', async () => {
    let resolvePut!: (value: ReturnType<typeof response>) => void
    fetchMock.mockImplementation((url: string, init?: { method?: string }) => {
      if (url === '/api/v1/review-preferences' && init?.method === 'PUT') {
        return new Promise((resolve) => { resolvePut = resolve })
      }
      if (url === '/api/v1/review-preferences') {
        return Promise.resolve(response(defaults))
      }
      if (url === '/api/v1/push-subscriptions/config') {
        return Promise.resolve(response(defaultPushConfig))
      }
      if (url === '/api/v1/push-subscriptions') {
        return Promise.resolve(response({ items: [] }))
      }
      return Promise.resolve(response({}, 404))
    })

    render(<ReviewPreferencesSettings token="access" />)

    const duration = await screen.findByLabelText(/Target session duration/)
    fireEvent.change(duration, { target: { value: '25' } })
    fireEvent.click(screen.getByRole('switch', { name: /Enable push notifications/ }))

    const sessionSave = screen.getByRole('button', { name: 'Save session settings' }) as HTMLButtonElement
    const remindersSave = screen.getByRole('button', { name: 'Save reminder settings' }) as HTMLButtonElement
    expect(sessionSave.disabled).toBe(false)
    expect(remindersSave.disabled).toBe(false)

    fireEvent.click(sessionSave)
    expect(sessionSave.disabled).toBe(true)
    expect(remindersSave.disabled).toBe(true)

    await act(async () => resolvePut(response({ ...defaults, targetDurationMinutes: 25 })))
    expect(await screen.findByText('Review session settings saved.')).toBeTruthy()
    expect(sessionSave.disabled).toBe(true)
    expect(remindersSave.disabled).toBe(false)
  })

  it('requires an email address when email recall reminders are enabled', async () => {
    mockPushApis()
    render(<ReviewPreferencesSettings token="access" />)

    expect(await screen.findByDisplayValue('10')).toBeTruthy()
    fireEvent.click(screen.getByRole('switch', { name: /Enable email recall reminders/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Save reminder settings' }))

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
      expect((screen.getByRole('button', { name: 'Save session settings' }) as HTMLButtonElement).disabled).toBe(false)
    })
    expect(duration.value).toBe('35')

    fireEvent.click(screen.getByRole('button', { name: 'Save session settings' }))
    expect(await screen.findByText('Desired retention must be 70%-99%.')).toBeTruthy()
    expect(duration.value).toBe('35')
    expect(screen.queryByText('Review session settings saved.')).toBeNull()
  })

  it('separates push device controls as immediate actions and persists single-key shortcut opt-out', async () => {
    mockPushApis()
    render(<ReviewPreferencesSettings token="access" />)

    expect(await screen.findByRole('heading', { name: 'This device & registered devices' })).toBeTruthy()
    expect(screen.getByText(/Changes apply immediately without clicking Save/i)).toBeTruthy()

    expect(screen.getByRole('heading', { name: 'Accessibility' })).toBeTruthy()
    const shortcutToggle = screen.getByRole('switch', { name: /Enable single-key keyboard shortcuts/ }) as HTMLInputElement
    expect(shortcutToggle.checked).toBe(true)
    expect(readSingleKeyShortcutsEnabled()).toBe(true)

    fireEvent.click(shortcutToggle)
    expect(shortcutToggle.checked).toBe(false)
    expect(readSingleKeyShortcutsEnabled()).toBe(false)
    const status = await screen.findByText('Single-key keyboard shortcuts disabled on this device.')
    expect(status.closest('[role="status"]')).toBeTruthy()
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

    const enabledAlert = await screen.findByText('Push notifications enabled on this device.')
    expect(enabledAlert.closest('[role="status"]')).toBeTruthy()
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

  it('shows unsupported-browser banner on non-iOS browsers without PushManager', async () => {
    vi.stubGlobal('navigator', {
      userAgent: 'Mozilla/5.0 (X11; Linux x86_64) Gecko/20100101',
      platform: 'Linux x86_64',
      maxTouchPoints: 0,
    })
    mockPushApis()

    render(<ReviewPreferencesSettings token="access" />)

    expect(await screen.findByText('This browser does not support Web Push notifications.')).toBeTruthy()
    expect(
      (screen.getByRole('button', { name: 'Enable push on this device' }) as HTMLButtonElement).disabled,
    ).toBe(true)
  })

  it('handles dismissed and denied Notification.requestPermission() on click without subscribing', async () => {
    const { requestPermission, subscribe } = stubSupportedPushBrowser({
      requestPermissionResult: 'default',
    })
    mockPushApis()

    render(<ReviewPreferencesSettings token="access" />)

    const button = screen.getByRole('button', { name: 'Enable push on this device' }) as HTMLButtonElement
    await waitFor(() => expect(button.disabled).toBe(false))

    fireEvent.click(button)
    expect(await screen.findByText(/Notification permission was dismissed/)).toBeTruthy()
    expect(subscribe).not.toHaveBeenCalled()

    requestPermission.mockResolvedValueOnce('denied')
    fireEvent.click(button)
    expect(
      await screen.findByText(/Notifications are blocked in your browser or iOS Settings/),
    ).toBeTruthy()
    expect(button.disabled).toBe(true)
    expect(subscribe).not.toHaveBeenCalled()
  })

  it('does not leave pushLoading stuck when getRegistration resolves undefined and keeps button disabled on config load failure', async () => {
    vi.stubGlobal('Notification', {
      permission: 'default',
      requestPermission: vi.fn(),
    })
    vi.stubGlobal('PushManager', function PushManager() {})
    vi.stubGlobal('navigator', {
      userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) Chrome/125.0.0.0',
      platform: 'MacIntel',
      maxTouchPoints: 0,
      serviceWorker: {
        getRegistration: vi.fn().mockResolvedValue(undefined),
        ready: new Promise(() => {}), // Never resolves when no SW is registered
      },
    })
    mockPushApis()

    render(<ReviewPreferencesSettings token="access" />)

    await waitFor(() => {
      expect(
        (screen.getByRole('button', { name: 'Enable push on this device' }) as HTMLButtonElement).disabled,
      ).toBe(false)
    })

    cleanup()
    fetchMock.mockImplementation((url: string) => {
      if (url === '/api/v1/review-preferences') return Promise.resolve(response(defaults))
      if (url === '/api/v1/push-subscriptions/config') return Promise.reject(new Error('Config unavailable'))
      if (url === '/api/v1/push-subscriptions') return Promise.resolve(response({ items: [] }))
      return Promise.resolve(response({}, 404))
    })

    render(<ReviewPreferencesSettings token="access" />)
    expect(await screen.findByText('Config unavailable')).toBeTruthy()
    expect(
      (screen.getByRole('button', { name: 'Enable push on this device' }) as HTMLButtonElement).disabled,
    ).toBe(true)
  })

  it('deletes the exact subscription on disable when multiple devices share an endpointHost via stored ID, and warns if unidentifiable', async () => {
    const unsubscribeMock = vi.fn().mockResolvedValue(true)
    const existingSub = {
      endpoint: 'https://web.push.apple.com/sub/device-2',
      toJSON: () => ({
        endpoint: 'https://web.push.apple.com/sub/device-2',
        keys: { p256dh: 'p256dh-val', auth: 'auth-val' },
      }),
      getKey: () => null,
      unsubscribe: unsubscribeMock,
    } as unknown as PushSubscription

    stubSupportedPushBrowser({ existingSubscription: existingSub })
    window.localStorage.setItem('pl.pushSubscriptionId', 'sub-2')

    const sharedDevices = [
      {
        id: 'sub-1',
        endpointHost: 'web.push.apple.com',
        deviceLabel: 'iPhone (Safari)',
        createdAt: '2026-12-05T10:00:00Z',
        lastUsedAt: null,
      },
      {
        id: 'sub-2',
        endpointHost: 'web.push.apple.com',
        deviceLabel: 'iPad (Safari)',
        createdAt: '2026-12-06T10:00:00Z',
        lastUsedAt: null,
      },
    ]

    mockPushApis({ devices: sharedDevices })

    render(<ReviewPreferencesSettings token="access" />)

    const disableButton = await screen.findByRole('button', { name: 'Disable push on this device' })
    fireEvent.click(disableButton)

    expect(await screen.findByText('Push notifications disabled on this device.')).toBeTruthy()
    expect(
      fetchMock.mock.calls.find(
        ([url, init]) => url === '/api/v1/push-subscriptions/sub-2' && init?.method === 'DELETE',
      ),
    ).toBeTruthy()
    expect(screen.getByText('iPhone (Safari)')).toBeTruthy()
    expect(screen.queryByText('iPad (Safari)')).toBeNull()

    // Now simulate a reload where localStorage was cleared and multiple devices still share the host
    cleanup()
    window.localStorage.clear()
    mockPushApis({ devices: sharedDevices })
    render(<ReviewPreferencesSettings token="access" />)

    const disableAgain = await screen.findByRole('button', { name: 'Disable push on this device' })
    fireEvent.click(disableAgain)
    expect(
      await screen.findByText(/multiple registered devices share this push service/i),
    ).toBeTruthy()
  })
})
