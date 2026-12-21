// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

vi.mock('./ImageExtractionFlow', () => new Promise(() => {
  // Intentionally never resolves to keep LazyImageExtractionFlow suspended.
}))

import { CaptureCard } from './CaptureCard'

const fetchMock = vi.fn()

beforeEach(() => {
  vi.resetAllMocks()
  vi.stubGlobal('fetch', fetchMock)
  fetchMock.mockResolvedValue({
    ok: true,
    status: 200,
    json: async () => ({
      enabled: true,
      maxImageBytes: 4194304,
      maxPagesPerBatch: 5,
      allowedMimeTypes: ['image/jpeg', 'image/png', 'image/webp'],
    }),
  })
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

describe('CaptureCard photo extraction Suspense fallback', () => {
  it('can be dismissed via Close button and Escape while LazyImageExtractionFlow is still loading', async () => {
    render(<CaptureCard token="access-token" isVisible />)
    const trigger = await screen.findByRole('button', { name: 'Extract from photos' })

    // Open while suspended and close with the fallback Close button
    fireEvent.click(trigger)
    const dialog = await screen.findByRole('dialog', { name: 'Extract notes from photos' })
    expect(dialog).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Close' }))
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).toBeNull()
    })

    // Reopen while still suspended and close with Escape (photoFlowRequestCloseRef.current is null)
    fireEvent.click(trigger)
    const reopened = await screen.findByRole('dialog', { name: 'Extract notes from photos' })
    fireEvent.keyDown(reopened, { key: 'Escape' })
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).toBeNull()
    })
  })
})
