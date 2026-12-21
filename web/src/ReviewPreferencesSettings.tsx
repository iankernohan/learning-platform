import { useEffect, useMemo, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Collapse,
  Divider,
  FormControlLabel,
  MenuItem,
  Skeleton,
  Stack,
  Switch,
  TextField,
  Typography,
} from '@mui/material'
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
import { useSingleKeyShortcutsEnabled, writeSingleKeyShortcutsEnabled } from './keyboardShortcuts'
import { SectionPaper } from './SectionPaper'

interface SessionForm {
  targetDurationMinutes: string
  maximumDueItemsPerSession: string
  maximumNewItemsPerUtcDay: string
  desiredRetentionPercent: string
}

interface RemindersForm {
  emailRemindersEnabled: boolean
  reminderEmail: string
  reminderTimeZone: string
  reminderHourLocal: string
  pushRemindersEnabled: boolean
}

const TARGET_DURATION_MIN = 1
const TARGET_DURATION_MAX = 120
const MAX_DUE_MIN = 1
const MAX_DUE_MAX = 100
const MAX_NEW_MIN = 0
const MAX_NEW_MAX = 50
const RETENTION_PERCENT_MIN = 70
const RETENTION_PERCENT_MAX = 99
const REMINDER_HOUR_MIN = 0
const REMINDER_HOUR_MAX = 23

const FALLBACK_TIME_ZONES = [
  'UTC',
  'America/New_York',
  'America/Chicago',
  'America/Denver',
  'America/Los_Angeles',
  'America/Toronto',
  'America/Sao_Paulo',
  'Europe/London',
  'Europe/Dublin',
  'Europe/Paris',
  'Europe/Berlin',
  'Europe/Amsterdam',
  'Europe/Madrid',
  'Asia/Dubai',
  'Asia/Kolkata',
  'Asia/Singapore',
  'Asia/Tokyo',
  'Asia/Seoul',
  'Australia/Sydney',
  'Pacific/Auckland',
]

function detectedTimeZone(): string {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC'
  } catch {
    return 'UTC'
  }
}

function getSupportedTimeZones(extraZones: string[]): string[] {
  let zones: string[] = FALLBACK_TIME_ZONES
  try {
    if (typeof Intl !== 'undefined' && typeof Intl.supportedValuesOf === 'function') {
      const supported = Intl.supportedValuesOf('timeZone')
      if (supported.length > 0) {
        zones = supported
      }
    }
  } catch {
    zones = FALLBACK_TIME_ZONES
  }

  const unique = new Set<string>(['UTC', ...zones])
  for (const zone of extraZones) {
    const trimmed = zone.trim()
    if (trimmed) unique.add(trimmed)
  }
  return Array.from(unique)
}

function formatReminderHour(hour: number): string {
  if (hour === 0) return '12:00 AM'
  if (hour < 12) return `${hour}:00 AM`
  if (hour === 12) return '12:00 PM'
  return `${hour - 12}:00 PM`
}

const REMINDER_HOURS = Array.from({ length: 24 }, (_, hour) => ({
  value: String(hour),
  label: formatReminderHour(hour),
}))

const defaultSessionForm: SessionForm = {
  targetDurationMinutes: '10',
  maximumDueItemsPerSession: '20',
  maximumNewItemsPerUtcDay: '5',
  desiredRetentionPercent: '90',
}

const defaultRemindersForm: RemindersForm = {
  emailRemindersEnabled: false,
  reminderEmail: '',
  reminderTimeZone: 'UTC',
  reminderHourLocal: '9',
  pushRemindersEnabled: false,
}

function toSessionForm(preferences: ReviewPreferences): SessionForm {
  return {
    targetDurationMinutes: String(preferences.targetDurationMinutes),
    maximumDueItemsPerSession: String(preferences.maximumDueItemsPerSession),
    maximumNewItemsPerUtcDay: String(preferences.maximumNewItemsPerUtcDay),
    desiredRetentionPercent: String(Math.round(preferences.desiredRetention * 10000) / 100),
  }
}

function toRemindersForm(preferences: ReviewPreferences): RemindersForm {
  return {
    emailRemindersEnabled: Boolean(preferences.emailRemindersEnabled),
    reminderEmail: preferences.reminderEmail ?? '',
    reminderTimeZone: preferences.reminderTimeZone || 'UTC',
    reminderHourLocal: String(preferences.reminderHourLocal ?? 9),
    pushRemindersEnabled: Boolean(preferences.pushRemindersEnabled),
  }
}

