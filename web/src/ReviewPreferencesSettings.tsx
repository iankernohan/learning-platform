import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { Alert, Box, Button, Divider, FormControlLabel, Paper, Stack, Switch, TextField, Typography } from '@mui/material'
import {
  clearStoredPushSubscriptionId,
  deletePushSubscription,
  detectPushEnvironment,
  extractPushSubscriptionPayload,
  getPushSubscriptionConfig,
  getStoredPushSubscriptionId,
  inferDeviceLabel,
  listPushSubscriptions,
  setStoredPushSubscriptionId,
  upsertPushSubscription,
  urlBase64ToUint8Array,
} from './pushNotifications'
import type { PushSubscriptionConfig, PushSubscriptionSummary } from './pushNotifications'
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
  pushRemindersEnabled: boolean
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
  pushRemindersEnabled: false,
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
    pushRemindersEnabled: Boolean(preferences.pushRemindersEnabled),
  }
}

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

function safeEndpointHost(endpoint: string): string | null {
  try {
    return new URL(endpoint).host
  } catch {
    return null
  }
}

function formatShortDate(iso: string): string {
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) return iso
  return date.toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' })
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

  const pushEnv = detectPushEnvironment()
  const [pushPermission, setPushPermission] = useState<NotificationPermission | 'unsupported'>(pushEnv.permission)
  const [pushConfig, setPushConfig] = useState<PushSubscriptionConfig | null>(null)
  const [pushDevices, setPushDevices] = useState<PushSubscriptionSummary[]>([])
  const [pushLoading, setPushLoading] = useState(true)
  const [pushBusy, setPushBusy] = useState(false)
  const [removingDeviceId, setRemovingDeviceId] = useState<string | null>(null)
  const [localSubscription, setLocalSubscription] = useState<PushSubscription | null>(null)
  const [currentDeviceId, setCurrentDeviceId] = useState<string | null>(null)
  const [pushError, setPushError] = useState('')
  const [pushSuccess, setPushSuccess] = useState('')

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

  useEffect(() => {
    let active = true
    const env = detectPushEnvironment()

    Promise.all([
      getPushSubscriptionConfig(token),
      listPushSubscriptions(token),
    ])
      .then(([config, devices]) => {
        if (!active) return
        setPushError('')
        setPushPermission(env.permission)
        setPushConfig(config)
        setPushDevices(devices)
        setPushLoading(false)

        if (env.supported && typeof navigator !== 'undefined' && 'serviceWorker' in navigator) {
          const resolveRegistration =
            typeof navigator.serviceWorker.getRegistration === 'function'
              ? navigator.serviceWorker.getRegistration()
              : navigator.serviceWorker.ready

          resolveRegistration
            .then((registration) => registration?.pushManager?.getSubscription() ?? null)
            .then((existingSub) => {
              if (!active) return
              setLocalSubscription(existingSub ?? null)
              if (existingSub) {
                const storedId = getStoredPushSubscriptionId()
                if (storedId && devices.some((d) => d.id === storedId)) {
                  setCurrentDeviceId(storedId)
                  return
                }
                const host = safeEndpointHost(existingSub.endpoint)
                const matched = host ? devices.filter((d) => d.endpointHost === host) : []
                if (matched.length === 1) {
                  setCurrentDeviceId(matched[0].id)
                }
              }
            })
            .catch(() => {
              // Service worker may not be active in all environments.
            })
        }
      })
      .catch((error: unknown) => {
        if (active) {
          setPushError(message(error))
          setPushLoading(false)
        }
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

  async function handleEnablePushOnDevice() {
    setPushError('')
    setPushSuccess('')

    if (typeof Notification === 'undefined' || typeof Notification.requestPermission !== 'function') {
      setPushError('This browser does not support Web Push notifications.')
      return
    }

    // iOS Safari requires Notification.requestPermission() directly inside the user click handler.
    let permission: NotificationPermission
    try {
      permission = await Notification.requestPermission()
    } catch (error) {
      setPushError(message(error))
      return
    }

    setPushPermission(permission)
    if (permission !== 'granted') {
      if (permission === 'default') {
        setPushError('Notification permission was dismissed. Click "Enable push on this device" to try again.')
      }
      return
    }

    if (!pushConfig?.enabled || !pushConfig.vapidPublicKey) {
      setPushError('Push notifications are currently disabled on the server.')
      return
    }

    setPushBusy(true)
    try {
      const registration = await navigator.serviceWorker.ready
      let subscription = await registration.pushManager.getSubscription()
      if (!subscription) {
        const applicationServerKey = urlBase64ToUint8Array(pushConfig.vapidPublicKey)
        subscription = await registration.pushManager.subscribe({
          userVisibleOnly: true,
          applicationServerKey,
        })
      }

      const payload = extractPushSubscriptionPayload(subscription, inferDeviceLabel())
      const saved = await upsertPushSubscription(token, payload)
      setLocalSubscription(subscription)
      setCurrentDeviceId(saved.id)
      setStoredPushSubscriptionId(saved.id)
      setPushDevices((current) => {
        const filtered = current.filter((item) => item.id !== saved.id)
        return [saved, ...filtered]
      })
      setPushSuccess('Push notifications enabled on this device.')
    } catch (error) {
      setPushError(message(error))
    } finally {
      setPushBusy(false)
    }
  }

  async function handleDisablePushOnDevice() {
    setPushError('')
    setPushSuccess('')
    setPushBusy(true)
    try {
      let subscription = localSubscription
      if (!subscription && typeof navigator !== 'undefined' && 'serviceWorker' in navigator) {
        const registration =
          typeof navigator.serviceWorker.getRegistration === 'function'
            ? await navigator.serviceWorker.getRegistration()
            : await navigator.serviceWorker.ready
        subscription = (await registration?.pushManager?.getSubscription()) ?? null
      }

      const storedId = getStoredPushSubscriptionId()
      const targetId =
        currentDeviceId ??
        (storedId && pushDevices.some((d) => d.id === storedId) ? storedId : null) ??
        (subscription
          ? (() => {
              const host = safeEndpointHost(subscription.endpoint)
              const matched = host ? pushDevices.filter((d) => d.endpointHost === host) : []
              return matched.length === 1 ? matched[0].id : null
            })()
          : null)

      if (subscription) {
        await subscription.unsubscribe()
      }

      if (targetId) {
        await deletePushSubscription(token, targetId)
        setPushDevices((current) => current.filter((item) => item.id !== targetId))
        setPushSuccess('Push notifications disabled on this device.')
      } else {
        setPushSuccess(
          'Push notifications were disabled on this browser, but multiple registered devices share this push service. Remove the matching device from the list below if needed.',
        )
      }

      clearStoredPushSubscriptionId()
      setLocalSubscription(null)
      setCurrentDeviceId(null)
    } catch (error) {
      setPushError(message(error))
    } finally {
      setPushBusy(false)
    }
  }

  async function handleRemoveDevice(id: string) {
    setPushError('')
    setPushSuccess('')
    setRemovingDeviceId(id)
    try {
      await deletePushSubscription(token, id)
      setPushDevices((current) => current.filter((item) => item.id !== id))
      if (id === currentDeviceId || id === getStoredPushSubscriptionId()) {
        if (localSubscription) {
          await localSubscription.unsubscribe().catch(() => undefined)
        }
        clearStoredPushSubscriptionId()
        setLocalSubscription(null)
        setCurrentDeviceId(null)
      }
      setPushSuccess('Registered device removed.')
    } catch (error) {
      setPushError(message(error))
    } finally {
      setRemovingDeviceId(null)
    }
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
      setSaveError('Enter a reminder email address when email recall reminders are enabled.')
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
      pushRemindersEnabled: values.pushRemindersEnabled,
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

  const backendPushDisabled = pushConfig !== null && !pushConfig.enabled
  const canSubscribeDevice =
    pushEnv.supported &&
    pushPermission !== 'denied' &&
    pushConfig?.enabled === true &&
    Boolean(pushConfig.vapidPublicKey) &&
    !pushLoading &&
    !pushBusy

  return (
    <Box component="form" noValidate onSubmit={(event: FormEvent) => void submit(event)}>
      <Stack spacing={2.5}>
        <Paper
          component="section"
          variant="outlined"
          aria-labelledby="review-session-settings-heading"
          sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}
        >
          <Stack spacing={2.5}>
            <Box>
              <Typography id="review-session-settings-heading" component="h2" variant="h5">
                Review session
              </Typography>
              <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
                Configure workload limits, new-item caps, and FSRS target retention.
              </Typography>
            </Box>

            {loadError && (
              <Alert
                severity="error"
                action={
                  <Button
                    color="inherit"
                    size="small"
                    sx={{ minHeight: 44, whiteSpace: 'nowrap' }}
                    onClick={retryLoad}
                    disabled={loading}
                  >
                    Retry loading
                  </Button>
                }
                sx={{ alignItems: 'center' }}
              >
                Could not load review preferences: {loadError}
              </Alert>
            )}
            {saveError && <Alert severity="error">{saveError}</Alert>}
            {success && <Alert severity="success">{success}</Alert>}

            <Box
              sx={{
                display: 'grid',
                gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, minmax(0, 1fr))' },
                gap: 2,
              }}
            >
              <TextField
                label="Target session duration (minutes)"
                type="number"
                required
                fullWidth
                disabled={loading || saving}
                value={values.targetDurationMinutes}
                onChange={(event) => edit('targetDurationMinutes', event.target.value)}
              />
              <TextField
                label="Maximum due items per session"
                type="number"
                required
                fullWidth
                disabled={loading || saving}
                value={values.maximumDueItemsPerSession}
                onChange={(event) => edit('maximumDueItemsPerSession', event.target.value)}
              />
              <TextField
                label="Maximum new items per UTC day"
                type="number"
                required
                fullWidth
                disabled={loading || saving}
                value={values.maximumNewItemsPerUtcDay}
                onChange={(event) => edit('maximumNewItemsPerUtcDay', event.target.value)}
              />
              <TextField
                label="Desired retention (percent)"
                type="number"
                required
                fullWidth
                disabled={loading || saving}
                value={values.desiredRetentionPercent}
                onChange={(event) => edit('desiredRetentionPercent', event.target.value)}
              />
            </Box>
          </Stack>
        </Paper>

        <Paper
          component="section"
          variant="outlined"
          aria-labelledby="reminders-settings-heading"
          sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}
        >
          <Stack spacing={2.5}>
            <Box>
              <Typography id="reminders-settings-heading" component="h2" variant="h5">
                Reminders
              </Typography>
              <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
                Opt in to privacy-safe email and Web Push reminders sent only when FSRS schedules items for recall.
              </Typography>
            </Box>

            <Stack spacing={2}>
              <Box>
                <Typography component="h3" variant="h6">Email recall reminders</Typography>
                <Typography variant="body2" color="text.secondary" sx={{ mt: 0.25 }}>
                  Receive an email only when FSRS schedules items for recall, starting after your preferred local hour. Emails include only due counts, topic titles, and a link into review—never your notes or answers.
                </Typography>
              </Box>
              <FormControlLabel
                sx={{ minHeight: 44, alignSelf: 'flex-start', ml: -0.5 }}
                control={
                  <Switch
                    checked={values.emailRemindersEnabled}
                    disabled={loading || saving}
                    onChange={(event) => edit('emailRemindersEnabled', event.target.checked)}
                  />
                }
                label="Enable email recall reminders"
              />
              <TextField
                label="Reminder email address"
                type="email"
                fullWidth
                disabled={loading || saving}
                required={values.emailRemindersEnabled}
                value={values.reminderEmail}
                onChange={(event) => edit('reminderEmail', event.target.value)}
              />
              <Box
                sx={{
                  display: 'grid',
                  gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, minmax(0, 1fr))' },
                  gap: 2,
                }}
              >
                <TextField
                  label="Reminder timezone"
                  type="text"
                  required
                  fullWidth
                  disabled={loading || saving}
                  value={values.reminderTimeZone}
                  helperText={`IANA timezone for email and push reminders (e.g., UTC or ${browserTimeZone})`}
                  onChange={(event) => edit('reminderTimeZone', event.target.value)}
                />
                <TextField
                  label="Preferred reminder hour (0–23, local time)"
                  type="number"
                  required
                  fullWidth
                  disabled={loading || saving}
                  slotProps={{ htmlInput: { min: 0, max: 23 } }}
                  value={values.reminderHourLocal}
                  onChange={(event) => edit('reminderHourLocal', event.target.value)}
                />
              </Box>
            </Stack>

            <Divider />

            <Stack spacing={2}>
              <Box>
                <Typography component="h3" variant="h6">Push notifications</Typography>
                <Typography variant="body2" color="text.secondary" sx={{ mt: 0.25 }}>
                  Receive Web Push reminders on your registered devices only when FSRS schedules items for recall, starting after your preferred local hour. Notifications include only due counts and a link into review—never your notes or answers.
                </Typography>
              </Box>
              <FormControlLabel
                sx={{ minHeight: 44, alignSelf: 'flex-start', ml: -0.5 }}
                control={
                  <Switch
                    checked={values.pushRemindersEnabled}
                    disabled={loading || saving}
                    onChange={(event) => edit('pushRemindersEnabled', event.target.checked)}
                  />
                }
                label="Enable push notifications"
              />

              {pushError && <Alert severity="error">{pushError}</Alert>}
              {pushSuccess && <Alert severity="success">{pushSuccess}</Alert>}

              {backendPushDisabled && (
                <Alert severity="info">
                  Push notifications are currently disabled on the server.
                </Alert>
              )}

              {pushEnv.isIosNonStandalone && (
                <Alert severity="info">
                  On iPhone/iPad, tap Share → Add to Home Screen, then reopen the app from your Home Screen to enable push notifications.
                </Alert>
              )}

              {!pushEnv.isIosNonStandalone && !pushEnv.supported && (
                <Alert severity="info">
                  This browser does not support Web Push notifications.
                </Alert>
              )}

              {pushEnv.supported && pushPermission === 'denied' && (
                <Alert severity="warning">
                  Notifications are blocked in your browser or iOS Settings. Allow notifications for this site to enable push reminders on this device.
                </Alert>
              )}

              <Box>
                {localSubscription ? (
                  <Button
                    type="button"
                    variant="outlined"
                    color="secondary"
                    sx={{ minHeight: 44 }}
                    disabled={pushBusy || pushLoading}
                    onClick={() => void handleDisablePushOnDevice()}
                  >
                    {pushBusy ? 'Updating…' : 'Disable push on this device'}
                  </Button>
                ) : (
                  <Button
                    type="button"
                    variant="outlined"
                    sx={{ minHeight: 44 }}
                    disabled={!canSubscribeDevice}
                    onClick={() => void handleEnablePushOnDevice()}
                  >
                    {pushBusy ? 'Enabling…' : 'Enable push on this device'}
                  </Button>
                )}
              </Box>

              {pushDevices.length > 0 && (
                <Stack spacing={1}>
                  <Typography variant="body2" color="text.secondary" sx={{ fontWeight: 550 }}>
                    Registered devices
                  </Typography>
                  {pushDevices.map((device) => {
                    const title = device.deviceLabel || device.endpointHost
                    const details = [
                      device.deviceLabel ? device.endpointHost : null,
                      `Added ${formatShortDate(device.createdAt)}`,
                      device.lastUsedAt ? `Last used ${formatShortDate(device.lastUsedAt)}` : null,
                    ]
                      .filter(Boolean)
                      .join(' · ')

                    return (
                      <Box
                        key={device.id}
                        sx={{
                          display: 'flex',
                          alignItems: 'center',
                          justifyContent: 'space-between',
                          gap: 1.5,
                          px: 1.5,
                          py: 1,
                          border: 1,
                          borderColor: 'divider',
                          borderRadius: 1.5,
                          bgcolor: 'background.default',
                        }}
                      >
                        <Box sx={{ minWidth: 0 }}>
                          <Typography variant="body2" sx={{ fontWeight: 550 }} noWrap>
                            {title}
                          </Typography>
                          <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }} noWrap>
                            {details}
                          </Typography>
                        </Box>
                        <Button
                          type="button"
                          size="small"
                          color="secondary"
                          sx={{ minHeight: 44, flexShrink: 0 }}
                          aria-label={`Remove ${title}`}
                          disabled={removingDeviceId === device.id || pushBusy}
                          onClick={() => void handleRemoveDevice(device.id)}
                        >
                          {removingDeviceId === device.id ? 'Removing…' : 'Remove'}
                        </Button>
                      </Box>
                    )
                  })}
                </Stack>
              )}
            </Stack>

            <Divider />

            {!loaded && loadError && (
              <Typography role="status" variant="body2" color="text.secondary">
                Edits are kept. Reload preferences successfully before saving.
              </Typography>
            )}
            <Box>
              <Button
                type="submit"
                variant="contained"
                sx={{ minHeight: 44, width: { xs: '100%', sm: 'auto' } }}
                disabled={loading || saving || !loaded}
              >
                {saving ? 'Saving…' : 'Save review settings'}
              </Button>
            </Box>
          </Stack>
        </Paper>
      </Stack>
    </Box>
  )
}
