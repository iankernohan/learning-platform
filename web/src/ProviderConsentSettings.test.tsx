// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ProviderConsentModal, ProviderConsentSettings } from './ProviderConsentSettings'

const response = (data: unknown, status = 200) => ({
  ok: status >= 200 && status < 300,
  status,
  json: async () => data,
})
const unconsented = {
  isGranted: false,
  disclosureVersion: 'current-disclosure-version',
  grantedAt: null,
  withdrawnAt: null,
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

describe('external AI consent', () => {
  it('discloses provider, payloads, and retention before requiring affirmative consent', async () => {
    fetchMock.mockResolvedValueOnce(response(unconsented))
    render(<ProviderConsentSettings token="access-token" />)

    expect(await screen.findByText(/OpenAI API with GPT-6 Luna/)).toBeTruthy()
    expect(screen.getByText(/up to 30 days/)).toBeTruthy()
    expect(screen.getByText(/only the original source text/)).toBeTruthy()
    expect(screen.getByText(/ephemerally \(store: false\).*never stored in this application/i)).toBeTruthy()
    expect(screen.getByText(/active answer/)).toBeTruthy()
    const grant = screen.getByRole('button', { name: 'Consent to external AI processing' }) as HTMLButtonElement
    expect(grant.disabled).toBe(true)

    fireEvent.click(screen.getByRole('checkbox'))
    expect(grant.disabled).toBe(false)
    fetchMock.mockResolvedValueOnce(response({ ...unconsented, isGranted: true, grantedAt: '2026-11-17T12:00:00Z' }))
    fireEvent.click(grant)

    expect(await screen.findByText('You have consented to the current disclosure.')).toBeTruthy()
    expect(fetchMock).toHaveBeenLastCalledWith('/api/v1/provider-consent', {
      method: 'POST',
      cache: 'no-store',
      headers: {
        Authorization: expect.any(String),
        'Content-Type': 'application/json',
      },
      body: JSON.stringify({ accepted: true, disclosureVersion: 'current-disclosure-version' }),
    })
  })

  it('offers withdrawal and reports consent unavailable when status cannot load', async () => {
    fetchMock.mockResolvedValueOnce(response({
      ...unconsented,
      isGranted: true,
      grantedAt: '2026-11-17T12:00:00Z',
    }))
    render(<ProviderConsentSettings token="access-token" />)

    fetchMock.mockResolvedValueOnce(response(null, 204))
    fireEvent.click(await screen.findByRole('button', { name: 'Withdraw AI consent' }))
    expect(await screen.findByText(/consent withdrawn/)).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Consent to external AI processing' })).toBeTruthy()
    expect(fetchMock).toHaveBeenLastCalledWith('/api/v1/provider-consent', {
      method: 'DELETE',
      cache: 'no-store',
      headers: { Authorization: expect.any(String) },
    })

    cleanup()
    fetchMock.mockReset()
    fetchMock.mockResolvedValueOnce(response({ detail: 'Consent status is unavailable.' }, 503))
    render(<ProviderConsentSettings token="access-token" />)
    expect(await screen.findByText('Consent status is unavailable.')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Retry loading consent' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Consent to external AI processing' })).toBeNull()
  })

  it('requires checkbox in ProviderConsentModal, reports POST errors, and resets state on dismiss', async () => {
    const onGranted = vi.fn()
    const onDismiss = vi.fn()
    const { rerender } = render(
      <ProviderConsentModal
        token="access-token"
        consent={unconsented}
        open
        onGranted={onGranted}
        onDismiss={onDismiss}
      />,
    )

    const grantButton = screen.getByRole('button', { name: 'Consent to external AI processing' }) as HTMLButtonElement
    expect(grantButton.disabled).toBe(true)

    fireEvent.click(screen.getByRole('checkbox'))
    expect(grantButton.disabled).toBe(false)

    fetchMock.mockResolvedValueOnce(response({ detail: 'Unable to save consent.' }, 503))
    fireEvent.click(grantButton)
    expect(await screen.findByText('Unable to save consent.')).toBeTruthy()
    expect(onGranted).not.toHaveBeenCalled()

    fireEvent.click(screen.getByRole('button', { name: 'Not now' }))
    expect(onDismiss).toHaveBeenCalledTimes(1)

    rerender(
      <ProviderConsentModal
        token="access-token"
        consent={unconsented}
        open
        onGranted={onGranted}
        onDismiss={onDismiss}
      />,
    )
    expect((screen.getByRole('checkbox') as HTMLInputElement).checked).toBe(false)
    expect(screen.queryByText('Unable to save consent.')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Show more' })).toBeNull()
    expect(screen.getByText(/What is sent:/)).toBeTruthy()
    expect(screen.getByText(/What is never stored:/)).toBeTruthy()
    expect(screen.getByText(/Your control:/)).toBeTruthy()
    const detailsToggle = screen.getByRole('button', { name: 'Read full technical details' })
    expect(detailsToggle.getAttribute('aria-expanded')).toBe('false')
    fireEvent.click(detailsToggle)
    expect(screen.getByText(/OpenAI API with GPT-6 Luna/)).toBeTruthy()
  })

  it('truncates disclosure by default in ProviderConsentSettings and toggles Show more / Show less with aria-expanded', async () => {
    fetchMock.mockResolvedValueOnce(response(unconsented))
    render(<ProviderConsentSettings token="access-token" />)

    const toggle = await screen.findByRole('button', { name: 'Show more' })
    expect(toggle.getAttribute('aria-expanded')).toBe('false')
    const controlsId = toggle.getAttribute('aria-controls')
    expect(controlsId).toBeTruthy()
    const disclosureBox = document.getElementById(controlsId!)
    expect(disclosureBox).toBeTruthy()
    expect(getComputedStyle(disclosureBox!).overflow).toBe('hidden')

    fireEvent.click(toggle)
    const lessToggle = screen.getByRole('button', { name: 'Show less' })
    expect(lessToggle.getAttribute('aria-expanded')).toBe('true')
    expect(getComputedStyle(disclosureBox!).overflow).not.toBe('hidden')

    fireEvent.click(lessToggle)
    expect(screen.getByRole('button', { name: 'Show more' }).getAttribute('aria-expanded')).toBe('false')
  })
})
