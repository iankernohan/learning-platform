import { apiUrl } from './apiBase'

export interface PushSubscriptionConfig {
  enabled: boolean
  vapidPublicKey: string | null
}

export interface PushSubscriptionSummary {
  id: string
  endpointHost: string
  deviceLabel: string | null
  createdAt: string
  lastUsedAt: string | null
}

export interface UpsertPushSubscriptionInput {
  endpoint: string
  p256dh: string
  auth: string
  deviceLabel?: string | null
}

export interface PushEnvironmentInput {
  userAgent?: string
  platform?: string
  maxTouchPoints?: number
  standalone?: boolean
  matchMedia?: (query: string) => { matches: boolean }
  hasServiceWorker?: boolean
  hasPushManager?: boolean
  hasNotification?: boolean
  notificationPermission?: NotificationPermission
}

export interface PushEnvironmentStatus {
  supported: boolean
  isIosNonStandalone: boolean
  permission: NotificationPermission | 'unsupported'
}

const MAX_DEVICE_LABEL_LENGTH = 100
const STORED_SUBSCRIPTION_ID_KEY = 'pl.pushSubscriptionId'

export function getStoredPushSubscriptionId(): string | null {
  try {
    if (typeof window === 'undefined' || !window.localStorage) return null
    const value = window.localStorage.getItem(STORED_SUBSCRIPTION_ID_KEY)
    return value && value.trim() ? value.trim() : null
  } catch {
    return null
  }
}

export function setStoredPushSubscriptionId(id: string): void {
  try {
    if (typeof window === 'undefined' || !window.localStorage) return
    window.localStorage.setItem(STORED_SUBSCRIPTION_ID_KEY, id)
  } catch {
    // Ignore storage errors in restricted browsing modes.
  }
}

export function clearStoredPushSubscriptionId(): void {
  try {
    if (typeof window === 'undefined' || !window.localStorage) return
    window.localStorage.removeItem(STORED_SUBSCRIPTION_ID_KEY)
  } catch {
    // Ignore storage errors in restricted browsing modes.
  }
}

async function readErrorMessage(response: Response, fallback: string): Promise<string> {
  const problem = await response.json().catch(() => null)
  if (typeof problem?.detail === 'string' && problem.detail.trim()) return problem.detail
  if (typeof problem?.message === 'string' && problem.message.trim()) return problem.message
  return fallback
}

export async function getPushSubscriptionConfig(token: string): Promise<PushSubscriptionConfig> {
  const response = await fetch(apiUrl('/api/v1/push-subscriptions/config'), {
    method: 'GET',
    cache: 'no-store',
    headers: {
      Authorization: 'Bearer ' + token,
    },
  })

  if (!response.ok) {
    throw new Error(await readErrorMessage(response, 'Push notification configuration could not be loaded.'))
  }

  const data = (await response.json()) as Partial<PushSubscriptionConfig> | null
  return {
    enabled: Boolean(data?.enabled),
    vapidPublicKey: typeof data?.vapidPublicKey === 'string' && data.vapidPublicKey.trim()
      ? data.vapidPublicKey.trim()
      : null,
  }
}

export async function listPushSubscriptions(token: string): Promise<PushSubscriptionSummary[]> {
  const response = await fetch(apiUrl('/api/v1/push-subscriptions'), {
    method: 'GET',
    cache: 'no-store',
    headers: {
      Authorization: 'Bearer ' + token,
    },
  })

  if (!response.ok) {
    throw new Error(await readErrorMessage(response, 'Registered push devices could not be loaded.'))
  }

  const data = (await response.json()) as { items?: PushSubscriptionSummary[] } | null
  return Array.isArray(data?.items) ? data.items : []
}

export async function upsertPushSubscription(
  token: string,
  input: UpsertPushSubscriptionInput,
): Promise<PushSubscriptionSummary> {
  const response = await fetch(apiUrl('/api/v1/push-subscriptions'), {
    method: 'PUT',
    cache: 'no-store',
    headers: {
      Authorization: 'Bearer ' + token,
      'Content-Type': 'application/json',
    },
    body: JSON.stringify(input),
  })

  if (!response.ok) {
    throw new Error(await readErrorMessage(response, 'Push subscription could not be saved.'))
  }

  return (await response.json()) as PushSubscriptionSummary
}

export async function deletePushSubscription(token: string, id: string): Promise<void> {
  const response = await fetch(apiUrl(`/api/v1/push-subscriptions/${encodeURIComponent(id)}`), {
    method: 'DELETE',
    cache: 'no-store',
    headers: {
      Authorization: 'Bearer ' + token,
    },
  })

  if (!response.ok && response.status !== 404) {
    throw new Error(await readErrorMessage(response, 'Push subscription could not be removed.'))
  }
}

export function urlBase64ToUint8Array(base64Url: string): Uint8Array<ArrayBuffer> {
  const trimmed = base64Url.trim()
  if (!trimmed || !/^[A-Za-z0-9\-_]+={0,2}$/.test(trimmed)) {
    throw new Error('VAPID public key must be a valid non-empty base64url string.')
  }

  const unpadded = trimmed.replace(/=+$/, '')
  const paddingLength = (4 - (unpadded.length % 4)) % 4
  const base64 = unpadded.replace(/-/g, '+').replace(/_/g, '/') + '='.repeat(paddingLength)

  let binary: string
  try {
    binary = atob(base64)
  } catch {
    throw new Error('VAPID public key could not be decoded.')
  }

  const buffer = new ArrayBuffer(binary.length)
  const output = new Uint8Array(buffer)
  for (let i = 0; i < binary.length; i++) {
    output[i] = binary.charCodeAt(i)
  }
  return output
}

