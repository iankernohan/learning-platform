export interface PushNotificationPayload {
  title: string
  body: string
  url: string
}

export interface RegisterServiceWorkerOptions {
  baseUrl?: string
  mode?: string
  serviceWorkerContainer?: Pick<ServiceWorkerContainer, 'register'> | null
}

const DEFAULT_NOTIFICATION_TITLE = 'Personal Learning & Retention Platform'
const DEFAULT_NOTIFICATION_BODY = 'Time to review'
const DEFAULT_RELATIVE_REVIEW_URL = './?tab=review'

export function normalizeServiceWorkerBaseUrl(baseUrl: string | undefined): string {
  const trimmed = baseUrl?.trim()
  if (!trimmed || trimmed === '/') {
    return '/'
  }
  const withLeading = trimmed.startsWith('/') ? trimmed : `/${trimmed}`
  return withLeading.endsWith('/') ? withLeading : `${withLeading}/`
}

export function resolveSafeNotificationUrl(rawUrl: unknown, scopeUrl: string): string {
  const scope = new URL(scopeUrl)
  const fallback = new URL(DEFAULT_RELATIVE_REVIEW_URL, scope).href
  if (typeof rawUrl !== 'string' || !rawUrl.trim()) {
    return fallback
  }

  try {
    const candidate = new URL(rawUrl.trim(), scope)
    if (
      (candidate.protocol === 'https:' || candidate.protocol === 'http:') &&
      candidate.origin === scope.origin &&
      candidate.pathname.startsWith(scope.pathname)
    ) {
      return candidate.href
    }
  } catch {
    return fallback
  }

  return fallback
}

export function parsePushNotificationPayload(rawJson: string | null | undefined, scopeUrl: string): PushNotificationPayload {
  const fallback: PushNotificationPayload = {
    title: DEFAULT_NOTIFICATION_TITLE,
    body: DEFAULT_NOTIFICATION_BODY,
    url: new URL(DEFAULT_RELATIVE_REVIEW_URL, scopeUrl).href,
  }

  if (!rawJson || !rawJson.trim()) {
    return fallback
  }

  try {
    const parsed: unknown = JSON.parse(rawJson)
    if (!parsed || typeof parsed !== 'object') {
      return fallback
    }

    const record = parsed as Record<string, unknown>
    const title =
      typeof record.title === 'string' && record.title.trim()
        ? record.title.trim()
        : DEFAULT_NOTIFICATION_TITLE
    const body =
      typeof record.body === 'string' && record.body.trim()
        ? record.body.trim()
        : DEFAULT_NOTIFICATION_BODY
    const url = resolveSafeNotificationUrl(record.url, scopeUrl)

    return { title, body, url }
  } catch {
    return fallback
  }
}

export async function registerServiceWorker(
  options: RegisterServiceWorkerOptions = {},
): Promise<ServiceWorkerRegistration | null> {
  const mode = options.mode ?? import.meta.env.MODE
  if (mode === 'test') {
    return null
  }

  const container =
    options.serviceWorkerContainer !== undefined
      ? options.serviceWorkerContainer
      : typeof navigator !== 'undefined' && 'serviceWorker' in navigator
        ? navigator.serviceWorker
        : null

  if (!container) {
    return null
  }

  const baseUrl = normalizeServiceWorkerBaseUrl(options.baseUrl ?? import.meta.env.BASE_URL)
  const scriptUrl = `${baseUrl}sw.js`

  try {
    return await container.register(scriptUrl, { scope: baseUrl })
  } catch {
    return null
  }
}
