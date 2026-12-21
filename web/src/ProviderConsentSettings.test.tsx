// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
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
  it('shows a loading skeleton before consent status resolves', async () => {
    let resolveLoad!: (value: ReturnType<typeof response>) => void
    fetchMock.mockImplementationOnce(() => new Promise((resolve) => { resolveLoad = resolve }))
    render(<ProviderConsentSettings token="access-token" />)

    expect(screen.getByRole('status', { name: 'Loading AI provider consent' })).toBeTruthy()
    expect(screen.queryByText(/Loading AI provider consent…/)).toBeNull()

    await act(async () => resolveLoad(response(unconsented)))
    expect(await screen.findByText('Paused')).toBeTruthy()
  })

  it('shows Paused/Active chip, 3-bullet summary, expandable technical details, and polite status alerts', async () => {
    fetchMock.mockResolvedValueOnce(response(unconsented))
    render(<ProviderConsentSettings token="access-token" />)

    expect(await screen.findByText('Paused')).toBeTruthy()
    expect(screen.getByText(/What is sent:/)).toBeTruthy()
    expect(screen.getByText(/What is never stored:/)).toBeTruthy()
    expect(screen.getByText(/Your control:/)).toBeTruthy()

    const toggle = screen.getByRole('button', { name: 'Show more' })
    expect(toggle.getAttribute('aria-expanded')).toBe('false')
    expect(screen.queryByText(/OpenAI API with GPT-6 Luna/)).toBeNull()

    fireEvent.click(toggle)
    const lessToggle = screen.getByRole('button', { name: 'Show less' })
    expect(lessToggle.getAttribute('aria-expanded')).toBe('true')
    expect(screen.getByText(/OpenAI API with GPT-6 Luna/)).toBeTruthy()
    expect(screen.getAllByText(/up to 30 days/).length).toBeGreaterThanOrEqual(2)
    expect(screen.getByText(/only the original source text/)).toBeTruthy()
    expect(screen.getByText(/ephemerally \(store: false\).*never stored in this application/i)).toBeTruthy()
    expect(screen.getAllByText(/active answer/).length).toBeGreaterThanOrEqual(2)

    const grant = screen.getByRole('button', { name: 'Consent to external AI processing' }) as HTMLButtonElement
    expect(grant.disabled).toBe(true)

    fireEvent.click(screen.getByRole('checkbox'))
    expect(grant.disabled).toBe(false)
    fetchMock.mockResolvedValueOnce(response({ ...unconsented, isGranted: true, grantedAt: '2026-11-17T12:00:00Z' }))
    fireEvent.click(grant)

    expect(await screen.findByText('You have consented to the current disclosure.')).toBeTruthy()
    expect(screen.getByText('Active')).toBeTruthy()
    const savedAlert = await screen.findByText('AI provider consent saved.')
    expect(savedAlert.closest('[role="status"]')).toBeTruthy()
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

  it('uses backend providerSummary metadata when provided instead of hardcoded model label', async () => {
    fetchMock.mockResolvedValueOnce(response({
      ...unconsented,
      providerSummary: 'Configured OpenAI Model',
    }))
    render(<ProviderConsentSettings token="access-token" />)

    const toggle = await screen.findByRole('button', { name: 'Show more' })
    fireEvent.click(toggle)
    expect(screen.getByText(/These optional workflows use Configured OpenAI Model/)).toBeTruthy()
    expect(screen.queryByText(/OpenAI says/i)).toBeNull()
    expect(screen.queryByText(/gpt-6-luna/i)).toBeNull()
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
    const withdrawnAlert = await screen.findByText(/consent withdrawn/)
    expect(withdrawnAlert.closest('[role="status"]')).toBeTruthy()
    expect(screen.getByText('Paused')).toBeTruthy()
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
})
