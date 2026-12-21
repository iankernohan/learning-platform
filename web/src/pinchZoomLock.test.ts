// @vitest-environment jsdom
import { describe, expect, it } from 'vitest'
import { installPinchZoomLock } from './pinchZoomLock'

describe('installPinchZoomLock', () => {
  it('prevents iOS Safari gesture events and multi-touch touchmove while allowing single-finger scroll', () => {
    const uninstall = installPinchZoomLock(document)

    try {
      for (const type of ['gesturestart', 'gesturechange', 'gestureend']) {
        const gestureEvent = new Event(type, { cancelable: true })
        document.dispatchEvent(gestureEvent)
        expect(gestureEvent.defaultPrevented).toBe(true)
      }

      const singleTouchMove = new Event('touchmove', { cancelable: true })
      Object.defineProperty(singleTouchMove, 'touches', { value: [{}] })
      document.dispatchEvent(singleTouchMove)
      expect(singleTouchMove.defaultPrevented).toBe(false)

      const pinchTouchMove = new Event('touchmove', { cancelable: true })
      Object.defineProperty(pinchTouchMove, 'touches', { value: [{}, {}] })
      document.dispatchEvent(pinchTouchMove)
      expect(pinchTouchMove.defaultPrevented).toBe(true)
    } finally {
      uninstall()
    }

    const afterUninstall = new Event('gesturestart', { cancelable: true })
    document.dispatchEvent(afterUninstall)
    expect(afterUninstall.defaultPrevented).toBe(false)
  })
})
