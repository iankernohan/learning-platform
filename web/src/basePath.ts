export function resolveBasePath(rawValue: string | undefined): string {
  if (rawValue === undefined) {
    return '/'
  }

  const trimmed = rawValue.trim()
  if (trimmed === '' || trimmed === '/') {
    return '/'
  }

  if (
    trimmed.includes('?') ||
    trimmed.includes('#') ||
    trimmed.includes('\\') ||
    trimmed.includes(':') ||
    /\s/.test(trimmed) ||
    trimmed.startsWith('//')
  ) {
    throw new Error('VITE_BASE_PATH must be a relative URL path such as / or /learning-platform/.')
  }

  const withoutOuterSlashes = trimmed.replace(/^\/+|\/+$/g, '')
  if (withoutOuterSlashes === '') {
    throw new Error('VITE_BASE_PATH must be a relative URL path such as / or /learning-platform/.')
  }

  const segments = withoutOuterSlashes.split('/')
  if (segments.some((segment) => segment === '' || segment === '.' || segment === '..')) {
    throw new Error('VITE_BASE_PATH must not contain empty, ".", or ".." path segments.')
  }

  return `/${segments.join('/')}/`
}
