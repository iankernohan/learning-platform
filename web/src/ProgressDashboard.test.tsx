// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ProgressDashboard } from './ProgressDashboard'

const response = (data: unknown, status = 200) => ({
  ok: status >= 200 && status < 300,
  status,
  json: async () => data,
})
const weeks = (accuracy: number | null) => [
  { weekStart: '2026-10-26', reviewedCount: 0, evaluatedCount: 0, correctCount: 0, accuracy: null },
  { weekStart: '2026-11-02', reviewedCount: 0, evaluatedCount: 0, correctCount: 0, accuracy: null },
  { weekStart: '2026-11-09', reviewedCount: 2, evaluatedCount: 0, correctCount: 0, accuracy: null },
  { weekStart: '2026-11-16', reviewedCount: 4, evaluatedCount: 4, correctCount: 3, accuracy },
]
const empty = {
  counts: {
    sources: 0,
    concepts: { total: 0, accepted: 0, needsReview: 0 },
    activeRetrievalItems: 0,
    due: { due: 0, overdue: 0 },
  },
  weeklyAccuracy: weeks(null),
  missedConcepts: [],
  upcomingSchedule: {
    nextDueAt: null,
    dueWithin24HoursCount: 0,
    dueWithin7DaysCount: 0,
    dueWithin30DaysCount: 0,
    dailyForecast: [
      { date: '2026-11-18', count: 0 },
      { date: '2026-11-19', count: 0 },
      { date: '2026-11-20', count: 0 },
      { date: '2026-11-21', count: 0 },
      { date: '2026-11-22', count: 0 },
      { date: '2026-11-23', count: 0 },
      { date: '2026-11-24', count: 0 },
    ],
  },
}
const populated = {
  counts: {
    sources: 3,
    concepts: { total: 7, accepted: 5, needsReview: 2 },
    activeRetrievalItems: 9,
    due: { due: 4, overdue: 1 },
  },
  weeklyAccuracy: weeks(0.75),
  missedConcepts: [{ conceptId: 'c1', name: 'Mitosis', againCount: 2 }],
  upcomingSchedule: {
    nextDueAt: '2099-11-19T12:00:00Z',
    dueWithin24HoursCount: 2,
    dueWithin7DaysCount: 5,
    dueWithin30DaysCount: 8,
    dailyForecast: [
      { date: '2026-11-18', count: 0 },
      { date: '2026-11-19', count: 2 },
      { date: '2026-11-20', count: 1 },
      { date: '2026-11-21', count: 0 },
      { date: '2026-11-22', count: 2 },
      { date: '2026-11-23', count: 0 },
      { date: '2026-11-24', count: 0 },
    ],
  },
}
const fetchMock = vi.fn()

beforeEach(() => {
  vi.resetAllMocks()
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

describe('progress dashboard', () => {
  it('shows a loading state, then the populated aggregates', async () => {
    fetchMock.mockResolvedValueOnce(response(populated))
    render(<ProgressDashboard token="access" />)

    expect(screen.getByText('Loading progress…')).toBeTruthy()
    expect(await screen.findByText('Sources')).toBeTruthy()
    expect(screen.getByText('3')).toBeTruthy()
    expect(screen.getByText('Concepts')).toBeTruthy()
    expect(screen.getByText('7')).toBeTruthy()
    expect(screen.getByText(/5 accepted · 2 need review/)).toBeTruthy()
    expect(screen.getByText('Active items')).toBeTruthy()
    expect(screen.getByText('9')).toBeTruthy()
    expect(screen.getByText('Due now')).toBeTruthy()
    expect(screen.getByText('4')).toBeTruthy()
    expect(screen.getByText('1 overdue')).toBeTruthy()

    expect(screen.getByRole('heading', { name: 'Upcoming recalls' })).toBeTruthy()
    expect(screen.getByText(/Next recall in/)).toBeTruthy()
    expect(screen.getByText('Next 24h: 2')).toBeTruthy()
    expect(screen.getByText('Next 7 days: 5')).toBeTruthy()
    expect(screen.getByText('Next 30 days: 8')).toBeTruthy()
    expect(screen.getByText('Today')).toBeTruthy()
    expect(screen.getByText('Tomorrow')).toBeTruthy()
    expect(screen.getByRole('progressbar', { name: '2026-11-19 upcoming recalls' }).getAttribute('aria-valuenow')).toBe('100')

    expect(screen.getByText('75%')).toBeTruthy()
    expect(screen.getByText(/3 of 4 evaluated · 4 reviewed/)).toBeTruthy()
    expect(screen.getByRole('progressbar', { name: 'Week of 2026-11-16 accuracy' }).getAttribute('aria-valuenow')).toBe('75')
    expect(screen.getAllByText('No evaluated reviews').length).toBeGreaterThan(0)
    expect(screen.getByText('2 reviewed')).toBeTruthy()

    expect(screen.getByText('Mitosis')).toBeTruthy()
    expect(screen.getByText('Again ×2')).toBeTruthy()

    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/dashboard/progress')
    expect(fetchMock.mock.calls[0][1].headers.Authorization.startsWith('Bearer ')).toBe(true)
  })

  it('shows an empty state for an account without activity', async () => {
    fetchMock.mockResolvedValueOnce(response(empty))
    render(<ProgressDashboard token="access" />)

    expect(await screen.findByText(/No learning activity yet/)).toBeTruthy()
  })

  it('shows empty missed concepts and calm upcoming recalls empty state when none are scheduled', async () => {
    fetchMock.mockResolvedValueOnce(response({
      ...populated,
      counts: { ...populated.counts, due: { due: 0, overdue: 0 } },
      missedConcepts: [],
      upcomingSchedule: empty.upcomingSchedule,
    }))
    render(<ProgressDashboard token="access" />)

    expect(await screen.findByText('0 overdue')).toBeTruthy()
    expect(screen.getByText('No concepts rated Again in the last 30 days.')).toBeTruthy()
    expect(screen.getByText('No upcoming recalls scheduled yet.')).toBeTruthy()
    expect(screen.getByText(/No future recalls scheduled\./)).toBeTruthy()
  })

  it('surfaces a load failure and recovers on retry', async () => {
    fetchMock.mockResolvedValueOnce(response({}, 500)).mockResolvedValueOnce(response(populated))
    render(<ProgressDashboard token="access" />)

    expect(await screen.findByText(/Could not load progress/)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Retry loading progress' }))

    expect(await screen.findByText('Sources')).toBeTruthy()
    expect(screen.getByText('3')).toBeTruthy()
    expect(screen.queryByText(/Could not load progress/)).toBeNull()
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })
})
