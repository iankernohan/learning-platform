// @vitest-environment jsdom
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import {
  clearCaptureDrafts,
  readCaptureDraft,
  removeCaptureDraft,
  syncCaptureDraftOwner,
  writeCaptureDraft,
} from './captureDraft'

beforeEach(() => {
  window.sessionStorage.clear()
})

afterEach(() => {
  window.sessionStorage.clear()
})

describe('captureDraft storage', () => {
  it('persists, restores, and removes user-scoped capture drafts', () => {
    writeCaptureDraft(
      {
        originalText: 'Raft leader election notes',
        subject: 'Distributed Systems',
        topic: 'Consensus',
        source: 'DDIA Ch. 9',
        tags: 'raft, consensus',
      },
      'user-1',
    )

    expect(readCaptureDraft('user-1')).toEqual({
      originalText: 'Raft leader election notes',
      subject: 'Distributed Systems',
      topic: 'Consensus',
      source: 'DDIA Ch. 9',
      tags: 'raft, consensus',
    })
    expect(readCaptureDraft('user-2')).toBeNull()

    removeCaptureDraft('user-1')
    expect(readCaptureDraft('user-1')).toBeNull()
  })

  it('removes empty drafts and isolates drafts when switching users or signing out', () => {
    writeCaptureDraft(
      { originalText: 'Draft for user 1', subject: '', topic: '', source: '', tags: '' },
      'user-1',
    )
    syncCaptureDraftOwner('user-1')
    expect(readCaptureDraft('user-1')?.originalText).toBe('Draft for user 1')

    // Switching to another user wipes previous user's drafts
    syncCaptureDraftOwner('user-2')
    expect(readCaptureDraft('user-1')).toBeNull()

    writeCaptureDraft(
      { originalText: 'Draft for user 2', subject: '', topic: '', source: '', tags: '' },
      'user-2',
    )
    // Signing out clears all capture drafts
    syncCaptureDraftOwner(null)
    expect(readCaptureDraft('user-2')).toBeNull()
  })

  it('handles malformed storage payloads gracefully, guards against stale owner writes, and clears all entries via clearCaptureDrafts', () => {
    syncCaptureDraftOwner('user-2')
    writeCaptureDraft(
      { originalText: 'Stale user 1 draft', subject: '', topic: '', source: '', tags: '' },
      'user-1',
    )
    expect(readCaptureDraft('user-1')).toBeNull()
    expect(window.sessionStorage.getItem('learning-platform.capture-draft-owner')).toBe('user-2')

    window.sessionStorage.setItem('learning-platform.capture-draft:user-1', '{bad-json')
    expect(readCaptureDraft('user-1')).toBeNull()

    clearCaptureDrafts()
    expect(window.sessionStorage.getItem('learning-platform.capture-draft:user-1')).toBeNull()
  })
})
