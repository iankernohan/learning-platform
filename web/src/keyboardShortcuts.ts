import { useEffect, useState } from 'react'

export const SINGLE_KEY_SHORTCUTS_STORAGE_KEY = 'learning-platform.single-key-shortcuts'
export const SINGLE_KEY_SHORTCUTS_CHANGE_EVENT = 'learning-platform:single-key-shortcuts-change'

export function readSingleKeyShortcutsEnabled(): boolean {
  if (typeof window === 'undefined') return true
  try {
    const stored = window.localStorage.getItem(SINGLE_KEY_SHORTCUTS_STORAGE_KEY)
    if (stored === 'false') return false
    if (stored === 'true') return true
  } catch {
    // Ignore storage access failures (e.g., private mode or restricted environments).
  }
  return true
}

export function writeSingleKeyShortcutsEnabled(enabled: boolean): void {
  if (typeof window === 'undefined') return
  try {
    window.localStorage.setItem(SINGLE_KEY_SHORTCUTS_STORAGE_KEY, enabled ? 'true' : 'false')
  } catch {
    // Ignore storage write failures.
  }
  window.dispatchEvent(new CustomEvent(SINGLE_KEY_SHORTCUTS_CHANGE_EVENT, { detail: enabled }))
}

export function useSingleKeyShortcutsEnabled(): boolean {
  const [enabled, setEnabled] = useState<boolean>(() => readSingleKeyShortcutsEnabled())

  useEffect(() => {
    function handleChange(event: Event) {
      if (event instanceof CustomEvent && typeof event.detail === 'boolean') {
        setEnabled(event.detail)
      } else {
        setEnabled(readSingleKeyShortcutsEnabled())
      }
    }
    function handleStorage(event: StorageEvent) {
      if (event.key === null || event.key === SINGLE_KEY_SHORTCUTS_STORAGE_KEY) {
        setEnabled(readSingleKeyShortcutsEnabled())
      }
    }
    window.addEventListener(SINGLE_KEY_SHORTCUTS_CHANGE_EVENT, handleChange)
    window.addEventListener('storage', handleStorage)
    return () => {
      window.removeEventListener(SINGLE_KEY_SHORTCUTS_CHANGE_EVENT, handleChange)
      window.removeEventListener('storage', handleStorage)
    }
  }, [])

  return enabled
}
