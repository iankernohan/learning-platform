export function resolveApiBaseUrl(rawValue: string | undefined): string {
  if (rawValue === undefined) {
    return ''
  }

  const trimmed = rawValue.trim()
  if (trimmed === '') {
    return ''
  }

  if (trimmed.includes('?') || trimmed.includes('#') || /\/\/$/.test(trimmed)) {
    throw new Error('VITE_API_BASE_URL must be an origin without a path, query, or fragment.')
  }

  let parsed: URL
  try {
    parsed = new URL(trimmed)
  } catch {
    throw new Error('VITE_API_BASE_URL must be a valid absolute URL.')
  }

  if (parsed.username !== '' || parsed.password !== '') {
    throw new Error('VITE_API_BASE_URL must not contain credentials.')
  }

  if (parsed.pathname !== '/' || parsed.search !== '' || parsed.hash !== '') {
    throw new Error('VITE_API_BASE_URL must be an origin without a path, query, or fragment.')
  }

  const isLocalHttp =
    parsed.protocol === 'http:' &&
    (parsed.hostname === 'localhost' || parsed.hostname === '127.0.0.1')

  if (parsed.protocol !== 'https:' && !isLocalHttp) {
    throw new Error(
      'VITE_API_BASE_URL must use https:// (or http://localhost / http://127.0.0.1 for local development).',
    )
  }

  return parsed.origin
}

export function getApiBaseUrl(): string {
  return resolveApiBaseUrl(import.meta.env.VITE_API_BASE_URL)
}

export function apiUrl(path: string): string {
  const normalizedPath = path.startsWith('/') ? path : `/${path}`
  return `${getApiBaseUrl()}${normalizedPath}`
}
