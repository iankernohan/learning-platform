import { describe, expect, it } from 'vitest'
import {
  formatConfirmedScheduleMessage,
  formatIntervalShort,
  formatIntervalWords,
  formatNextRecallStatus,
  formatRelativeRecallTime,
} from './fsrsScheduleFormat'

describe('fsrsScheduleFormat', () => {
  it('formats short intervals across hours, days, weeks, months, and years', () => {
    expect(formatIntervalShort(0.25, 6)).toBe('6h')
    expect(formatIntervalShort(1, 24)).toBe('1d')
    expect(formatIntervalShort(3, 72)).toBe('3d')
    expect(formatIntervalShort(14, 336)).toBe('2w')
    expect(formatIntervalShort(30, 720)).toBe('1mo')
    expect(formatIntervalShort(365, 8760)).toBe('1y')
  })

  it('formats interval words cleanly', () => {
    expect(formatIntervalWords(1, 24)).toBe('1 day')
    expect(formatIntervalWords(4, 96)).toBe('4 days')
    expect(formatIntervalWords(14, 336)).toBe('2 weeks')
    expect(formatIntervalWords(60, 1440)).toBe('2 months')
  })

  it('formats confirmed schedule messages deterministically', () => {
    const message = formatConfirmedScheduleMessage(
      {
        state: 'Review',
        nextDueAt: '2026-12-15T12:00:00Z',
        stability: 4.5,
        difficulty: 3.1,
        rating: 'Good',
        reviewedAt: '2026-12-11T12:00:00Z',
      },
      { timeZone: 'UTC', locale: 'en-US' },
    )
    expect(message).toBe('Scheduled next recall in 4 days (Dec 15).')
  })

  it('formats Due now vs Next recall status deterministically', () => {
    const now = new Date('2026-12-11T12:00:00Z')
    expect(formatNextRecallStatus('2026-12-11T11:00:00Z', { now, timeZone: 'UTC', locale: 'en-US' })).toBe('Due now')
    expect(formatNextRecallStatus('2026-12-15T12:00:00Z', { now, timeZone: 'UTC', locale: 'en-US' })).toBe(
      'Next recall: Dec 15',
    )
    expect(formatNextRecallStatus('2027-01-05T12:00:00Z', { now, timeZone: 'UTC', locale: 'en-US' })).toBe(
      'Next recall: Jan 5, 2027',
    )
  })

  it('formats relative recall times across minutes, hours, and days', () => {
    const now = new Date('2026-12-11T12:00:00Z')
    expect(formatRelativeRecallTime('2026-12-11T12:30:00Z', { now })).toBe('in 30 minutes')
    expect(formatRelativeRecallTime('2026-12-11T18:00:00Z', { now })).toBe('in 6 hours')
    expect(formatRelativeRecallTime('2026-12-12T12:00:00Z', { now })).toBe('in 1 day')
    expect(formatRelativeRecallTime('2026-12-15T12:00:00Z', { now })).toBe('in 4 days')
  })
})
