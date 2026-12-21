/**
 * Prevents iOS Safari pinch-to-zoom gesture events (which ignore viewport
 * user-scalable=no) so the mobile PWA feels like a native app. Non-WebKit
 * mobile browsers honor CSS `touch-action: pan-x pan-y` on the document at the
 * compositor level without requiring a non-passive document `touchmove`
 * listener.
 */
export function installPinchZoomLock(target: Document = document): () => void {
  const preventGesture = (event: Event) => {
    if (event.cancelable) {
      event.preventDefault()
    }
  }

  target.addEventListener('gesturestart', preventGesture, { passive: false })
  target.addEventListener('gesturechange', preventGesture, { passive: false })
  target.addEventListener('gestureend', preventGesture, { passive: false })

  return () => {
    target.removeEventListener('gesturestart', preventGesture)
    target.removeEventListener('gesturechange', preventGesture)
    target.removeEventListener('gestureend', preventGesture)
  }
}
