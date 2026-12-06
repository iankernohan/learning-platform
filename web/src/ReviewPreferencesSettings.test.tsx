// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ReviewPreferencesSettings } from './ReviewPreferencesSettings'

const response = (data: unknown, status = 200) => ({
  ok: status >= 200 && status < 300,
  status,
  json: async () => data,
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
}
const fetchMock = vi.fn()

beforeEach(() => {
  vi.resetAllMocks()
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

describe('review preference settings', () => {
  it('loads current values, edits them, and shows a successful save', async () => {
    fetchMock.mockResolvedValueOnce(response(defaults)).mockResolvedValueOnce(response({
      targetDurationMinutes: 25,
      maximumDueItemsPerSession: 12,
      maximumNewItemsPerUtcDay: 2,
      desiredRetention: 0.85,
      emailRemindersEnabled: true,
      reminderEmail: 'learner@example.com',
      reminderTimeZone: 'America/New_York',
      reminderHourLocal: 8,
    }))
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
    fireEvent.click(screen.getByRole('button', { name: 'Save review settings' }))

    expect(await screen.findByText('Review preferences saved.')).toBeTruthy()
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/review-preferences')
    expect(fetchMock.mock.calls[0][1]).toMatchObject({ method: 'GET', cache: 'no-store' })
    expect(fetchMock.mock.calls[0][1].headers).toHaveProperty('Authorization')
    expect(fetchMock.mock.calls[1][0]).toBe('/api/v1/review-preferences')
    expect(fetchMock.mock.calls[1][1]).toMatchObject({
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
      }),
    })
    expect(fetchMock.mock.calls[1][1].headers).toHaveProperty('Authorization')
  })

  it('requires an email address when daily email digest is enabled', async () => {
    fetchMock.mockResolvedValueOnce(response(defaults))
    render(<ReviewPreferencesSettings token="access" />)

    expect(await screen.findByDisplayValue('10')).toBeTruthy()
    fireEvent.click(screen.getByRole('switch', { name: /Enable daily email digest/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Save review settings' }))

    expect(await screen.findByText(/Enter a reminder email address/)).toBeTruthy()
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('reports load failures and preserves edits through retry and save failures', async () => {
    fetchMock.mockRejectedValueOnce(new Error('Network unavailable'))
      .mockResolvedValueOnce(response(defaults))
      .mockResolvedValueOnce(response({ message: 'Desired retention must be 70%-99%.' }, 400))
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
    fetchMock.mockImplementationOnce(() => new Promise((resolve) => { resolveLoad = resolve }))
    render(<ReviewPreferencesSettings token="access" />)

    expect(screen.getByRole('button', { name: 'Save review settings' }).hasAttribute('disabled')).toBe(true)
    await act(async () => resolveLoad(response(defaults)))
    expect(screen.getByRole('button', { name: 'Save review settings' }).hasAttribute('disabled')).toBe(false)
  })
})
