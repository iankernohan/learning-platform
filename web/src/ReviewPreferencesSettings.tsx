import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { Alert, Box, Button, Stack, TextField, Typography } from '@mui/material'
import { getReviewPreferences, updateReviewPreferences } from './reviewPreferences'
import type { ReviewPreferences } from './reviewPreferences'

interface PreferenceForm {
  targetDurationMinutes: string
  maximumDueItemsPerSession: string
  maximumNewItemsPerUtcDay: string
  desiredRetentionPercent: string
}

const defaults: PreferenceForm = {
  targetDurationMinutes: '10',
  maximumDueItemsPerSession: '20',
  maximumNewItemsPerUtcDay: '5',
  desiredRetentionPercent: '90',
}

function toForm(preferences: ReviewPreferences): PreferenceForm {
  return {
    targetDurationMinutes: String(preferences.targetDurationMinutes),
    maximumDueItemsPerSession: String(preferences.maximumDueItemsPerSession),
    maximumNewItemsPerUtcDay: String(preferences.maximumNewItemsPerUtcDay),
    desiredRetentionPercent: String(preferences.desiredRetention * 100),
  }
}

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

export function ReviewPreferencesSettings({ token }: { token: string }) {
  const [values, setValues] = useState(defaults)
  const [loading, setLoading] = useState(true)
  const [loaded, setLoaded] = useState(false)
  const [saving, setSaving] = useState(false)
  const [loadError, setLoadError] = useState('')
  const [saveError, setSaveError] = useState('')
  const [success, setSuccess] = useState('')
  const dirty = useRef(false)

  useEffect(() => {
    let active = true
    getReviewPreferences(token)
      .then((preferences) => {
        if (!active) return
        setLoaded(true)
        setLoadError('')
        if (!dirty.current) setValues(toForm(preferences))
      })
      .catch((error: unknown) => {
        if (active) setLoadError(message(error))
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => { active = false }
  }, [token])

  function retryLoad() {
    setLoading(true)
    setLoadError('')
    getReviewPreferences(token)
      .then((preferences) => {
        setLoaded(true)
        if (!dirty.current) setValues(toForm(preferences))
      })
      .catch((error: unknown) => setLoadError(message(error)))
      .finally(() => setLoading(false))
  }

  function edit(field: keyof PreferenceForm, value: string) {
    dirty.current = true
    setValues((current) => ({ ...current, [field]: value }))
    setSaveError('')
    setSuccess('')
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setSaveError('')
    setSuccess('')
    const preferences = {
      targetDurationMinutes: Number(values.targetDurationMinutes),
      maximumDueItemsPerSession: Number(values.maximumDueItemsPerSession),
      maximumNewItemsPerUtcDay: Number(values.maximumNewItemsPerUtcDay),
      desiredRetention: Number(values.desiredRetentionPercent) / 100,
    }
    if (Object.values(preferences).some((value) => !Number.isFinite(value))) {
      setSaveError('Enter a number for each review preference.')
      return
    }

    setSaving(true)
    try {
      const saved = await updateReviewPreferences(token, preferences)
      setValues(toForm(saved))
      dirty.current = false
      setLoaded(true)
      setSuccess('Review preferences saved.')
    } catch (error) {
      setSaveError(message(error))
    } finally {
      setSaving(false)
    }
  }

  return (
    <Box component="form" onSubmit={(event: FormEvent) => void submit(event)}>
      <Stack spacing={2} sx={{ mt: 3, maxWidth: 480 }}>
        <Typography component="h2" variant="h5">Review settings</Typography>
        {loadError && <Alert severity="error">
          Could not load review preferences: {loadError}
          <Button onClick={retryLoad} disabled={loading}>Retry loading</Button>
        </Alert>}
        {saveError && <Alert severity="error">{saveError}</Alert>}
        {success && <Alert severity="success">{success}</Alert>}
        <TextField
          label="Target session duration (minutes)"
          type="number"
          required
          disabled={loading || saving}
          value={values.targetDurationMinutes}
          onChange={(event) => edit('targetDurationMinutes', event.target.value)}
        />
        <TextField
          label="Maximum due items per session"
          type="number"
          required
          disabled={loading || saving}
          value={values.maximumDueItemsPerSession}
          onChange={(event) => edit('maximumDueItemsPerSession', event.target.value)}
        />
        <TextField
          label="Maximum new items per UTC day"
          type="number"
          required
          disabled={loading || saving}
          value={values.maximumNewItemsPerUtcDay}
          onChange={(event) => edit('maximumNewItemsPerUtcDay', event.target.value)}
        />
        <TextField
          label="Desired retention (percent)"
          type="number"
          required
          disabled={loading || saving}
          value={values.desiredRetentionPercent}
          onChange={(event) => edit('desiredRetentionPercent', event.target.value)}
        />
        {!loaded && loadError && (
          <Typography role="status">Edits are kept. Reload preferences successfully before saving.</Typography>
        )}
        <Box>
          <Button type="submit" variant="contained" disabled={loading || saving || !loaded}>
            {saving ? 'Saving…' : 'Save review settings'}
          </Button>
        </Box>
      </Stack>
    </Box>
  )
}
