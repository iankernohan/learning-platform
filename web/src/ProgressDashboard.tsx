import { useEffect, useState } from 'react'
import {
  Alert,
  Box,
  Button,
  Chip,
  Divider,
  LinearProgress,
  Skeleton,
  Stack,
  Typography,
} from '@mui/material'
import { alpha } from '@mui/material/styles'
import { getProgressDashboard } from './progress'
import type { ProgressDashboard as Progress } from './progress'
import { formatRelativeRecallTime, formatScheduleDate, formatScheduleDateAutoYear } from './fsrsScheduleFormat'

function isEmpty(progress: Progress) {
  const { counts } = progress
  return counts.sources === 0 && counts.concepts.total === 0 && counts.activeRetrievalItems === 0
}

interface StatCardProps {
  label: string
  value: number
  detail?: React.ReactNode
  highlight?: boolean
}

function StatCard({ label, value, detail, highlight = false }: StatCardProps) {
  return (
    <Box
      sx={{
        p: 2,
        border: 1,
        borderColor: highlight ? 'warning.main' : 'divider',
        borderRadius: 2,
        bgcolor: (theme) =>
          highlight ? alpha(theme.palette.warning.main, 0.06) : 'background.default',
        display: 'flex',
        flexDirection: 'column',
        justifyContent: 'space-between',
        gap: 0.75,
        minWidth: 0,
      }}
    >
      <Typography variant="body2" color="text.secondary" sx={{ fontWeight: 550 }}>
        {label}
      </Typography>
      <Typography
        component="p"
        variant="h4"
        sx={{ fontVariantNumeric: 'tabular-nums', lineHeight: 1.15 }}
      >
        {value}
      </Typography>
      {detail && <Box sx={{ minWidth: 0 }}>{detail}</Box>}
    </Box>
  )
}

