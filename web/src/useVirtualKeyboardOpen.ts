import { useEffect, useRef, useState } from 'react'

const KEYBOARD_HEIGHT_THRESHOLD_PX = 120
const NON_TEXT_INPUT_TYPES = new Set([
  'button',
  'checkbox',
  'color',
  'file',
  'hidden',
  'image',
  'radio',
  'range',
  'reset',
  'submit',
])

function isTextEntryElement(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false
  if (target.inputMode === 'none') return false
  if (target.isContentEditable) return true
  if (target.tagName === 'TEXTAREA') {
    const textarea = target as HTMLTextAreaElement
    return !textarea.readOnly && !textarea.disabled
  }
  if (target.tagName === 'INPUT') {
    const input = target as HTMLInputElement
    if (input.readOnly || input.disabled) return false
    const type = input.type.toLowerCase()
    return !NON_TEXT_INPUT_TYPES.has(type)
  }
  return false
}

function isCoarseTouchDevice(): boolean {
  if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
    return false
  }
  return window.matchMedia('(hover: none) and (pointer: coarse)').matches
}

/**
 * Tracks whether an on-screen mobile software keyboard is open so fixed bottom
 * navigation can hide cleanly instead of riding up over the iOS keyboard.
 */
export function useVirtualKeyboardOpen(enabled: boolean): boolean {
  const [keyboardOpen, setKeyboardOpen] = useState(false)
  const baselineHeightRef = useRef(0)
  const lastWidthRef = useRef(0)

  useEffect(() => {
    if (!enabled || typeof window === 'undefined') {
      return
    }

    const vv = window.visualViewport
    baselineHeightRef.current = Math.max(window.innerHeight, vv?.height ?? 0)
    lastWidthRef.current = vv?.width ?? window.innerWidth

    let focusVerifyTimer: number | null = null
    let blurTimer: number | null = null

    function clearTimers() {
      if (focusVerifyTimer !== null) {
        window.clearTimeout(focusVerifyTimer)
        focusVerifyTimer = null
      }
      if (blurTimer !== null) {
        window.clearTimeout(blurTimer)
        blurTimer = null
      }
    }

    function isViewportShrunk(): boolean {
      const currentVv = window.visualViewport
      if (!currentVv) return false
      return baselineHeightRef.current - currentVv.height > KEYBOARD_HEIGHT_THRESHOLD_PX
    }

    function handleViewportResize() {
      const currentVv = window.visualViewport
      if (!currentVv) return

      const widthChanged = Math.abs(currentVv.width - lastWidthRef.current) > 50
      if (widthChanged) {
        lastWidthRef.current = currentVv.width
        baselineHeightRef.current = Math.max(window.innerHeight, currentVv.height)
      } else if (currentVv.height > baselineHeightRef.current) {
        baselineHeightRef.current = currentVv.height
      }

      if (isViewportShrunk()) {
        clearTimers()
        setKeyboardOpen(true)
      } else if (focusVerifyTimer === null) {
        setKeyboardOpen(false)
      }
    }

    function handleFocusIn(event: FocusEvent) {
      if (!isTextEntryElement(event.target)) return
      if (!isCoarseTouchDevice()) return

      if (blurTimer !== null) {
        window.clearTimeout(blurTimer)
        blurTimer = null
      }

      // Hide immediately before iOS Safari starts sliding up fixed bottom bars.
      setKeyboardOpen(true)

      if (window.visualViewport) {
        if (focusVerifyTimer !== null) {
          window.clearTimeout(focusVerifyTimer)
        }
        // If an external/hardware keyboard is attached, visualViewport won't shrink;
        // restore the bottom nav once the keyboard animation window has elapsed.
        focusVerifyTimer = window.setTimeout(() => {
          focusVerifyTimer = null
          if (!isViewportShrunk()) {
            setKeyboardOpen(false)
          }
        }, 450)
      }
    }

    function handleFocusOut() {
      if (focusVerifyTimer !== null) {
        window.clearTimeout(focusVerifyTimer)
        focusVerifyTimer = null
      }
      if (blurTimer !== null) {
        window.clearTimeout(blurTimer)
      }
      blurTimer = window.setTimeout(() => {
        blurTimer = null
        if (!isTextEntryElement(document.activeElement) && !isViewportShrunk()) {
          setKeyboardOpen(false)
        }
      }, 60)
    }

    vv?.addEventListener('resize', handleViewportResize)
    document.addEventListener('focusin', handleFocusIn)
    document.addEventListener('focusout', handleFocusOut)

    return () => {
      clearTimers()
      vv?.removeEventListener('resize', handleViewportResize)
      document.removeEventListener('focusin', handleFocusIn)
      document.removeEventListener('focusout', handleFocusOut)
      setKeyboardOpen(false)
    }
  }, [enabled])

  return enabled && keyboardOpen
}
