export interface CaptureDraft {
  originalText: string
  subject: string
  topic: string
  source: string
  tags: string
}

export const CAPTURE_DRAFT_DEBOUNCE_MS = 400

const CAPTURE_DRAFT_STORAGE_PREFIX = 'learning-platform.capture-draft:'
const CAPTURE_DRAFT_OWNER_KEY = 'learning-platform.capture-draft-owner'

interface PendingCaptureDraft {
  draft: CaptureDraft
  userId: string | null
  timerId: ReturnType<typeof setTimeout> | null
}

let pendingCaptureDraft: PendingCaptureDraft | null = null

function clearPendingTimer() {
  if (pendingCaptureDraft?.timerId !== null && pendingCaptureDraft?.timerId !== undefined) {
    clearTimeout(pendingCaptureDraft.timerId)
    pendingCaptureDraft.timerId = null
  }
}

export function cancelPendingCaptureDraft(userId?: string | null): void {
  if (!pendingCaptureDraft) return
  if (userId !== undefined && pendingCaptureDraft.userId !== userId) return
  clearPendingTimer()
  pendingCaptureDraft = null
}

export function flushPendingCaptureDraft(userId?: string | null): void {
  if (!pendingCaptureDraft) return
  if (userId !== undefined && pendingCaptureDraft.userId !== userId) return
  const pending = pendingCaptureDraft
  clearPendingTimer()
  pendingCaptureDraft = null
  writeCaptureDraft(pending.draft, pending.userId)
}

export function scheduleCaptureDraftWrite(draft: CaptureDraft, userId?: string | null): void {
  if (typeof window === 'undefined') return
  const normalizedUserId = userId ?? null
  clearPendingTimer()
  const timerId = setTimeout(() => {
    flushPendingCaptureDraft(normalizedUserId)
  }, CAPTURE_DRAFT_DEBOUNCE_MS)
  pendingCaptureDraft = {
    draft,
    userId: normalizedUserId,
    timerId,
  }
}

function captureDraftKey(userId?: string | null): string {
  const scope = userId ? userId : 'anonymous'
  return `${CAPTURE_DRAFT_STORAGE_PREFIX}${scope}`
}

export function isCaptureDraftEmpty(draft: CaptureDraft): boolean {
  return !(
    draft.originalText.trim() ||
    draft.subject.trim() ||
    draft.topic.trim() ||
    draft.source.trim() ||
    draft.tags.trim()
  )
}

export function readCaptureDraft(userId?: string | null): CaptureDraft | null {
  if (typeof window === 'undefined') return null
  const normalizedUserId = userId ?? null
  if (pendingCaptureDraft && pendingCaptureDraft.userId === normalizedUserId) {
    return isCaptureDraftEmpty(pendingCaptureDraft.draft) ? null : { ...pendingCaptureDraft.draft }
  }
  try {
    const raw = window.sessionStorage.getItem(captureDraftKey(userId))
    if (!raw) return null
    const parsed = JSON.parse(raw) as Partial<CaptureDraft> | null
    if (!parsed || typeof parsed !== 'object') return null
    const draft: CaptureDraft = {
      originalText: typeof parsed.originalText === 'string' ? parsed.originalText : '',
      subject: typeof parsed.subject === 'string' ? parsed.subject : '',
      topic: typeof parsed.topic === 'string' ? parsed.topic : '',
      source: typeof parsed.source === 'string' ? parsed.source : '',
      tags: typeof parsed.tags === 'string' ? parsed.tags : '',
    }
    return isCaptureDraftEmpty(draft) ? null : draft
  } catch {
    return null
  }
}

export function hasCaptureDraft(userId?: string | null): boolean {
  return readCaptureDraft(userId) !== null
}

export function writeCaptureDraft(draft: CaptureDraft, userId?: string | null): void {
  if (typeof window === 'undefined') return
  cancelPendingCaptureDraft(userId ?? null)
  try {
    const key = captureDraftKey(userId)
    if (userId) {
      const storedOwner = window.sessionStorage.getItem(CAPTURE_DRAFT_OWNER_KEY)
      if (storedOwner && storedOwner !== userId) {
        return
      }
    }
    if (isCaptureDraftEmpty(draft)) {
      window.sessionStorage.removeItem(key)
      return
    }
    if (userId) {
      window.sessionStorage.setItem(CAPTURE_DRAFT_OWNER_KEY, userId)
    }
    window.sessionStorage.setItem(key, JSON.stringify(draft))
  } catch {
    // Ignore storage unavailability (private browsing / restricted environments)
  }
}

export function removeCaptureDraft(userId?: string | null): void {
  if (typeof window === 'undefined') return
  cancelPendingCaptureDraft(userId ?? null)
  try {
    window.sessionStorage.removeItem(captureDraftKey(userId))
  } catch {
    // Ignore storage unavailability
  }
}

export function clearCaptureDrafts(): void {
  if (typeof window === 'undefined') return
  cancelPendingCaptureDraft()
  try {
    const keys: string[] = []
    for (let i = 0; i < window.sessionStorage.length; i += 1) {
      const key = window.sessionStorage.key(i)
      if (key && (key.startsWith(CAPTURE_DRAFT_STORAGE_PREFIX) || key === CAPTURE_DRAFT_OWNER_KEY)) {
        keys.push(key)
      }
    }
    for (const key of keys) {
      window.sessionStorage.removeItem(key)
    }
  } catch {
    // Ignore storage unavailability
  }
}

export function syncCaptureDraftOwner(userId: string | null): void {
  if (typeof window === 'undefined') return
  if (pendingCaptureDraft && pendingCaptureDraft.userId !== userId) {
    cancelPendingCaptureDraft()
  }
  try {
    if (!userId) {
      clearCaptureDrafts()
      return
    }
    const storedOwner = window.sessionStorage.getItem(CAPTURE_DRAFT_OWNER_KEY)
    if (storedOwner && storedOwner !== userId) {
      clearCaptureDrafts()
    } else {
      const expectedKey = captureDraftKey(userId)
      const foreignKeys: string[] = []
      for (let i = 0; i < window.sessionStorage.length; i += 1) {
        const key = window.sessionStorage.key(i)
        if (key && key.startsWith(CAPTURE_DRAFT_STORAGE_PREFIX) && key !== expectedKey) {
          foreignKeys.push(key)
        }
      }
      for (const key of foreignKeys) {
        window.sessionStorage.removeItem(key)
      }
    }
    window.sessionStorage.setItem(CAPTURE_DRAFT_OWNER_KEY, userId)
  } catch {
    // Ignore storage unavailability
  }
}
