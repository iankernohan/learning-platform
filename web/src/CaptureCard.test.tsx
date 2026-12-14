// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { CaptureCard } from './CaptureCard'

const fetchMock = vi.fn()

const jsonResponse = (data: unknown, status = 200) => ({
  ok: status >= 200 && status < 300,
  status,
  json: async () => data,
})

beforeEach(() => {
  vi.resetAllMocks()
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

describe('CaptureCard image extraction entry point', () => {
  it('hides Extract from photos when status returns enabled: false', async () => {
    fetchMock.mockResolvedValueOnce(jsonResponse({
      enabled: false,
      maxImageBytes: 4194304,
      maxPagesPerBatch: 8,
      allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
    }))

    render(<CaptureCard token="access-token" />)

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith('/api/v1/image-text-extraction/status', expect.anything())
    })
    expect(screen.queryByRole('button', { name: 'Extract from photos' })).toBeNull()
  })

  it('hides Extract from photos silently when status request fails', async () => {
    fetchMock.mockRejectedValueOnce(new Error('Network down'))

    render(<CaptureCard token="access-token" />)

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledTimes(1)
    })
    expect(screen.queryByRole('button', { name: 'Extract from photos' })).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('shows Extract from photos when enabled and opens staging flow', async () => {
    fetchMock.mockResolvedValueOnce(jsonResponse({
      enabled: true,
      maxImageBytes: 4194304,
      maxPagesPerBatch: 5,
      allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
    }))

    render(<CaptureCard token="access-token" />)

    const trigger = await screen.findByRole('button', { name: 'Extract from photos' })
    expect(trigger).toBeTruthy()

    fireEvent.click(trigger)
    expect(await screen.findByRole('region', { name: 'Extract notes from photos' })).toBeTruthy()
    expect(screen.getByText(/Add up to 5 photos/)).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Close' }))
    expect(screen.queryByRole('region', { name: 'Extract notes from photos' })).toBeNull()
  })
})
