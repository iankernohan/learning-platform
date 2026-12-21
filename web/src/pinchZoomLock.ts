/**
 * Prevents browser pinch-to-zoom gestures (including iOS Safari's gesture*
 * events, which ignore viewport user-scalable=no) so the mobile PWA feels like
 * a native app while keeping single-finger scrolling and interactive controls
 * completely intact.
 */
export function installPinchZoomLock(target: Document = document): () => void {
  const preventGesture = (event: Event) => {
    event.preventDefault()
  }

  const preventMultiTouchMove = (event: TouchEvent) => {
    if (event.touches.length > 1 && event.cancelable) {
      event.preventDefault()
    }
  }

  target.addEventListener('gesturestart', preventGesture, { passive: false })
  target.addEventListener('gesturechange', preventGesture, { passive: false })
  target.addEventListener('gestureend', preventGesture, { passive: false })
  target.addEventListener('touchmove', preventMultiTouchMove, { passive: false })

  return () => {
    target.removeEventListener('gesturestart', preventGesture)
    target.removeEventListener('gesturechange', preventGesture)
    target.removeEventListener('gestureend', preventGesture)
    target.removeEventListener('touchmove', preventMultiTouchMove)
  }
}
