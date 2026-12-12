import type { ConfirmedSchedule } from './reviewSessions'

export interface ScheduleFormatOptions {
  timeZone?: string
  locale?: string
}

export function formatIntervalShort(intervalDays: number, intervalHours?: number): string {
  if (!Number.isFinite(intervalDays) || intervalDays < 0) return ''
  if (intervalDays < 1) {
    if (intervalHours !== undefined && Number.isFinite(intervalHours) && intervalHours >= 1) {
      return `${Math.round(intervalHours)}h`
    }
    return '<1d'
  }

  const days = Math.max(1, Math.round(intervalDays))
  if (days < 14) return `${days}d`
  if (days < 30) return `${Math.round(days / 7)}w`
  if (days < 365) return `${Math.max(1, Math.round(days / 30))}mo`
  return `${Math.max(1, Math.round(days / 365))}y`
}

export function formatIntervalWords(intervalDays: number, intervalHours?: number): string {
  if (!Number.isFinite(intervalDays) || intervalDays < 0) return ''
  if (intervalDays < 1) {
    if (intervalHours !== undefined && Number.isFinite(intervalHours) && intervalHours >= 1) {
      const hours = Math.max(1, Math.round(intervalHours))
      return `${hours} ${hours === 1 ? 'hour' : 'hours'}`
    }
    return 'less than 1 day'
  }

  const days = Math.max(1, Math.round(intervalDays))
  if (days < 14) return `${days} ${days === 1 ? 'day' : 'days'}`
  if (days < 30) {
    const weeks = Math.round(days / 7)
    return `${weeks} ${weeks === 1 ? 'week' : 'weeks'}`
  }
  if (days < 365) {
    const months = Math.max(1, Math.round(days / 30))
    return `${months} ${months === 1 ? 'month' : 'months'}`
  }
  const years = Math.max(1, Math.round(days / 365))
  return `${years} ${years === 1 ? 'year' : 'years'}`
}

export function formatScheduleDate(
  iso: string,
  options?: ScheduleFormatOptions & { includeYear?: boolean },
): string {
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) return iso
  return date.toLocaleDateString(options?.locale, {
    month: 'short',
    day: 'numeric',
    ...(options?.includeYear ? { year: 'numeric' } : {}),
    ...(options?.timeZone ? { timeZone: options.timeZone } : {}),
  })
}

export function formatConfirmedScheduleMessage(
  schedule: ConfirmedSchedule,
  options?: ScheduleFormatOptions & { referenceDate?: Date },
): string {
  const dueMs = new Date(schedule.nextDueAt).getTime()
  const reviewedMs = schedule.reviewedAt
    ? new Date(schedule.reviewedAt).getTime()
    : (options?.referenceDate?.getTime() ?? Date.now())

  if (Number.isNaN(dueMs) || Number.isNaN(reviewedMs)) {
    return `Scheduled next recall for ${formatScheduleDate(schedule.nextDueAt, { includeYear: true, ...options })}.`
  }

  const deltaHours = Math.max(0, (dueMs - reviewedMs) / 3_600_000)
  const deltaDays = deltaHours / 24
  const intervalWords = formatIntervalWords(deltaDays, deltaHours)
  const includeYear = new Date(dueMs).getUTCFullYear() !== new Date(reviewedMs).getUTCFullYear()
  const dateText = formatScheduleDate(schedule.nextDueAt, {
    includeYear,
    timeZone: options?.timeZone,
    locale: options?.locale,
  })
  return `Scheduled next recall in ${intervalWords} (${dateText}).`
}

export function formatNextRecallStatus(
  dueIso: string,
  options?: ScheduleFormatOptions & { now?: Date },
): string {
  const dueMs = new Date(dueIso).getTime()
  if (Number.isNaN(dueMs)) return ''
  const nowMs = (options?.now ?? new Date()).getTime()
  if (dueMs <= nowMs) return 'Due now'

  const includeYear = new Date(dueMs).getUTCFullYear() !== new Date(nowMs).getUTCFullYear()
  const dateText = formatScheduleDate(dueIso, {
    includeYear,
    timeZone: options?.timeZone,
    locale: options?.locale,
  })
  return `Next recall: ${dateText}`
}

export function formatRelativeRecallTime(
  dueIso: string,
  options?: { now?: Date },
): string {
  const dueMs = new Date(dueIso).getTime()
  if (Number.isNaN(dueMs)) return ''
  const nowMs = (options?.now ?? new Date()).getTime()
  const deltaMs = dueMs - nowMs
  if (deltaMs <= 0) return 'now'

  const deltaHours = deltaMs / 3_600_000
  if (deltaHours < 1) {
    const minutes = Math.max(1, Math.round(deltaMs / 60_000))
    return `in ${minutes} ${minutes === 1 ? 'minute' : 'minutes'}`
  }

  if (deltaHours < 24) {
    const hours = Math.max(1, Math.round(deltaHours))
    return `in ${hours} ${hours === 1 ? 'hour' : 'hours'}`
  }

  return `in ${formatIntervalWords(deltaHours / 24, deltaHours)}`
}

export function formatScheduleDateAutoYear(
  dueIso: string,
  options?: ScheduleFormatOptions & { now?: Date },
): string {
  const dueMs = new Date(dueIso).getTime()
  if (Number.isNaN(dueMs)) return dueIso
  const nowMs = (options?.now ?? new Date()).getTime()
  const includeYear = new Date(dueMs).getUTCFullYear() !== new Date(nowMs).getUTCFullYear()
  return formatScheduleDate(dueIso, {
    includeYear,
    timeZone: options?.timeZone,
    locale: options?.locale,
  })
}
