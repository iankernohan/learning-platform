// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { useVirtualKeyboardOpen } from './useVirtualKeyboardOpen'

function KeyboardProbe({ enabled }: { enabled: boolean }) {
  const open = useVirtualKeyboardOpen(enabled)
  return (
    <div>
      <span data-testid="kb-state">{open ? 'open' : 'closed'}</span>
      <textarea aria-label="Study note" />
      <input type="checkbox" aria-label="Agree" />
      <button type="button">Done</button>
    </div>
  )
}

function mockCoarseTouch(matches: boolean) {
  Object.defineProperty(window, 'matchMedia', {
    configurable: true,
    writable: true,
    value: vi.fn().mockImplementation((query: string) => ({
      matches: query.includes('pointer: coarse') ? matches : false,
      media: query,
      onchange: null,
      addListener: vi.fn(),
      removeListener: vi.fn(),
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
      dispatchEvent: vi.fn(),
    })),
  })
}

function createMockVisualViewport(initialWidth: number, initialHeight: number) {
  const listeners = new Set<() => void>()
  const vv = {
    width: initialWidth,
    height: initialHeight,
    addEventListener: vi.fn((type: string, cb: () => void) => {
      if (type === 'resize') listeners.add(cb)
    }),
    removeEventListener: vi.fn((type: string, cb: () => void) => {
      if (type === 'resize') listeners.delete(cb)
    }),
    resizeTo(width: number, height: number) {
      vv.width = width
      vv.height = height
      for (const listener of listeners) listener()
    },
  }
  Object.defineProperty(window, 'visualViewport', {
    configurable: true,
    value: vv,
  })
  return vv
}

const originalVisualViewport = Object.getOwnPropertyDescriptor(window, 'visualViewport')
const originalInnerHeight = Object.getOwnPropertyDescriptor(window, 'innerHeight')
const originalMatchMedia = Object.getOwnPropertyDescriptor(window, 'matchMedia')

afterEach(() => {
  cleanup()
  vi.useRealTimers()
  if (originalVisualViewport) {
    Object.defineProperty(window, 'visualViewport', originalVisualViewport)
  } else {
    delete (window as { visualViewport?: unknown }).visualViewport
  }
  if (originalInnerHeight) {
    Object.defineProperty(window, 'innerHeight', originalInnerHeight)
  }
  if (originalMatchMedia) {
    Object.defineProperty(window, 'matchMedia', originalMatchMedia)
  }
})

describe('useVirtualKeyboardOpen', () => {
  it('detects keyboard open and close from visualViewport height shrink', () => {
    Object.defineProperty(window, 'innerHeight', { configurable: true, value: 844 })
    const vv = createMockVisualViewport(390, 844)
    mockCoarseTouch(false)

    render(<KeyboardProbe enabled />)
    expect(screen.getByTestId('kb-state').textContent).toBe('closed')

    act(() => {
      vv.resizeTo(390, 520)
    })
    expect(screen.getByTestId('kb-state').textContent).toBe('open')

    act(() => {
      vv.resizeTo(390, 844)
    })
    expect(screen.getByTestId('kb-state').textContent).toBe('closed')
  })

  it('hides immediately on textarea focus on touch devices and restores if no software keyboard appears or on blur', () => {
    vi.useFakeTimers()
    Object.defineProperty(window, 'innerHeight', { configurable: true, value: 844 })
    const vv = createMockVisualViewport(390, 844)
    mockCoarseTouch(true)

    render(<KeyboardProbe enabled />)
    const textarea = screen.getByLabelText('Study note')

    // Non-text inputs do not trigger keyboard hide
    fireEvent.focusIn(screen.getByLabelText('Agree'))
    expect(screen.getByTestId('kb-state').textContent).toBe('closed')

    // Focusing textarea immediately hides before keyboard animation finishes
    fireEvent.focusIn(textarea)
    expect(screen.getByTestId('kb-state').textContent).toBe('open')

    // If visualViewport never shrinks (e.g. hardware keyboard), restore after grace window
    act(() => {
      vi.advanceTimersByTime(500)
    })
    expect(screen.getByTestId('kb-state').textContent).toBe('closed')

    // When software keyboard actually shrinks viewport, stays open until restored and blurred
    fireEvent.focusIn(textarea)
    act(() => {
      vv.resizeTo(390, 510)
      vi.advanceTimersByTime(500)
    })
    expect(screen.getByTestId('kb-state').textContent).toBe('open')

    act(() => {
      vv.resizeTo(390, 844)
    })
    fireEvent.focusOut(textarea)
    act(() => {
      vi.advanceTimersByTime(100)
    })
    expect(screen.getByTestId('kb-state').textContent).toBe('closed')
  })

  it('always returns false when disabled', () => {
    Object.defineProperty(window, 'innerHeight', { configurable: true, value: 844 })
    const vv = createMockVisualViewport(390, 844)
    mockCoarseTouch(true)

    render(<KeyboardProbe enabled={false} />)
    act(() => {
      vv.resizeTo(390, 480)
    })
    expect(screen.getByTestId('kb-state').textContent).toBe('closed')
  })
})
