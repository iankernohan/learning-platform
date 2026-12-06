const DEFAULT_TITLE = 'Personal Learning & Retention Platform'
const DEFAULT_BODY = 'Time to review'
const DEFAULT_RELATIVE_URL = './?tab=review'

function resolveSafeNotificationUrl(rawUrl, scopeUrl) {
  const scope = new URL(scopeUrl)
  const fallback = new URL(DEFAULT_RELATIVE_URL, scope).href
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

function parsePushPayload(eventData, scopeUrl) {
  const fallback = {
    title: DEFAULT_TITLE,
    body: DEFAULT_BODY,
    url: new URL(DEFAULT_RELATIVE_URL, scopeUrl).href,
  }

  if (!eventData) {
    return fallback
  }

  try {
    const parsed = eventData.json()
    if (!parsed || typeof parsed !== 'object') {
      return fallback
    }

    const title =
      typeof parsed.title === 'string' && parsed.title.trim()
        ? parsed.title.trim()
        : DEFAULT_TITLE
    const body =
      typeof parsed.body === 'string' && parsed.body.trim()
        ? parsed.body.trim()
        : DEFAULT_BODY
    const url = resolveSafeNotificationUrl(parsed.url, scopeUrl)

    return { title, body, url }
  } catch {
    return fallback
  }
}

self.addEventListener('push', (event) => {
  const scopeUrl = self.registration.scope
  const payload = parsePushPayload(event.data, scopeUrl)
  const iconUrl = new URL('./icons/icon-192.png', scopeUrl).href

  event.waitUntil(
    self.registration.showNotification(payload.title, {
      body: payload.body,
      icon: iconUrl,
      data: { url: payload.url },
    }),
  )
})

self.addEventListener('notificationclick', (event) => {
  event.notification.close()

  const scopeUrl = self.registration.scope
  const rawUrl = event.notification.data && event.notification.data.url
  const targetUrl = resolveSafeNotificationUrl(rawUrl, scopeUrl)

  event.waitUntil(
    self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then(async (clients) => {
      const scope = new URL(scopeUrl)
      for (const client of clients) {
        try {
          const clientUrl = new URL(client.url)
          if (clientUrl.origin === scope.origin && clientUrl.pathname.startsWith(scope.pathname)) {
            if ('navigate' in client && typeof client.navigate === 'function' && client.url !== targetUrl) {
              try {
                await client.navigate(targetUrl)
              } catch {
                // Ignore navigation failures and still focus the existing window.
              }
            }
            if ('focus' in client && typeof client.focus === 'function') {
              return client.focus()
            }
          }
        } catch {
          // Ignore malformed client URLs.
        }
      }

      if (self.clients.openWindow) {
        return self.clients.openWindow(targetUrl)
      }
      return undefined
    }),
  )
})