function isSameSession(a: SessionForm, b: SessionForm): boolean {
  return (
    a.targetDurationMinutes === b.targetDurationMinutes &&
    a.maximumDueItemsPerSession === b.maximumDueItemsPerSession &&
    a.maximumNewItemsPerUtcDay === b.maximumNewItemsPerUtcDay &&
    a.desiredRetentionPercent === b.desiredRetentionPercent
  )
}

function isSameReminders(a: RemindersForm, b: RemindersForm): boolean {
  return (
    a.emailRemindersEnabled === b.emailRemindersEnabled &&
    a.reminderEmail === b.reminderEmail &&
    a.reminderTimeZone === b.reminderTimeZone &&
    a.reminderHourLocal === b.reminderHourLocal &&
    a.pushRemindersEnabled === b.pushRemindersEnabled
  )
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
  const [savedPreferences, setSavedPreferences] = useState<ReviewPreferences | null>(null)
  const [sessionValues, setSessionValues] = useState<SessionForm>(defaultSessionForm)
  const [reminderValues, setReminderValues] = useState<RemindersForm>(defaultRemindersForm)
  const [loading, setLoading] = useState(true)
  const [loaded, setLoaded] = useState(false)
  const [loadError, setLoadError] = useState('')

  const [savingSession, setSavingSession] = useState(false)
  const [sessionSaveError, setSessionSaveError] = useState('')
  const [sessionSuccess, setSessionSuccess] = useState('')
  const sessionDirtyRef = useRef(false)

  const [savingReminders, setSavingReminders] = useState(false)
  const [remindersSaveError, setRemindersSaveError] = useState('')
  const [remindersSuccess, setRemindersSuccess] = useState('')
  const remindersDirtyRef = useRef(false)

  const browserTimeZone = detectedTimeZone()
  const singleKeyShortcutsEnabled = useSingleKeyShortcutsEnabled()
  const [shortcutsStatus, setShortcutsStatus] = useState('')

  const savedTimeZone = savedPreferences?.reminderTimeZone ?? ''
  const timeZoneOptions = useMemo(
    () => getSupportedTimeZones([browserTimeZone, savedTimeZone]),
    [browserTimeZone, savedTimeZone],
  )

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
        setSavedPreferences(preferences)
        setLoaded(true)
        setLoadError('')
        if (!sessionDirtyRef.current) setSessionValues(toSessionForm(preferences))
        if (!remindersDirtyRef.current) setReminderValues(toRemindersForm(preferences))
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
        setSavedPreferences(preferences)
        setLoaded(true)
        if (!sessionDirtyRef.current) setSessionValues(toSessionForm(preferences))
        if (!remindersDirtyRef.current) setReminderValues(toRemindersForm(preferences))
      })
      .catch((error: unknown) => setLoadError(message(error)))
      .finally(() => setLoading(false))
  }

  function editSession<K extends keyof SessionForm>(field: K, value: SessionForm[K]) {
    sessionDirtyRef.current = true
    setSessionValues((current) => ({ ...current, [field]: value }))
    setSessionSaveError('')
    setSessionSuccess('')
  }

  function editReminder<K extends keyof RemindersForm>(field: K, value: RemindersForm[K]) {
    remindersDirtyRef.current = true
    setReminderValues((current) => ({ ...current, [field]: value }))
    setRemindersSaveError('')
    setRemindersSuccess('')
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

  const savingAny = savingSession || savingReminders

  async function submitSession(event: FormEvent) {
    event.preventDefault()
    if (!savedPreferences || savingAny) return
    setSessionSaveError('')
    setSessionSuccess('')

    const targetDurationMinutes = Number(sessionValues.targetDurationMinutes)
    const maximumDueItemsPerSession = Number(sessionValues.maximumDueItemsPerSession)
    const maximumNewItemsPerUtcDay = Number(sessionValues.maximumNewItemsPerUtcDay)
    const desiredRetentionPercent = Number(sessionValues.desiredRetentionPercent)

    if (
      !sessionValues.targetDurationMinutes.trim() ||
      !sessionValues.maximumDueItemsPerSession.trim() ||
      !sessionValues.maximumNewItemsPerUtcDay.trim() ||
      !sessionValues.desiredRetentionPercent.trim() ||
      !Number.isFinite(targetDurationMinutes) ||
      !Number.isFinite(maximumDueItemsPerSession) ||
      !Number.isFinite(maximumNewItemsPerUtcDay) ||
      !Number.isFinite(desiredRetentionPercent)
    ) {
      setSessionSaveError('Enter a number for each review session preference.')
      return
    }

    if (!Number.isInteger(targetDurationMinutes) || targetDurationMinutes < TARGET_DURATION_MIN || targetDurationMinutes > TARGET_DURATION_MAX) {
      setSessionSaveError(`Target session duration must be a whole number between ${TARGET_DURATION_MIN} and ${TARGET_DURATION_MAX} minutes.`)
      return
    }

    if (!Number.isInteger(maximumDueItemsPerSession) || maximumDueItemsPerSession < MAX_DUE_MIN || maximumDueItemsPerSession > MAX_DUE_MAX) {
      setSessionSaveError(`Maximum due items per session must be a whole number between ${MAX_DUE_MIN} and ${MAX_DUE_MAX}.`)
      return
    }

    if (!Number.isInteger(maximumNewItemsPerUtcDay) || maximumNewItemsPerUtcDay < MAX_NEW_MIN || maximumNewItemsPerUtcDay > MAX_NEW_MAX) {
      setSessionSaveError(`Maximum new items per day must be a whole number between ${MAX_NEW_MIN} and ${MAX_NEW_MAX}.`)
      return
    }

    if (desiredRetentionPercent < RETENTION_PERCENT_MIN || desiredRetentionPercent > RETENTION_PERCENT_MAX) {
      setSessionSaveError(`Desired retention must be between ${RETENTION_PERCENT_MIN}% and ${RETENTION_PERCENT_MAX}%.`)
      return
    }

    const payload: ReviewPreferences = {
      ...savedPreferences,
      targetDurationMinutes,
      maximumDueItemsPerSession,
      maximumNewItemsPerUtcDay,
      desiredRetention: desiredRetentionPercent / 100,
    }

    setSavingSession(true)
    try {
      const saved = await updateReviewPreferences(token, payload)
      setSavedPreferences(saved)
      setSessionValues(toSessionForm(saved))
      sessionDirtyRef.current = false
      if (!remindersDirtyRef.current) {
        setReminderValues(toRemindersForm(saved))
      }
      setLoaded(true)
      setSessionSuccess('Review session settings saved.')
    } catch (error) {
      setSessionSaveError(message(error))
    } finally {
      setSavingSession(false)
    }
  }

  async function submitReminders(event: FormEvent) {
    event.preventDefault()
    if (!savedPreferences || savingAny) return
    setRemindersSaveError('')
    setRemindersSuccess('')

    const reminderHourLocal = Number(reminderValues.reminderHourLocal)
    if (!Number.isInteger(reminderHourLocal) || reminderHourLocal < REMINDER_HOUR_MIN || reminderHourLocal > REMINDER_HOUR_MAX) {
      setRemindersSaveError('Select a valid reminder hour.')
      return
    }

    const trimmedEmail = reminderValues.reminderEmail.trim()
    if (reminderValues.emailRemindersEnabled && !trimmedEmail) {
      setRemindersSaveError('Enter a reminder email address when email recall reminders are enabled.')
      return
    }

    const payload: ReviewPreferences = {
      ...savedPreferences,
      emailRemindersEnabled: reminderValues.emailRemindersEnabled,
      reminderEmail: trimmedEmail || null,
      reminderTimeZone: reminderValues.reminderTimeZone.trim() || 'UTC',
      reminderHourLocal,
      pushRemindersEnabled: reminderValues.pushRemindersEnabled,
    }

    setSavingReminders(true)
    try {
      const saved = await updateReviewPreferences(token, payload)
      setSavedPreferences(saved)
      setReminderValues(toRemindersForm(saved))
      remindersDirtyRef.current = false
      if (!sessionDirtyRef.current) {
        setSessionValues(toSessionForm(saved))
      }
      setLoaded(true)
      setRemindersSuccess('Reminder settings saved.')
    } catch (error) {
      setRemindersSaveError(message(error))
    } finally {
      setSavingReminders(false)
    }
  }

  const isSessionDirty = savedPreferences
    ? !isSameSession(sessionValues, toSessionForm(savedPreferences))
    : false
  const isRemindersDirty = savedPreferences
    ? !isSameReminders(reminderValues, toRemindersForm(savedPreferences))
    : false

  const showInitialSkeleton = loading && !loaded
  const showScheduleFields = reminderValues.emailRemindersEnabled || reminderValues.pushRemindersEnabled

  const backendPushDisabled = pushConfig !== null && !pushConfig.enabled
  const canSubscribeDevice =
    pushEnv.supported &&
    pushPermission !== 'denied' &&
    pushConfig?.enabled === true &&
    Boolean(pushConfig.vapidPublicKey) &&
    !pushLoading &&
    !pushBusy

  return (
    <Stack spacing={2.5}>
      <SectionPaper
        component="section"
        aria-labelledby="review-session-settings-heading"
      >
        <Box component="form" noValidate onSubmit={(event: FormEvent) => void submitSession(event)}>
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

            {showInitialSkeleton ? (
              <Stack spacing={2} role="status" aria-label="Loading review session preferences">
                <Box
                  sx={{
                    display: 'grid',
                    gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, minmax(0, 1fr))' },
                    gap: 2,
                  }}
                >
                  {[0, 1, 2, 3].map((idx) => (
                    <Box key={idx}>
                      <Skeleton variant="rounded" height={56} sx={{ borderRadius: 2 }} />
                      <Skeleton variant="text" width="70%" sx={{ mt: 0.5 }} />
                    </Box>
                  ))}
                </Box>
                <Skeleton variant="rounded" width={196} height={44} sx={{ borderRadius: 2 }} />
              </Stack>
            ) : (
              <>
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
                    disabled={loading || savingSession}
                    slotProps={{
                      htmlInput: {
                        min: TARGET_DURATION_MIN,
                        max: TARGET_DURATION_MAX,
                        step: 1,
                      },
                    }}
                    helperText="1–120 minutes. Guides how many items fit in a session."
                    value={sessionValues.targetDurationMinutes}
                    onChange={(event) => editSession('targetDurationMinutes', event.target.value)}
                  />
                  <TextField
                    label="Maximum due items per session"
                    type="number"
                    required
                    fullWidth
                    disabled={loading || savingSession}
                    slotProps={{
                      htmlInput: {
                        min: MAX_DUE_MIN,
                        max: MAX_DUE_MAX,
                        step: 1,
                      },
                    }}
                    helperText="1–100 due items per session."
                    value={sessionValues.maximumDueItemsPerSession}
                    onChange={(event) => editSession('maximumDueItemsPerSession', event.target.value)}
                  />
                  <TextField
                    label="Maximum new items per day"
                    type="number"
                    required
                    fullWidth
                    disabled={loading || savingSession}
                    slotProps={{
                      htmlInput: {
                        min: MAX_NEW_MIN,
                        max: MAX_NEW_MAX,
                        step: 1,
                      },
                    }}
                    helperText="0–50 new items per day (resets at midnight UTC)."
                    value={sessionValues.maximumNewItemsPerUtcDay}
                    onChange={(event) => editSession('maximumNewItemsPerUtcDay', event.target.value)}
                  />
                  <TextField
                    label="Desired retention (percent)"
                    type="number"
                    required
                    fullWidth
                    disabled={loading || savingSession}
                    slotProps={{
                      htmlInput: {
                        min: RETENTION_PERCENT_MIN,
                        max: RETENTION_PERCENT_MAX,
                        step: 1,
                      },
                    }}
                    helperText="Default 90%. Higher retention increases daily reviews."
                    value={sessionValues.desiredRetentionPercent}
                    onChange={(event) => editSession('desiredRetentionPercent', event.target.value)}
                  />
                </Box>

                {!loaded && loadError && (
                  <Typography role="status" variant="body2" color="text.secondary">
                    Edits are kept. Reload preferences successfully before saving.
                  </Typography>
                )}

                {sessionSaveError && <Alert severity="error">{sessionSaveError}</Alert>}
                {sessionSuccess && <Alert severity="success" role="status">{sessionSuccess}</Alert>}

                <Box>
                  <Button
                    type="submit"
                    variant="contained"
                    sx={{ minHeight: 44, width: { xs: '100%', sm: 'auto' } }}
                    disabled={loading || savingAny || !loaded || !isSessionDirty}
                  >
                    {savingSession ? 'Saving…' : 'Save session settings'}
                  </Button>
                </Box>
              </>
            )}
          </Stack>
        </Box>
      </SectionPaper>

      <SectionPaper
        component="section"
        aria-labelledby="reminders-settings-heading"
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

          {showInitialSkeleton ? (
            <Stack spacing={2} role="status" aria-label="Loading reminder preferences">
              <Skeleton variant="rounded" height={44} width="65%" sx={{ borderRadius: 2 }} />
              <Skeleton variant="rounded" height={44} width="55%" sx={{ borderRadius: 2 }} />
              <Skeleton variant="rounded" height={44} width={196} sx={{ borderRadius: 2 }} />
            </Stack>
          ) : (
            <Box component="form" noValidate onSubmit={(event: FormEvent) => void submitReminders(event)}>
              <Stack spacing={2.5}>
                <Stack spacing={1.5}>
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
                        checked={reminderValues.emailRemindersEnabled}
                        disabled={loading || savingReminders}
                        onChange={(event) => editReminder('emailRemindersEnabled', event.target.checked)}
                      />
                    }
                    label="Enable email recall reminders"
                  />
                  <Collapse in={reminderValues.emailRemindersEnabled} unmountOnExit>
                    <Box sx={{ pt: 0.5 }}>
                      <TextField
                        label="Reminder email address"
                        type="email"
                        fullWidth
                        disabled={loading || savingReminders}
                        required={reminderValues.emailRemindersEnabled}
                        value={reminderValues.reminderEmail}
                        onChange={(event) => editReminder('reminderEmail', event.target.value)}
                      />
                    </Box>
                  </Collapse>
                </Stack>

                <Stack spacing={1.5}>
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
                        checked={reminderValues.pushRemindersEnabled}
                        disabled={loading || savingReminders}
                        onChange={(event) => editReminder('pushRemindersEnabled', event.target.checked)}
                      />
                    }
                    label="Enable push notifications"
                  />
                </Stack>

                <Collapse in={showScheduleFields} unmountOnExit>
                  <Stack spacing={1.5} sx={{ pt: 0.5 }}>
                    <Typography component="h3" variant="subtitle1" sx={{ fontWeight: 600 }}>
                      Reminder schedule
                    </Typography>
                    <Box
                      sx={{
                        display: 'grid',
                        gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, minmax(0, 1fr))' },
                        gap: 2,
                        alignItems: 'start',
                      }}
                    >
                      <Stack spacing={0.75}>
                        <Autocomplete
                          freeSolo
                          options={timeZoneOptions}
                          value={reminderValues.reminderTimeZone}
                          inputValue={reminderValues.reminderTimeZone}
                          disabled={loading || savingReminders}
                          onChange={(_event, newValue) => {
                            editReminder('reminderTimeZone', typeof newValue === 'string' ? newValue : '')
                          }}
                          onInputChange={(_event, newInputValue, reason) => {
                            if (reason === 'reset' || newInputValue === reminderValues.reminderTimeZone) return
                            editReminder('reminderTimeZone', newInputValue)
                          }}
                          renderInput={(params) => (
                            <TextField
                              {...params}
                              label="Reminder timezone"
                              required
                              fullWidth
                              helperText="IANA timezone used for email and push reminders."
                            />
                          )}
                        />
                        {browserTimeZone !== reminderValues.reminderTimeZone && (
                          <Button
                            type="button"
                            size="small"
                            variant="text"
                            sx={{ alignSelf: 'flex-start', minHeight: 44, px: 1, ml: -1 }}
                            disabled={loading || savingReminders}
                            onClick={() => editReminder('reminderTimeZone', browserTimeZone)}
                          >
                            Use detected timezone ({browserTimeZone})
                          </Button>
                        )}
                      </Stack>

                      <TextField
                        select
                        label="Preferred reminder hour (local time)"
                        required
                        fullWidth
                        disabled={loading || savingReminders}
                        value={reminderValues.reminderHourLocal}
                        helperText="Earliest local hour to send due reminders."
                        onChange={(event) => editReminder('reminderHourLocal', event.target.value)}
                      >
                        {REMINDER_HOURS.map((option) => (
                          <MenuItem key={option.value} value={option.value}>
                            {option.label}
                          </MenuItem>
                        ))}
                      </TextField>
                    </Box>
                  </Stack>
                </Collapse>

                {!loaded && loadError && (
                  <Typography role="status" variant="body2" color="text.secondary">
                    Edits are kept. Reload preferences successfully before saving.
                  </Typography>
                )}

                {remindersSaveError && <Alert severity="error">{remindersSaveError}</Alert>}
                {remindersSuccess && <Alert severity="success" role="status">{remindersSuccess}</Alert>}

                <Box>
                  <Button
                    type="submit"
                    variant="contained"
                    sx={{ minHeight: 44, width: { xs: '100%', sm: 'auto' } }}
                    disabled={loading || savingAny || !loaded || !isRemindersDirty}
                  >
                    {savingReminders ? 'Saving…' : 'Save reminder settings'}
                  </Button>
                </Box>
              </Stack>
            </Box>
          )}

          <Divider />

          <Stack
            spacing={2}
            sx={{
              p: 2,
              borderRadius: 2,
              bgcolor: 'surface.subtle',
            }}
          >
            <Box>
              <Typography component="h3" variant="h6">
                This device &amp; registered devices
              </Typography>
              <Typography variant="body2" color="text.secondary" sx={{ mt: 0.25 }}>
                Register or remove Web Push devices here. Changes apply immediately without clicking Save.
              </Typography>
            </Box>

            {pushError && <Alert severity="error">{pushError}</Alert>}
            {pushSuccess && <Alert severity="success" role="status">{pushSuccess}</Alert>}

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
                  sx={{ minHeight: 44, width: { xs: '100%', sm: 'auto' } }}
                  disabled={pushBusy || pushLoading}
                  onClick={() => void handleDisablePushOnDevice()}
                >
                  {pushBusy ? 'Updating…' : 'Disable push on this device'}
                </Button>
              ) : (
                <Button
                  type="button"
                  variant="outlined"
                  sx={{ minHeight: 44, width: { xs: '100%', sm: 'auto' } }}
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
                <Stack divider={<Divider />}>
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
                          flexWrap: 'wrap',
                          alignItems: 'center',
                          justifyContent: 'space-between',
                          gap: 1.5,
                          py: 1,
                        }}
                      >
                        <Box sx={{ minWidth: 0, flex: '1 1 180px' }}>
                          <Typography variant="body2" sx={{ fontWeight: 550, overflowWrap: 'anywhere' }}>
                            {title}
                          </Typography>
                          <Typography
                            variant="caption"
                            color="text.secondary"
                            sx={{ display: 'block', overflowWrap: 'anywhere' }}
                          >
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
              </Stack>
            )}
          </Stack>
        </Stack>
      </SectionPaper>

      <SectionPaper
        component="section"
        aria-labelledby="accessibility-settings-heading"
      >
        <Stack spacing={1.5}>
          <Box>
            <Typography id="accessibility-settings-heading" component="h2" variant="h5">
              Accessibility
            </Typography>
            <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
              Manage keyboard interaction preferences on this device.
            </Typography>
          </Box>
          <Box>
            <FormControlLabel
              sx={{ minHeight: 44, alignSelf: 'flex-start', ml: -0.5 }}
              control={
                <Switch
                  checked={singleKeyShortcutsEnabled}
                  onChange={(event) => {
                    const next = event.target.checked
                    writeSingleKeyShortcutsEnabled(next)
                    setShortcutsStatus(
                      next
                        ? 'Single-key keyboard shortcuts enabled on this device.'
                        : 'Single-key keyboard shortcuts disabled on this device.',
                    )
                  }}
                />
              }
              label="Enable single-key keyboard shortcuts (/, 1–4)"
            />
            <Typography variant="caption" color="text.secondary" component="p" sx={{ mt: 0.25 }}>
              Controls / to focus search on Sources and 1–4 rating keys in Review. Ctrl/Cmd+Enter and Esc always remain active. Saves immediately on this device.
            </Typography>
          </Box>
          {shortcutsStatus && (
            <Alert severity="success" role="status">
              {shortcutsStatus}
            </Alert>
          )}
        </Stack>
      </SectionPaper>
    </Stack>
  )
}