export function ProgressDashboard({ token }: { token: string }) {
  const [progress, setProgress] = useState<Progress | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')

  function show(result: Promise<Progress>, isActive: () => boolean = () => true) {
    return result
      .then((next) => { if (isActive()) setProgress(next) })
      .catch((reason: unknown) => {
        if (isActive()) {
          setError(reason instanceof Error ? reason.message : 'Progress could not be loaded. Please try again.')
        }
      })
      .finally(() => { if (isActive()) setLoading(false) })
  }

  useEffect(() => {
    let active = true
    void show(getProgressDashboard(token), () => active)
    return () => { active = false }
  }, [token])

  function retry() {
    setLoading(true)
    setError('')
    void show(getProgressDashboard(token))
  }

  return (
    <Box component="section" aria-label="Learning progress">
      <Stack spacing={3}>
        <Box>
          <Typography component="h2" variant="h5">Learning progress</Typography>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
            Overview of your captured knowledge, due workload, and recent recall accuracy.
          </Typography>
        </Box>

        {loading && (
          <Stack spacing={2} role="status" aria-label="Loading progress">
            <Typography variant="body2" color="text.secondary">Loading progress…</Typography>
            <Box
              sx={{
                display: 'grid',
                gridTemplateColumns: { xs: 'repeat(2, minmax(0, 1fr))', md: 'repeat(4, minmax(0, 1fr))' },
                gap: 1.5,
              }}
            >
              {[0, 1, 2, 3].map((idx) => (
                <Skeleton key={idx} variant="rounded" height={104} sx={{ borderRadius: 2 }} />
              ))}
            </Box>
            <Skeleton variant="rounded" height={140} sx={{ borderRadius: 2 }} />
          </Stack>
        )}

        {error && (
          <Alert
            severity="error"
            action={
              <Button
                color="inherit"
                size="small"
                sx={{ minHeight: 44, whiteSpace: 'nowrap' }}
                onClick={retry}
                disabled={loading}
              >
                Retry loading progress
              </Button>
            }
            sx={{ alignItems: 'center' }}
          >
            Could not load progress: {error}
          </Alert>
        )}

        {!loading && !error && progress && (isEmpty(progress) ? (
          <Box
            sx={{
              p: 3,
              border: 1,
              borderColor: 'divider',
              borderRadius: 2,
              bgcolor: 'background.default',
            }}
          >
            <Typography variant="body1" sx={{ fontWeight: 550 }}>
              No learning activity yet.
            </Typography>
            <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
              Capture a source to start building concepts, retrieval items, and review history.
            </Typography>
          </Box>
        ) : (
          <Stack spacing={3}>
            <Box
              sx={{
                display: 'grid',
                gridTemplateColumns: { xs: 'repeat(2, minmax(0, 1fr))', md: 'repeat(4, minmax(0, 1fr))' },
                gap: 1.5,
              }}
            >
              <StatCard
                label="Sources"
                value={progress.counts.sources}
                detail={
                  <Typography variant="caption" color="text.secondary">
                    Captured notes
                  </Typography>
                }
              />
              <StatCard
                label="Concepts"
                value={progress.counts.concepts.total}
                detail={
                  <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>
                    {progress.counts.concepts.accepted} accepted · {progress.counts.concepts.needsReview} need review
                  </Typography>
                }
              />
              <StatCard
                label="Active items"
                value={progress.counts.activeRetrievalItems}
                detail={
                  <Typography variant="caption" color="text.secondary">
                    Scheduled exercises
                  </Typography>
                }
              />
              <StatCard
                label="Due now"
                value={progress.counts.due.due}
                highlight={progress.counts.due.overdue > 0}
                detail={
                  progress.counts.due.overdue > 0 ? (
                    <Chip
                      size="small"
                      color="warning"
                      variant="outlined"
                      label={`${progress.counts.due.overdue} overdue`}
                    />
                  ) : (
                    <Typography variant="caption" color="text.secondary">
                      0 overdue
                    </Typography>
                  )
                }
              />
            </Box>

            {progress.upcomingSchedule && (() => {
              const upcoming = progress.upcomingSchedule
              const daily = upcoming.dailyForecast ?? []
              const maxDayCount = Math.max(1, ...daily.map((day) => day.count))
              const hasUpcoming = Boolean(upcoming.nextDueAt) || daily.some((day) => day.count > 0)
              const nextDateLabel = upcoming.nextDueAt
                ? formatScheduleDateAutoYear(upcoming.nextDueAt)
                : null
              return (
                <Stack spacing={1.25}>
                  <Box>
                    <Typography component="h3" variant="h6">
                      Upcoming recalls
                    </Typography>
                    <Typography variant="body2" color="text.secondary">
                      {upcoming.nextDueAt
                        ? `Next recall ${formatRelativeRecallTime(upcoming.nextDueAt)} (${nextDateLabel}) · 7-day UTC forecast`
                        : 'No upcoming recalls scheduled yet.'}
                    </Typography>
                  </Box>
                  <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
                    <Chip
                      size="small"
                      variant="outlined"
                      label={`Next 24h: ${upcoming.dueWithin24HoursCount}`}
                      sx={{ fontVariantNumeric: 'tabular-nums' }}
                    />
                    <Chip
                      size="small"
                      variant="outlined"
                      label={`Next 7 days: ${upcoming.dueWithin7DaysCount}`}
                      sx={{ fontVariantNumeric: 'tabular-nums' }}
                    />
                    <Chip
                      size="small"
                      variant="outlined"
                      label={`Next 30 days: ${upcoming.dueWithin30DaysCount}`}
                      sx={{ fontVariantNumeric: 'tabular-nums' }}
                    />
                  </Stack>
                  {!hasUpcoming ? (
                    <Box
                      sx={{
                        px: 2,
                        py: 1.75,
                        border: 1,
                        borderColor: 'divider',
                        borderRadius: 2,
                        bgcolor: 'background.default',
                      }}
                    >
                      <Typography variant="body2" color="text.secondary">
                        No future recalls scheduled. Capture notes or complete a recall session to build your FSRS schedule.
                      </Typography>
                    </Box>
                  ) : (
                    <Stack
                      divider={<Divider />}
                      sx={{
                        border: 1,
                        borderColor: 'divider',
                        borderRadius: 2,
                        bgcolor: 'background.default',
                      }}
                    >
                      {daily.map((day, index) => {
                        const dayLabel =
                          index === 0
                            ? 'Today'
                            : index === 1
                              ? 'Tomorrow'
                              : formatScheduleDate(`${day.date}T00:00:00Z`, { timeZone: 'UTC' })
                        const barValue = day.count === 0 ? 0 : Math.round((day.count / maxDayCount) * 100)
                        return (
                          <Stack
                            key={day.date}
                            direction="row"
                            spacing={1.5}
                            sx={{ px: 2, py: 1.25, alignItems: 'center' }}
                          >
                            <Typography variant="body2" sx={{ fontWeight: 550, minWidth: 88, flexShrink: 0 }}>
                              {dayLabel}
                            </Typography>
                            <LinearProgress
                              variant="determinate"
                              value={barValue}
                              aria-label={`${day.date} upcoming recalls`}
                              sx={{
                                flex: 1,
                                height: 6,
                                borderRadius: 999,
                                bgcolor: (theme) => alpha(theme.palette.text.primary, 0.08),
                              }}
                            />
                            <Typography
                              variant="body2"
                              color={day.count === 0 ? 'text.secondary' : 'text.primary'}
                              sx={{ fontWeight: 600, fontVariantNumeric: 'tabular-nums', minWidth: 56, textAlign: 'right' }}
                            >
                              {day.count} {day.count === 1 ? 'item' : 'items'}
                            </Typography>
                          </Stack>
                        )
                      })}
                    </Stack>
                  )}
                </Stack>
              )
            })()}

            <Stack spacing={1.25}>
              <Box>
                <Typography component="h3" variant="h6">
                  Review accuracy by week
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  Evaluator correctness across weekly reviews.
                </Typography>
              </Box>
              <Stack
                divider={<Divider />}
                sx={{
                  border: 1,
                  borderColor: 'divider',
                  borderRadius: 2,
                  bgcolor: 'background.default',
                }}
              >
                {progress.weeklyAccuracy.map((week) => {
                  const percent = week.accuracy === null ? null : Math.round(week.accuracy * 100)
                  return (
                    <Stack key={week.weekStart} spacing={1} sx={{ px: 2, py: 1.5 }}>
                      <Stack
                        direction="row"
                        spacing={1.5}
                        sx={{ alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap' }}
                      >
                        <Typography variant="body2" sx={{ fontWeight: 600 }}>
                          Week of {week.weekStart}
                        </Typography>
                        <Typography
                          variant="body2"
                          color={percent === null ? 'text.secondary' : 'text.primary'}
                          sx={{ fontWeight: 600, fontVariantNumeric: 'tabular-nums' }}
                        >
                          {percent === null ? 'No evaluated reviews' : `${percent}%`}
                        </Typography>
                      </Stack>
                      <LinearProgress
                        variant="determinate"
                        value={percent ?? 0}
                        aria-label={`Week of ${week.weekStart} accuracy`}
                        sx={{
                          height: 6,
                          borderRadius: 999,
                          bgcolor: (theme) => alpha(theme.palette.text.primary, 0.08),
                        }}
                      />
                      <Typography variant="caption" color="text.secondary">
                        {percent === null
                          ? `${week.reviewedCount} reviewed`
                          : `${week.correctCount} of ${week.evaluatedCount} evaluated · ${week.reviewedCount} reviewed`}
                      </Typography>
                    </Stack>
                  )
                })}
              </Stack>
            </Stack>

            <Stack spacing={1.25}>
              <Box>
                <Typography component="h3" variant="h6">
                  Frequently missed concepts
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  Concepts rated Again in the last 30 days.
                </Typography>
              </Box>
              {progress.missedConcepts.length === 0 ? (
                <Box
                  sx={{
                    px: 2,
                    py: 1.75,
                    border: 1,
                    borderColor: 'divider',
                    borderRadius: 2,
                    bgcolor: 'background.default',
                  }}
                >
                  <Typography variant="body2" color="text.secondary">
                    No concepts rated Again in the last 30 days.
                  </Typography>
                </Box>
              ) : (
                <Stack
                  divider={<Divider />}
                  sx={{
                    border: 1,
                    borderColor: 'divider',
                    borderRadius: 2,
                    bgcolor: 'background.default',
                  }}
                >
                  {progress.missedConcepts.map((concept) => (
                    <Stack
                      key={concept.conceptId}
                      direction="row"
                      spacing={1.5}
                      sx={{
                        px: 2,
                        py: 1.5,
                        alignItems: 'center',
                        justifyContent: 'space-between',
                      }}
                    >
                      <Typography variant="body2" sx={{ fontWeight: 550, minWidth: 0 }}>
                        {concept.name}
                      </Typography>
                      <Chip
                        size="small"
                        color="warning"
                        variant="outlined"
                        label={`Again ×${concept.againCount}`}
                        sx={{ flexShrink: 0 }}
                      />
                    </Stack>
                  ))}
                </Stack>
              )}
            </Stack>
          </Stack>
        ))}
      </Stack>
    </Box>
  )
}
