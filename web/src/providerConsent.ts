import { apiUrl } from './apiBase'

export interface ProviderConsent {
  isGranted: boolean
  disclosureVersion: string
  grantedAt: string | null
  withdrawnAt: string | null
  providerSummary?: string | null
}

async function request<T>(
  token: string,
  method = 'GET',
  body?: unknown,
): Promise<T> {
  const response = await fetch(apiUrl('/api/v1/provider-consent'), {
    method,
    cache: 'no-store',
    headers: {
      Authorization: 'Bearer ' + token,
      ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
    },
    ...(body === undefined ? {} : { body: JSON.stringify(body) }),
  })

  if (!response.ok) {
    if (response.status === 401) {
      throw new Error('Your session was not accepted. Sign out and sign in again.')
    }
    const problem = await response.json().catch(() => null)
    if (typeof problem?.message === 'string') throw new Error(problem.message)
    if (typeof problem?.detail === 'string') throw new Error(problem.detail)
    throw new Error('AI provider consent could not be updated. Please try again.')
  }
  if (response.status === 204) return undefined as T
  return response.json() as Promise<T>
}

export function getProviderConsent(token: string): Promise<ProviderConsent> {
  return request<ProviderConsent>(token)
}

export function grantProviderConsent(
  token: string,
  disclosureVersion: string,
): Promise<ProviderConsent> {
  return request<ProviderConsent>(token, 'POST', {
    accepted: true,
    disclosureVersion,
  })
}

export function withdrawProviderConsent(token: string): Promise<void> {
  return request<void>(token, 'DELETE')
}
