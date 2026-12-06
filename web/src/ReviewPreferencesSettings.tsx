import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { Alert, Box, Button, Divider, FormControlLabel, Stack, Switch, TextField, Typography } from '@mui/material'
import { getReviewPreferences, updateReviewPreferences } from './reviewPreferences'
import type { ReviewPreferences } from './reviewPreferences'

interface PreferenceForm {
  targetDurationMinutes: string
  maximumDueItemsPerSession: string
  maximumNewItemsPerUtcDay: string
  desiredRetentionPercent: string
  emailRemindersEnabled: boolean
  reminderEmail: string
  reminderTimeZone: string
  reminderHourLocal: string
}

function detectedTimeZone(): string {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC'
  } catch {
    return 'UTC'
  }
}

const defaults: PreferenceForm = {
  targetDurationMinutes: '10',
  maximumDueItemsPerSession: '20',
  maximumNewItemsPerUtcDay: '5',
  desiredRetentionPercent: '90',
  emailRemindersEnabled: false,
  reminderEmail: '',
  reminderTimeZone: 'UTC',
  reminderHourLocal: '9',
}

function toForm(preferences: ReviewPreferences): PreferenceForm {
  return {
    targetDurationMinutes: String(preferences.targetDurationMinutes),
    maximumDueItemsPerSession: String(preferences.maximumDueItemsPerSession),
    maximumNewItemsPerUtcDay: String(preferences.maximumNewItemsPerUtcDay),
    desiredRetentionPercent: String(preferences.desiredRetention * 100),
    emailRemindersEnabled: Boolean(preferences.emailRemindersEnabled),
    reminderEmail: preferences.reminderEmail ?? '',
    reminderTimeZone: preferences.reminderTimeZone || 'UTC',
    reminderHourLocal: String(preferences.reminderHourLocal ?? 9),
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
  const browserTimeZone = detectedTimeZone()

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

  function edit<K extends keyof PreferenceForm>(field: K, value: PreferenceForm[K]) {
    dirty.current = true
    setValues((current) => ({ ...current, [field]: value }))
    setSaveError('')
    setSuccess('')
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setSaveError('')
    setSuccess('')

    const numericValues = [
      Number(values.targetDurationMinutes),
      Number(values.maximumDueItemsPerSession),
      Number(values.maximumNewItemsPerUtcDay),
      Number(values.desiredRetentionPercent) / 100,
      Number(values.reminderHourLocal),
    ]
    if (numericValues.some((value) => !Number.isFinite(value))) {
      setSaveError('Enter a number for each numeric review preference.')
      return
    }

    const trimmedEmail = values.reminderEmail.trim()
    if (values.emailRemindersEnabled && !trimmedEmail) {
      setSaveError('Enter a reminder email address when daily email reminders are enabled.')
      return
    }

    const preferences: ReviewPreferences = {
      targetDurationMinutes: numericValues[0],
      maximumDueItemsPerSession: numericValues[1],
      maximumNewItemsPerUtcDay: numericValues[2],
      desiredRetention: numericValues[3],
      emailRemindersEnabled: values.emailRemindersEnabled,
      reminderEmail: trimmedEmail || null,
      reminderTimeZone: values.reminderTimeZone.trim() || 'UTC',
      reminderHourLocal: numericValues[4],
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
    <Box component="form" noValidate onSubmit={(event: FormEvent) => void submit(event)}>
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
        <Divider sx={{ my: 1 }} />
        <Typography component="h3" variant="h6">Daily email reminders</Typography>
        <Typography variant="body2" color="text.secondary">
          Receive a daily email digest when reviews are due. Emails include only due counts, topic titles, and a link into review—never your notes or answers.
        </Typography>
        <FormControlLabel
          control={
            <Switch
              checked={values.emailRemindersEnabled}
              disabled={loading || saving}
              onChange={(event) => edit('emailRemindersEnabled', event.target.checked)}
            />
          }
          label="Enable daily email digest"
        />
        <TextField
          label="Reminder email address"
          type="email"
          disabled={loading || saving}
          required={values.emailRemindersEnabled}
          value={values.reminderEmail}
          onChange={(event) => edit('reminderEmail', event.target.value)}
        />
        <TextField
          label="Reminder timezone"
          type="text"
          required
          disabled={loading || saving}
          value={values.reminderTimeZone}
          helperText={`IANA timezone (e.g., UTC or ${browserTimeZone})`}
          onChange={(event) => edit('reminderTimeZone', event.target.value)}
        />
        <TextField
          label="Preferred reminder hour (0–23, local time)"
          type="number"
          required
          disabled={loading || saving}
          slotProps={{ htmlInput: { min: 0, max: 23 } }}
          value={values.reminderHourLocal}
          onChange={(event) => edit('reminderHourLocal', event.target.value)}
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
