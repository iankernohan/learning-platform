import { useEffect, useState } from 'react'
import { Alert, Box, Button, List, ListItem, Stack, Typography } from '@mui/material'
import { getProgressDashboard } from './progress'
import type { ProgressDashboard as Progress } from './progress'

function isEmpty(progress: Progress) {
  const { counts } = progress
  return counts.sources === 0 && counts.concepts.total === 0 && counts.activeRetrievalItems === 0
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
    <Box component="section" aria-label="Learning progress" sx={{ mt: 3 }}>
      <Typography component="h2" variant="h5">Learning progress</Typography>
      {loading && <Typography role="status">Loading progress…</Typography>}
      {error && <Alert severity="error">
        Could not load progress: {error}
        <Button onClick={retry} disabled={loading}>Retry loading progress</Button>
      </Alert>}
      {!loading && !error && progress && (isEmpty(progress)
        ? <Typography>No learning activity yet. Capture a source to start building progress.</Typography>
        : <Stack spacing={1}>
          <Typography>Sources: {progress.counts.sources}</Typography>
          <Typography>
            Concepts: {progress.counts.concepts.total} ({progress.counts.concepts.accepted} accepted,{' '}
            {progress.counts.concepts.needsReview} need review)
          </Typography>
          <Typography>Active retrieval items: {progress.counts.activeRetrievalItems}</Typography>
          <Typography>
            Due now: {progress.counts.due.due} ({progress.counts.due.overdue} overdue)
          </Typography>
          <Typography component="h3" variant="h6">Review accuracy by week (evaluator correctness)</Typography>
          <List dense disablePadding>
            {progress.weeklyAccuracy.map((week) => (
              <ListItem key={week.weekStart} disableGutters>
                Week of {week.weekStart}:{' '}
                {week.accuracy === null
                  ? `No evaluated reviews (${week.reviewedCount} reviewed)`
                  : `${Math.round(week.accuracy * 100)}% (${week.correctCount} of ${week.evaluatedCount} evaluated, ${week.reviewedCount} reviewed)`}
              </ListItem>
            ))}
          </List>
          <Typography component="h3" variant="h6">Frequently missed concepts (last 30 days)</Typography>
          {progress.missedConcepts.length === 0
            ? <Typography>No concepts rated Again in the last 30 days.</Typography>
            : <List dense disablePadding>
              {progress.missedConcepts.map((concept) => (
                <ListItem key={concept.conceptId} disableGutters>
                  {concept.name}: rated Again {concept.againCount} {concept.againCount === 1 ? 'time' : 'times'}
                </ListItem>
              ))}
            </List>}
        </Stack>)}
    </Box>
  )
}
