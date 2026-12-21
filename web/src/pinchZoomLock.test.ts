// @vitest-environment jsdom
import { describe, expect, it, vi } from 'vitest'
import { installPinchZoomLock } from './pinchZoomLock'

describe('installPinchZoomLock', () => {
  it('prevents cancelable iOS Safari gesture events without attaching a non-passive touchmove listener', () => {
    const addSpy = vi.spyOn(document, 'addEventListener')
    const uninstall = installPinchZoomLock(document)

    try {
      expect(addSpy.mock.calls.some(([type]) => type === 'touchmove')).toBe(false)

      for (const type of ['gesturestart', 'gesturechange', 'gestureend']) {
        const gestureEvent = new Event(type, { cancelable: true })
        document.dispatchEvent(gestureEvent)
        expect(gestureEvent.defaultPrevented).toBe(true)
      }

      const nonCancelableGesture = new Event('gesturestart', { cancelable: false })
      const preventSpy = vi.spyOn(nonCancelableGesture, 'preventDefault')
      document.dispatchEvent(nonCancelableGesture)
      expect(preventSpy).not.toHaveBeenCalled()
    } finally {
      uninstall()
      addSpy.mockRestore()
    }

    const afterUninstall = new Event('gesturestart', { cancelable: true })
    document.dispatchEvent(afterUninstall)
    expect(afterUninstall.defaultPrevented).toBe(false)
  })
})