export function arrayBufferToBase64Url(buffer: ArrayBuffer): string {
  const bytes = new Uint8Array(buffer)
  let binary = ''
  for (let i = 0; i < bytes.length; i++) {
    binary += String.fromCharCode(bytes[i])
  }
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '')
}

export function extractPushSubscriptionPayload(
  subscription: Pick<PushSubscription, 'endpoint' | 'toJSON' | 'getKey'>,
  deviceLabel?: string | null,
): UpsertPushSubscriptionInput {
  const json = typeof subscription.toJSON === 'function' ? subscription.toJSON() : undefined
  const jsonKeys = json?.keys
  let p256dh = typeof jsonKeys?.p256dh === 'string' ? jsonKeys.p256dh.trim() : ''
  let auth = typeof jsonKeys?.auth === 'string' ? jsonKeys.auth.trim() : ''

  if (!p256dh && typeof subscription.getKey === 'function') {
    const key = subscription.getKey('p256dh')
    if (key) p256dh = arrayBufferToBase64Url(key)
  }
  if (!auth && typeof subscription.getKey === 'function') {
    const key = subscription.getKey('auth')
    if (key) auth = arrayBufferToBase64Url(key)
  }

  if (!subscription.endpoint || !p256dh || !auth) {
    throw new Error('Browser push subscription is missing required encryption keys.')
  }

  return {
    endpoint: subscription.endpoint,
    p256dh,
    auth,
    deviceLabel: deviceLabel ?? null,
  }
}

export function isIosDevice(input?: Pick<PushEnvironmentInput, 'userAgent' | 'platform' | 'maxTouchPoints'>): boolean {
  const userAgent =
    input?.userAgent ?? (typeof navigator !== 'undefined' ? navigator.userAgent : '')
  const platform =
    input?.platform ?? (typeof navigator !== 'undefined' ? navigator.platform : '')
  const maxTouchPoints =
    input?.maxTouchPoints ?? (typeof navigator !== 'undefined' ? navigator.maxTouchPoints : 0)

  if (/iPad|iPhone|iPod/i.test(userAgent)) {
    return true
  }

  // iPadOS 13+ reports Macintosh / MacIntel in desktop mode with multi-touch support.
  return platform === 'MacIntel' && maxTouchPoints > 1
}

export function isStandaloneDisplayMode(
  input?: Pick<PushEnvironmentInput, 'matchMedia' | 'standalone'>,
): boolean {
  const navStandalone =
    input?.standalone ??
    (typeof navigator !== 'undefined'
      ? (navigator as Navigator & { standalone?: boolean }).standalone
      : undefined)
  if (navStandalone === true) {
    return true
  }

  const matchMediaFn =
    input?.matchMedia ??
    (typeof window !== 'undefined' && typeof window.matchMedia === 'function'
      ? window.matchMedia.bind(window)
      : undefined)

  try {
    return Boolean(matchMediaFn?.('(display-mode: standalone)').matches)
  } catch {
    return false
  }
}

export function isIosNonStandaloneSafari(
  input?: Pick<PushEnvironmentInput, 'userAgent' | 'platform' | 'maxTouchPoints' | 'matchMedia' | 'standalone'>,
): boolean {
  return isIosDevice(input) && !isStandaloneDisplayMode(input)
}

export function detectPushEnvironment(input?: PushEnvironmentInput): PushEnvironmentStatus {
  const isIosNonStandalone = isIosNonStandaloneSafari(input)

  const hasServiceWorker =
    input?.hasServiceWorker ?? (typeof navigator !== 'undefined' && 'serviceWorker' in navigator)
  const hasPushManager =
    input?.hasPushManager ?? (typeof window !== 'undefined' && 'PushManager' in window)
  const hasNotification =
    input?.hasNotification ?? (typeof window !== 'undefined' && 'Notification' in window)

  const supported = Boolean(!isIosNonStandalone && hasServiceWorker && hasPushManager && hasNotification)
  const permission: NotificationPermission | 'unsupported' = hasNotification
    ? (input?.notificationPermission ??
      (typeof Notification !== 'undefined' ? Notification.permission : 'default'))
    : 'unsupported'

  return {
    supported,
    isIosNonStandalone,
    permission,
  }
}

export function inferDeviceLabel(userAgent?: string): string | null {
  const ua = (userAgent ?? (typeof navigator !== 'undefined' ? navigator.userAgent : '')).trim()
  if (!ua) return null

  const device = /iPhone/i.test(ua)
    ? 'iPhone'
    : /iPad/i.test(ua)
      ? 'iPad'
      : /Android/i.test(ua)
        ? 'Android'
        : /Macintosh|Mac OS X/i.test(ua)
          ? 'Mac'
          : /Windows/i.test(ua)
            ? 'Windows'
            : /Linux/i.test(ua)
              ? 'Linux'
              : 'Browser'

  const browser = /Edg\//i.test(ua)
    ? 'Edge'
    : /Chrome|CriOS/i.test(ua)
      ? 'Chrome'
      : /Firefox|FxiOS/i.test(ua)
        ? 'Firefox'
        : /Safari/i.test(ua)
          ? 'Safari'
          : ''

  const label = browser ? `${device} (${browser})` : device
  return label.slice(0, MAX_DEVICE_LABEL_LENGTH)
}
