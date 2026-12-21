// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import {
  REVIEW_DRAFT_DEBOUNCE_MS,
  cancelPendingReviewDraft,
  clearReviewDrafts,
  flushPendingReviewDraft,
  hasReviewDraft,
  readReviewDraft,
  removeReviewDraft,
  scheduleReviewDraftWrite,
  syncReviewDraftOwner,
  writeReviewDraft,
} from './reviewSessions'

beforeEach(() => {
  window.sessionStorage.clear()
  clearReviewDrafts()
})

afterEach(() => {
  clearReviewDrafts()
  window.sessionStorage.clear()
  vi.useRealTimers()
  vi.restoreAllMocks()
})

describe('reviewSessions draft storage', () => {
  it('debounces writes, exposes pending drafts via read/has, and flushes synchronously', () => {
    vi.useFakeTimers()
    const setItemSpy = vi.spyOn(Storage.prototype, 'setItem')

    scheduleReviewDraftWrite('item-1', false, 'First', 'user-1')
    scheduleReviewDraftWrite('item-1', false, 'First second', 'user-1')

    expect(setItemSpy).not.toHaveBeenCalled()
    expect(readReviewDraft('item-1', false, 'user-1')).toBe('First second')
    expect(hasReviewDraft('user-1')).toBe(true)

    vi.advanceTimersByTime(REVIEW_DRAFT_DEBOUNCE_MS)
    expect(window.sessionStorage.getItem('learning-platform.review-draft:user-1:item-1:initial')).toBe('First second')
    expect(setItemSpy).toHaveBeenCalledTimes(2) // owner key + draft key

    setItemSpy.mockClear()
    scheduleReviewDraftWrite('item-1', true, 'Follow-up draft', 'user-1')
    expect(setItemSpy).not.toHaveBeenCalled()
    flushPendingReviewDraft('user-1')
    expect(window.sessionStorage.getItem('learning-platform.review-draft:user-1:item-1:followup')).toBe('Follow-up draft')
  })

  it('shadows cleared pending values in hasReviewDraft and readReviewDraft without falling back to stale storage', () => {
    vi.useFakeTimers()
    writeReviewDraft('item-1', false, 'Previously saved draft', 'user-1')
    expect(hasReviewDraft('user-1')).toBe(true)

    // Backspacing to empty schedules a pending empty value that must shadow stale sessionStorage immediately
    scheduleReviewDraftWrite('item-1', false, '', 'user-1')
    expect(readReviewDraft('item-1', false, 'user-1')).toBe('')
    expect(hasReviewDraft('user-1')).toBe(false)

    vi.advanceTimersByTime(REVIEW_DRAFT_DEBOUNCE_MS)
    expect(window.sessionStorage.getItem('learning-platform.review-draft:user-1:item-1:initial')).toBeNull()
  })

  it('cancels pending drafts on cancelPendingReviewDraft, removeReviewDraft, clearReviewDrafts, and syncReviewDraftOwner', () => {
    vi.useFakeTimers()

    scheduleReviewDraftWrite('item-1', false, 'Cancelled initial', 'user-1')
    cancelPendingReviewDraft({ sessionItemId: 'item-1', isFollowUp: false, userId: 'user-1' })
    vi.advanceTimersByTime(REVIEW_DRAFT_DEBOUNCE_MS)
    expect(window.sessionStorage.getItem('learning-platform.review-draft:user-1:item-1:initial')).toBeNull()

    scheduleReviewDraftWrite('item-1', true, 'Removed follow-up', 'user-1')
    removeReviewDraft('item-1', undefined, 'user-1')
    vi.advanceTimersByTime(REVIEW_DRAFT_DEBOUNCE_MS)
    expect(window.sessionStorage.getItem('learning-platform.review-draft:user-1:item-1:followup')).toBeNull()

    scheduleReviewDraftWrite('item-2', false, 'User 1 secret', 'user-1')
    syncReviewDraftOwner('user-2')
    vi.advanceTimersByTime(REVIEW_DRAFT_DEBOUNCE_MS)
    expect(window.sessionStorage.getItem('learning-platform.review-draft:user-1:item-2:initial')).toBeNull()
    expect(hasReviewDraft('user-1')).toBe(false)

    scheduleReviewDraftWrite('item-3', false, 'User 2 draft', 'user-2')
    clearReviewDrafts()
    vi.advanceTimersByTime(REVIEW_DRAFT_DEBOUNCE_MS)
    expect(window.sessionStorage.getItem('learning-platform.review-draft:user-2:item-3:initial')).toBeNull()
  })
})
