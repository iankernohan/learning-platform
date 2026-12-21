import { lazy, Suspense, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { FormEvent, MouseEvent, ReactNode } from 'react'
import type { Session } from '@supabase/supabase-js'
import {
  Alert,
  Badge,
  Box,
  Button,
  Chip,
  CircularProgress,
  Container,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  IconButton,
  Paper,
  Skeleton,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
  useMediaQuery,
} from '@mui/material'
import { alpha, useTheme } from '@mui/material/styles'
import { auth } from './auth'
import { CaptureCard } from './CaptureCard'
import { SectionPaper } from './SectionPaper'
import { ThemeModeProvider } from './themeMode'
import { useThemeMode } from './themeModeContext'
import { getProviderConsent } from './providerConsent'
import { getProgressDashboard } from './progress'
import type { ProviderConsent } from './providerConsent'
import { clearReviewDrafts, getDueSummary, hasReviewDraft, syncReviewDraftOwner } from './reviewSessions'
import type { DueTopicSummary } from './reviewSessions'
import { clearCaptureDrafts, hasCaptureDraft, syncCaptureDraftOwner } from './captureDraft'
import type { LearningSource, SourceStatusFilter } from './sources'
import { formatRelativeRecallTime, formatScheduleDateAutoYear } from './fsrsScheduleFormat'

const LazySourcesPage = lazy(() =>
  import('./SourcesPage').then((module) => ({ default: module.SourcesPage })),
)
const LazyReviewFlow = lazy(() =>
  import('./ReviewFlow').then((module) => ({ default: module.ReviewFlow })),
)
const LazyProgressDashboard = lazy(() =>
  import('./ProgressDashboard').then((module) => ({ default: module.ProgressDashboard })),
)
const LazyAppearanceSettings = lazy(() =>
  import('./AppearanceSettings').then((module) => ({ default: module.AppearanceSettings })),
)
const LazyReviewPreferencesSettings = lazy(() =>
  import('./ReviewPreferencesSettings').then((module) => ({ default: module.ReviewPreferencesSettings })),
)
const LazyProviderConsentSettings = lazy(() =>
  import('./ProviderConsentSettings').then((module) => ({ default: module.ProviderConsentSettings })),
)
const LazyProviderConsentModal = lazy(() =>
  import('./ProviderConsentSettings').then((module) => ({ default: module.ProviderConsentModal })),
)

type WorkspaceView = 'workspace' | 'sources' | 'review' | 'progress' | 'settings'
type AuthMode = 'signin' | 'signup' | 'reset'

function SourcesViewFallback() {
  return (
    <Stack spacing={2.5} role="status" aria-label="Loading sources view">
      <Box>
        <Skeleton variant="text" width="32%" height={38} />
        <Skeleton variant="text" width="58%" height={20} />
      </Box>
      <Skeleton variant="rounded" height={48} sx={{ borderRadius: 2 }} />
      <Paper variant="outlined" sx={{ p: 2, borderRadius: 3 }}>
        <Stack spacing={2}>
          {[0, 1, 2].map((idx) => (
            <Box key={idx}>
              <Skeleton variant="text" width="38%" height={24} />
              <Skeleton variant="text" width="26%" height={18} sx={{ mt: 0.5 }} />
              <Skeleton variant="text" width="92%" height={20} sx={{ mt: 1 }} />
            </Box>
          ))}
        </Stack>
      </Paper>
    </Stack>
  )
}

function ReviewViewFallback() {
  return (
    <Stack spacing={2} role="status" aria-label="Loading recall review">
      <Box>
        <Skeleton variant="text" width="34%" height={38} />
        <Skeleton variant="text" width="52%" height={20} />
      </Box>
      <SectionPaper>
        <Stack spacing={1.5}>
          <Skeleton variant="text" width="35%" height={24} />
          <Skeleton variant="text" width="85%" height={30} />
          <Skeleton variant="rounded" height={96} sx={{ borderRadius: 2 }} />
        </Stack>
      </SectionPaper>
    </Stack>
  )
}

function ProgressViewFallback() {
  return (
    <Stack spacing={2.5} role="status" aria-label="Loading learning progress">
      <Box>
        <Skeleton variant="text" width="36%" height={38} />
        <Skeleton variant="text" width="56%" height={20} />
      </Box>
      <Box
        sx={{
          display: 'grid',
          gridTemplateColumns: { xs: '1fr 1fr', sm: 'repeat(4, 1fr)' },
          gap: 1.5,
        }}
      >
        {[0, 1, 2, 3].map((idx) => (
          <Skeleton key={idx} variant="rounded" height={104} sx={{ borderRadius: 3 }} />
        ))}
      </Box>
      <Skeleton variant="rounded" height={140} sx={{ borderRadius: 3 }} />
    </Stack>
  )
}

function SettingsPanelFallback({ height = 112, label = 'Loading settings' }: { height?: number; label?: string }) {
  return (
    <Stack spacing={1.25} role="status" aria-label={label}>
      <Skeleton variant="text" width="28%" height={28} />
      <Skeleton variant="rounded" height={height} sx={{ borderRadius: 2 }} />
    </Stack>
  )
}

interface DueSummary {
  due: number
  overdue: number
  activeRetrievalItems: number
  upcomingNewCount: number
  nextDueAt: string | null
  topics?: DueTopicSummary[]
}

const baseTitle = 'Personal Learning & Retention Platform'
const MAX_VISIBLE_DUE_TOPICS = 4

const VIEW_ANNOUNCEMENTS: Record<WorkspaceView, string> = {
  workspace: 'Capture view',
  sources: 'Sources view',
  review: 'Recall review view',
  progress: 'Learning progress view',
  settings: 'Settings view',
}

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

function isTypingElement(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false
  const tag = target.tagName
  return tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || target.isContentEditable
}

function BrandMark() {
  return (
    <Box
      component="span"
      aria-hidden="true"
      sx={{
        display: 'inline-flex',
        alignItems: 'center',
        justifyContent: 'center',
        width: 30,
        height: 30,
        borderRadius: 2,
        bgcolor: (theme) => alpha(theme.palette.primary.main, 0.12),
        color: 'primary.main',
        flexShrink: 0,
      }}
    >
      <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
        <rect x="3.5" y="3.5" width="17" height="17" rx="3.5" />
        <path d="M7.5 15.5c2-4.5 4.2-6.5 9-7" />
        <circle cx="16.5" cy="8.5" r="1.25" fill="currentColor" stroke="none" />
        <path d="M7.5 18.25h9" strokeOpacity="0.45" />
      </svg>
    </Box>
  )
}

function ThemeToggleIcon({ mode }: { mode: 'light' | 'dark' }) {
  if (mode === 'dark') {
    return (
      <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
        <circle cx="12" cy="12" r="4" />
        <path d="M12 2v2" />
        <path d="M12 20v2" />
        <path d="m4.93 4.93 1.41 1.41" />
        <path d="m17.66 17.66 1.41 1.41" />
        <path d="M2 12h2" />
        <path d="M20 12h2" />
        <path d="m6.34 17.66-1.41 1.41" />
        <path d="m19.07 4.93-1.41 1.41" />
      </svg>
    )
  }
  return (
    <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9Z" />
    </svg>
  )
}

function HelpIcon() {
  return (
    <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <circle cx="12" cy="12" r="10" />
      <path d="M9.09 9a3 3 0 0 1 5.83 1c0 2-3 3-3 3" />
      <path d="M12 17h.01" />
    </svg>
  )
}

function NavIcon({ view }: { view: WorkspaceView }) {
  switch (view) {
    case 'workspace':
      return (
        <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="M12 20h9" />
          <path d="M16.5 3.5a2.12 2.12 0 0 1 3 3L7 19l-4 1 1-4Z" />
        </svg>
      )
    case 'sources':
      return (
        <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="M2 3h6a4 4 0 0 1 4 4v14a3 3 0 0 0-3-3H2z" />
          <path d="M22 3h-6a4 4 0 0 0-4 4v14a3 3 0 0 1 3-3h7z" />
        </svg>
      )
    case 'review':
      return (
        <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8" />
          <path d="M21 3v5h-5" />
          <path d="M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16" />
          <path d="M8 16H3v5" />
        </svg>
      )
    case 'progress':
      return (
        <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="M3 3v18h18" />
          <path d="M18 17V9" />
          <path d="M13 17V5" />
          <path d="M8 17v-3" />
        </svg>
      )
    case 'settings':
      return (
        <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.39a2 2 0 0 0-.73-2.73l-.15-.08a2 2 0 0 1-1-1.74v-.5a2 2 0 0 1 1-1.74l.15-.09a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2z" />
          <circle cx="12" cy="12" r="3" />
        </svg>
      )
  }
}

function AuthForm() {
  const [mode, setMode] = useState<AuthMode>('signin')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState('')
  const [error, setError] = useState('')

  function switchMode(next: AuthMode) {
    setMode(next)
    setError('')
    setNotice('')
  }

  function handleModeToggle(_event: MouseEvent<HTMLElement>, next: AuthMode | null) {
    if (next === 'signin' || next === 'signup') {
      switchMode(next)
    }
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    if (!auth) return
    setBusy(true)
    setError('')
    setNotice('')
    try {
      if (mode === 'reset') {
        const result = await auth.resetPasswordForEmail(email)
        if (result.error) throw result.error
        setNotice("If an account exists for that email, we've sent a password reset link. Check your inbox.")
      } else if (mode === 'signup') {
        const result = await auth.signUp({ email, password })
        if (result.error) throw result.error
        if (!result.data.session) {
          setNotice('Check your email to confirm your account, then sign in.')
        }
      } else {
        const result = await auth.signInWithPassword({ email, password })
        if (result.error) throw result.error
      }
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  const heading = mode === 'reset'
    ? 'Reset password'
    : mode === 'signup'
      ? 'Create account'
      : 'Sign in'

  const submitLabel = busy
    ? mode === 'reset'
      ? 'Sending reset link…'
      : mode === 'signup'
        ? 'Creating account…'
        : 'Signing in…'
    : mode === 'reset'
      ? 'Send reset link'
      : mode === 'signup'
        ? 'Create account'
        : 'Sign in'

  return (
    <Paper
      variant="outlined"
      sx={{
        mt: { xs: 2, sm: 6 },
        p: { xs: 2.5, sm: 4 },
        maxWidth: 420,
        mx: 'auto',
        borderRadius: 4,
      }}
    >
      <Box component="form" onSubmit={(event: FormEvent) => void handleSubmit(event)}>
        <Stack spacing={2.5}>
          <Stack spacing={1}>
            <Stack direction="row" spacing={1.25} sx={{ alignItems: 'center' }}>
              <BrandMark />
              <Typography component="h1" variant="h4">{heading}</Typography>
            </Stack>
            <Typography variant="body2" color="text.secondary">
              {mode === 'reset'
                ? 'Enter your email address to receive a password reset link.'
                : 'Capture learning notes and retain them through spaced retrieval practice.'}
            </Typography>
          </Stack>

          {mode !== 'reset' && (
            <ToggleButtonGroup
              exclusive
              fullWidth
              size="small"
              color="primary"
              value={mode}
              disabled={busy}
              aria-label="Authentication mode"
              onChange={handleModeToggle}
              sx={{
                '& .MuiToggleButton-root': {
                  minHeight: 44,
                },
              }}
            >
              <ToggleButton value="signin">Sign in</ToggleButton>
              <ToggleButton value="signup">Create account</ToggleButton>
            </ToggleButtonGroup>
          )}

          {error && <Alert severity="error">{error}</Alert>}
          {notice && <Alert severity="info">{notice}</Alert>}

          <TextField
            label="Email"
            type="email"
            required
            fullWidth
            autoComplete="email"
            disabled={busy}
            value={email}
            onChange={(event) => setEmail(event.target.value)}
          />

          {mode !== 'reset' && (
            <TextField
              label="Password"
              type="password"
              required
              fullWidth
              autoComplete={mode === 'signup' ? 'new-password' : 'current-password'}
              disabled={busy}
              value={password}
              onChange={(event) => setPassword(event.target.value)}
            />
          )}

          <Button
            type="submit"
            variant="contained"
            disabled={busy}
            fullWidth
            startIcon={busy ? <CircularProgress size={16} color="inherit" /> : undefined}
            sx={{ minHeight: 44 }}
          >
            {submitLabel}
          </Button>

          {mode === 'signin' && (
            <Box sx={{ display: 'flex', justifyContent: 'center' }}>
              <Button
                type="button"
                variant="text"
                size="small"
                disabled={busy}
                sx={{ minHeight: 44 }}
                onClick={() => switchMode('reset')}
              >
                Forgot password?
              </Button>
            </Box>
          )}

          {mode === 'reset' && (
            <Box sx={{ display: 'flex', justifyContent: 'center' }}>
              <Button
                type="button"
                variant="text"
                size="small"
                disabled={busy}
                sx={{ minHeight: 44 }}
                onClick={() => switchMode('signin')}
              >
                Back to sign in
              </Button>
            </Box>
          )}
        </Stack>
      </Box>
    </Paper>
  )
}

function DueReviewStrip({
  summary,
  onStartReview,
}: {
  summary: DueSummary | null
  onStartReview: (conceptId?: string, includeEarlyNew?: boolean, conceptName?: string | null) => void
}) {
  const [showAllTopics, setShowAllTopics] = useState(false)

  if (!summary) return null

  if (summary.due > 0) {
    const topics = summary.topics ?? []
    const hiddenTopicCount = Math.max(0, topics.length - MAX_VISIBLE_DUE_TOPICS)
    const visibleTopics = showAllTopics ? topics : topics.slice(0, MAX_VISIBLE_DUE_TOPICS)

    return (
      <Paper
        variant="outlined"
        sx={{
          px: 2.5,
          py: 1.75,
          borderRadius: 3,
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 2,
          flexWrap: 'wrap',
          bgcolor: 'background.paper',
        }}
      >
        <Stack spacing={1} sx={{ flex: 1, minWidth: 200 }}>
          <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
            <Typography variant="body1" sx={{ fontWeight: 600, fontVariantNumeric: 'tabular-nums' }}>
              {summary.due} {summary.due === 1 ? 'item' : 'items'} ready for recall
            </Typography>
            {summary.overdue > 0 && (
              <Box
                component="span"
                sx={{
                  display: 'inline-flex',
                  alignItems: 'center',
                  px: 1,
                  py: 0.25,
                  borderRadius: 1,
                  fontSize: '0.75rem',
                  fontWeight: 600,
                  lineHeight: 1.4,
                  fontVariantNumeric: 'tabular-nums',
                  bgcolor: (theme) => alpha(theme.palette.warning.main, 0.12),
                  color: (theme) => (theme.palette.mode === 'dark' ? theme.palette.warning.main : theme.palette.warning.dark),
                }}
              >
                {summary.overdue} overdue
              </Box>
            )}
          </Stack>
          {topics.length > 0 && (
            <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 0.75 }}>
              {visibleTopics.map((topic) => (
                <Chip
                  key={topic.conceptId}
                  size="medium"
                  variant="outlined"
                  clickable
                  label={`${topic.conceptName} (${topic.dueCount})`}
                  sx={{ minHeight: { xs: 44, sm: 36 }, fontVariantNumeric: 'tabular-nums' }}
                  onClick={() => onStartReview(topic.conceptId, false, topic.conceptName)}
                />
              ))}
              {hiddenTopicCount > 0 && (
                <Chip
                  size="medium"
                  variant="outlined"
                  color="primary"
                  clickable
                  aria-expanded={showAllTopics}
                  label={showAllTopics ? 'Show fewer' : `+${hiddenTopicCount} more`}
                  sx={{ minHeight: { xs: 44, sm: 36 } }}
                  onClick={() => setShowAllTopics((current) => !current)}
                />
              )}
            </Stack>
          )}
        </Stack>
        <Button variant="contained" size="small" sx={{ minHeight: 44 }} onClick={() => onStartReview()}>
          Start recall
        </Button>
      </Paper>
    )
  }

  if (summary.activeRetrievalItems > 0 || summary.nextDueAt) {
    const nextDate = summary.nextDueAt
      ? formatScheduleDateAutoYear(summary.nextDueAt)
      : null
    return (
      <Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', px: 0.5, gap: 1, flexWrap: 'wrap' }}>
        <Typography variant="body2" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
          {summary.nextDueAt
            ? `All caught up · next recall ${formatRelativeRecallTime(summary.nextDueAt)}${nextDate ? ` (${nextDate})` : ''}`
            : 'All caught up · no recalls due right now.'}
        </Typography>
        {summary.upcomingNewCount > 0 && (
          <Button size="small" sx={{ minHeight: 44, flexShrink: 0 }} onClick={() => onStartReview(undefined, true)}>
            {`Practice new items (${summary.upcomingNewCount})`}
          </Button>
        )}
      </Box>
    )
  }

  return null
}

function ShortcutsHelpDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const shortcuts = [
    { keys: 'Ctrl / Cmd + Enter', description: 'Save & process notes or submit your recall answer' },
    { keys: '1 – 4', description: 'Select Again (1), Hard (2), Good (3), or Easy (4) in Review' },
    { keys: '/', description: 'Focus the search bar on Sources' },
    { keys: 'Esc', description: 'Close dialogs or return to the Sources list' },
    { keys: '?', description: 'Open this keyboard shortcuts and FSRS guide' },
  ]

  return (
    <Dialog open={open} onClose={onClose} maxWidth="sm" fullWidth aria-labelledby="shortcuts-help-title">
      <DialogTitle id="shortcuts-help-title">Keyboard shortcuts &amp; FSRS guide</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2.5}>
          <Box component="section" aria-labelledby="shortcuts-section-title">
            <Typography id="shortcuts-section-title" component="h2" variant="h6" sx={{ mb: 1 }}>
              Keyboard shortcuts
            </Typography>
            <Stack spacing={1} sx={{ bgcolor: 'surface.subtle', borderRadius: 2, p: 2 }}>
              {shortcuts.map((item) => (
                <Stack
                  key={item.keys}
                  direction="row"
                  spacing={2}
                  sx={{ alignItems: 'center', justifyContent: 'space-between' }}
                >
                  <Typography variant="body2">{item.description}</Typography>
                  <Box
                    component="kbd"
                    sx={{
                      px: 1,
                      py: 0.25,
                      borderRadius: 1,
                      border: 1,
                      borderColor: 'interactiveBorder.main',
                      bgcolor: 'background.paper',
                      fontSize: '0.75rem',
                      fontWeight: 600,
                      whiteSpace: 'nowrap',
                      flexShrink: 0,
                      fontFamily: 'inherit',
                    }}
                  >
                    {item.keys}
                  </Box>
                </Stack>
              ))}
            </Stack>
          </Box>

          <Divider />

          <Box component="section" aria-labelledby="fsrs-basics-title">
            <Typography id="fsrs-basics-title" component="h2" variant="h6" sx={{ mb: 1 }}>
              FSRS basics
            </Typography>
            <Stack spacing={1}>
              <Typography variant="body2" color="text.secondary">
                <strong>24-hour first recall:</strong> Newly generated retrieval items wait 24 hours before becoming due. You can still opt in to early practice anytime without affecting due counts.
              </Typography>
              <Typography variant="body2" color="text.secondary">
                <strong>Day-scale intervals:</strong> Confirmed ratings schedule multi-day recall intervals tuned to your desired retention target (default 90%).
              </Typography>
              <Typography variant="body2" color="text.secondary">
                <strong>Rating effort:</strong> <em>Again</em> = failed recall · <em>Hard</em> = recalled with significant difficulty · <em>Good</em> = reasonable effort · <em>Easy</em> = effortless recall.
              </Typography>
              <Typography variant="body2" color="text.secondary">
                <strong>Calm when caught up:</strong> When nothing is due, the workspace stays quiet and shows when your next recall is scheduled.
              </Typography>
            </Stack>
          </Box>
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, py: 1.5 }}>
        <Button onClick={onClose} sx={{ minHeight: 44 }}>
          Close
        </Button>
      </DialogActions>
    </Dialog>
  )
}

function initialViewFromUrl(): WorkspaceView {
  if (typeof window === 'undefined') return 'workspace'
  const params = new URLSearchParams(window.location.search)
  const param = params.get('view') ?? params.get('tab')
  if (param === 'sources' || param === 'review' || param === 'progress' || param === 'settings' || param === 'workspace') {
    return param
  }
  if (param === 'capture') {
    return 'workspace'
  }
  return 'workspace'
}

function initialSourceIdFromUrl(): string | null {
  if (typeof window === 'undefined') return null
  if (initialViewFromUrl() !== 'sources') return null
  const params = new URLSearchParams(window.location.search)
  const id = params.get('sourceId')?.trim()
  return id || null
}

function syncViewHistory(nextView: WorkspaceView, nextSource: LearningSource | null = null) {
  if (typeof window === 'undefined') return
  const url = new URL(window.location.href)
  const before = `${url.pathname}${url.search}`
  url.searchParams.delete('tab')

  if (nextView === 'workspace') {
    url.searchParams.delete('view')
    url.searchParams.delete('sourceId')
  } else if (nextView === 'sources') {
    url.searchParams.set('view', 'sources')
    if (nextSource) {
      url.searchParams.set('sourceId', nextSource.id)
    } else {
      url.searchParams.delete('sourceId')
    }
  } else {
    url.searchParams.set('view', nextView)
    url.searchParams.delete('sourceId')
  }

  const after = `${url.pathname}${url.search}`
  if (after !== before) {
    window.history.pushState(
      nextSource ? { view: nextView, sourceId: nextSource.id } : { view: nextView },
      '',
      after,
    )
  }
}

interface NavItem {
  view: WorkspaceView
  label: string
  badgeCount?: number
  hasActiveIndicator?: boolean
}

function MobileBottomNav({
  items,
  currentView,
  onSelectView,
}: {
  items: NavItem[]
  currentView: WorkspaceView
  onSelectView: (view: WorkspaceView) => void
}) {
  return (
    <Paper
      component="nav"
      aria-label="Primary navigation"
      elevation={0}
      sx={{
        position: 'fixed',
        bottom: 0,
        left: 0,
        right: 0,
        zIndex: 1100,
        borderTop: 1,
        borderColor: 'divider',
        borderRadius: 0,
        bgcolor: 'background.paper',
        pl: 'env(safe-area-inset-left, 0px)',
        pr: 'env(safe-area-inset-right, 0px)',
      }}
    >
      <Box sx={{ display: 'flex', alignItems: 'stretch', justifyContent: 'space-around', width: '100%' }}>
        {items.map((item) => {
          const isActive = currentView === item.view
          const hasBadge = Boolean(item.badgeCount && item.badgeCount > 0)
          const hasDot = Boolean(item.hasActiveIndicator && !hasBadge)
          const labelParts = [item.label]
          if (hasBadge) labelParts.push(`${item.badgeCount} due`)
          if (item.hasActiveIndicator) labelParts.push('active session')
          const accessibleLabel = labelParts.join(', ')
          const icon: ReactNode = hasBadge ? (
            <Badge
              badgeContent={item.badgeCount}
              color="primary"
              max={99}
              slotProps={{ badge: { 'aria-hidden': true } }}
            >
              <NavIcon view={item.view} />
            </Badge>
          ) : hasDot ? (
            <Badge
              variant="dot"
              color="primary"
              slotProps={{ badge: { 'aria-hidden': true } }}
            >
              <NavIcon view={item.view} />
            </Badge>
          ) : (
            <NavIcon view={item.view} />
          )
          return (
            <Button
              key={item.view}
              type="button"
              onClick={() => onSelectView(item.view)}
              aria-label={accessibleLabel}
              aria-current={isActive ? 'page' : undefined}
              sx={{
                flex: 1,
                minWidth: 0,
                height: 'auto',
                minHeight: 'calc(56px + env(safe-area-inset-bottom, 0px))',
                px: 0.25,
                pt: 1,
                pb: 'calc(8px + env(safe-area-inset-bottom, 0px))',
                borderRadius: 0,
                flexDirection: 'column',
                gap: 0.35,
                color: isActive ? 'primary.main' : 'text.secondary',
                bgcolor: (theme) => (isActive ? alpha(theme.palette.primary.main, 0.08) : 'transparent'),
                '&:hover': {
                  bgcolor: (theme) => (isActive ? alpha(theme.palette.primary.main, 0.12) : alpha(theme.palette.text.primary, 0.04)),
                },
              }}
            >
              {icon}
              <Box
                component="span"
                aria-hidden="true"
                sx={{
                  fontSize: '0.7rem',
                  fontWeight: isActive ? 600 : 500,
                  lineHeight: 1.15,
                  textAlign: 'center',
                  whiteSpace: 'normal',
                  overflowWrap: 'anywhere',
                  maxWidth: '100%',
                }}
              >
                {item.label}
              </Box>
            </Button>
          )
        })}
      </Box>
    </Paper>
  )
}

function AppContent() {
  const theme = useTheme()
  const { mode, toggleMode } = useThemeMode()
  const isMobile = useMediaQuery(theme.breakpoints.down('md'), { noSsr: true })
  const [session, setSession] = useState<Session | null>(null)
  const [loading, setLoading] = useState(Boolean(auth))
  const [error, setError] = useState('')
  const [view, setView] = useState<WorkspaceView>(() => initialViewFromUrl())
  const [hasOpenedReview, setHasOpenedReview] = useState(() => initialViewFromUrl() === 'review')
  const [hasActiveReviewSession, setHasActiveReviewSession] = useState(false)
  const [hasCompletedReviewSession, setHasCompletedReviewSession] = useState(false)
  const [reviewLaunchId, setReviewLaunchId] = useState(0)
  const [autoStartReview, setAutoStartReview] = useState(false)
  const [selectedConceptId, setSelectedConceptId] = useState<string | null>(null)
  const [selectedConceptName, setSelectedConceptName] = useState<string | null>(null)
  const [includeEarlyNew, setIncludeEarlyNew] = useState(false)
  const [consent, setConsent] = useState<ProviderConsent | null>(null)
  const [consentError, setConsentError] = useState('')
  const [consentDismissed, setConsentDismissed] = useState(false)
  const [hasShownConsentModal, setHasShownConsentModal] = useState(false)
  const [dueSummary, setDueSummary] = useState<DueSummary | null>(null)
  const [dueSummaryError, setDueSummaryError] = useState('')
  const [capturedSources, setCapturedSources] = useState<LearningSource[]>([])
  const [selectedSource, setSelectedSource] = useState<LearningSource | null>(null)
  const [deepLinkSourceId, setDeepLinkSourceId] = useState<string | null>(() => initialSourceIdFromUrl())
  const [sourcesInitialStatusFilter, setSourcesInitialStatusFilter] = useState<SourceStatusFilter>('all')
  const [shortcutsOpen, setShortcutsOpen] = useState(false)
  const [signOutConfirm, setSignOutConfirm] = useState<{ hasCapture: boolean; hasReview: boolean } | null>(null)
  const [viewAnnouncement, setViewAnnouncement] = useState('')
  const activeUserIdRef = useRef<string | null>(null)
  const dueSummaryRequestRef = useRef(0)
  const consentRequestRef = useRef(0)
  const mainRef = useRef<HTMLElement | null>(null)
  const pendingFocusMainRef = useRef(false)
  const completedSummaryDueCountRef = useRef<number | null>(null)
  const pendingCaptureCompletedDueRef = useRef(false)

  const viewRef = useRef(view)
  const consentRef = useRef(consent)
  const hasActiveReviewSessionRef = useRef(hasActiveReviewSession)
  const hasCompletedReviewSessionRef = useRef(hasCompletedReviewSession)
  const dueCount = dueSummary?.due ?? 0
  const dueCountRef = useRef(dueCount)

  useEffect(() => {
    viewRef.current = view
  }, [view])
  useEffect(() => {
    consentRef.current = consent
  }, [consent])
  useEffect(() => {
    hasActiveReviewSessionRef.current = hasActiveReviewSession
  }, [hasActiveReviewSession])
  useEffect(() => {
    hasCompletedReviewSessionRef.current = hasCompletedReviewSession
  }, [hasCompletedReviewSession])
  useEffect(() => {
    dueCountRef.current = dueCount
  }, [dueCount])

  const clearCompletedReviewSummary = useCallback(() => {
    hasCompletedReviewSessionRef.current = false
    setHasCompletedReviewSession(false)
    completedSummaryDueCountRef.current = null
    pendingCaptureCompletedDueRef.current = false
  }, [])

  const applyDueCountUpdate = useCallback((nextDue: number) => {
    dueCountRef.current = nextDue
    if (pendingCaptureCompletedDueRef.current) {
      pendingCaptureCompletedDueRef.current = false
      completedSummaryDueCountRef.current = nextDue
      return
    }
    const baseline = completedSummaryDueCountRef.current
    if (baseline !== null && nextDue > baseline) {
      hasCompletedReviewSessionRef.current = false
      setHasCompletedReviewSession(false)
      completedSummaryDueCountRef.current = null
    }
  }, [])

  const refreshDueSummary = useCallback((token: string) => {
    const requestId = ++dueSummaryRequestRef.current
    Promise.allSettled([getProgressDashboard(token), getDueSummary(token)])
      .then(([dashboardResult, dueResult]) => {
        if (dueSummaryRequestRef.current !== requestId) return
        const duePayload = dueResult.status === 'fulfilled' ? dueResult.value : null
        if (dashboardResult.status === 'fulfilled') {
          const dashboard = dashboardResult.value
          setDueSummary({
            due: dashboard.counts.due.due,
            overdue: dashboard.counts.due.overdue,
            activeRetrievalItems: dashboard.counts.activeRetrievalItems,
            upcomingNewCount: duePayload?.upcomingNewCount ?? 0,
            nextDueAt: duePayload?.nextDueAt ?? dashboard.upcomingSchedule?.nextDueAt ?? null,
            topics: duePayload?.topics,
          })
          applyDueCountUpdate(dashboard.counts.due.due)
          setDueSummaryError('')
        } else if (duePayload) {
          setDueSummary({
            due: duePayload.totalDueCount,
            overdue: duePayload.overdueCount,
            activeRetrievalItems: duePayload.totalDueCount,
            upcomingNewCount: duePayload.upcomingNewCount ?? 0,
            nextDueAt: duePayload.nextDueAt ?? null,
            topics: duePayload.topics,
          })
          applyDueCountUpdate(duePayload.totalDueCount)
          setDueSummaryError('')
        } else {
          setDueSummaryError("Couldn't check due recalls.")
        }
      })
  }, [applyDueCountUpdate])

  const refreshConsent = useCallback((token: string) => {
    const consentRequestId = ++consentRequestRef.current
    getProviderConsent(token)
      .then((status) => {
        if (consentRequestRef.current === consentRequestId) {
          setConsent(status)
          setConsentError('')
        }
      })
      .catch(() => {
        if (consentRequestRef.current === consentRequestId) {
          setConsentError("Couldn't check AI privacy settings.")
        }
      })
  }, [])

  useEffect(() => {
    if (!auth) return
    const { data: { subscription } } = auth.onAuthStateChange((_event, nextSession) => {
      const previousUserId = activeUserIdRef.current
      const nextUserId = nextSession?.user.id ?? null
      const userChanged = nextUserId !== previousUserId
      activeUserIdRef.current = nextUserId
      setSession(nextSession)
      setLoading(false)
      setError('')
      if (userChanged) {
        if (previousUserId !== null && previousUserId !== nextUserId) {
          clearReviewDrafts()
          clearCaptureDrafts()
        }
        syncReviewDraftOwner(nextUserId)
        syncCaptureDraftOwner(nextUserId)
        dueSummaryRequestRef.current += 1
        consentRequestRef.current += 1
        setConsent(null)
        setConsentError('')
        setConsentDismissed(false)
        setHasShownConsentModal(false)
        setDueSummary(null)
        setDueSummaryError('')
        setCapturedSources([])
        setSelectedSource(null)
        setSignOutConfirm(null)
        setShortcutsOpen(false)
        setHasActiveReviewSession(false)
        clearCompletedReviewSummary()
        setSourcesInitialStatusFilter('all')
        if (previousUserId !== null) {
          setDeepLinkSourceId(null)
          setView('workspace')
          setHasOpenedReview(false)
        }
        setAutoStartReview(false)
        setSelectedConceptId(null)
        setSelectedConceptName(null)
        setIncludeEarlyNew(false)
      }
    })
    return () => subscription.unsubscribe()
  }, [clearCompletedReviewSummary])

  useEffect(() => {
    if (typeof window === 'undefined') return
    function handlePopState() {
      const params = new URLSearchParams(window.location.search)
      const nextView = initialViewFromUrl()
      setSourcesInitialStatusFilter('all')
      setView(nextView)
      if (nextView === 'review') {
        setHasOpenedReview(true)
      }
      if (nextView === 'settings' && consentRef.current && !consentRef.current.isGranted) {
        setHasShownConsentModal(true)
      }
      if (nextView === 'sources') {
        const nextSourceId = params.get('sourceId')?.trim() || null
        setDeepLinkSourceId(nextSourceId)
        if (!nextSourceId) {
          setSelectedSource(null)
        } else {
          setSelectedSource((current) => (current?.id === nextSourceId ? current : null))
        }
      } else {
        setDeepLinkSourceId(null)
        setSelectedSource(null)
      }
    }
    window.addEventListener('popstate', handlePopState)
    return () => window.removeEventListener('popstate', handlePopState)
  }, [])

  useEffect(() => {
    if (typeof window === 'undefined') return
    function handleKeyDown(event: KeyboardEvent) {
      if (!session) return
      if (event.key !== '?' || event.ctrlKey || event.metaKey || event.altKey) return
      if (isTypingElement(event.target)) return
      if (shortcutsOpen || signOutConfirm || document.querySelector('[role="dialog"]')) return
      event.preventDefault()
      setShortcutsOpen(true)
    }
    window.addEventListener('keydown', handleKeyDown)
    return () => window.removeEventListener('keydown', handleKeyDown)
  }, [session, shortcutsOpen, signOutConfirm])

  useEffect(() => {
    if (!pendingFocusMainRef.current) return
    pendingFocusMainRef.current = false
    mainRef.current?.focus({ preventScroll: true })
  }, [view])

  const sessionUserId = session?.user.id ?? null
  const sessionToken = session?.access_token ?? null
  const latestTokenRef = useRef(sessionToken)
  useEffect(() => {
    latestTokenRef.current = sessionToken
  }, [sessionToken])

  useEffect(() => {
    if (!sessionUserId || !latestTokenRef.current) return
    const token = latestTokenRef.current
    refreshConsent(token)
    refreshDueSummary(token)
    return () => {
      consentRequestRef.current += 1
      dueSummaryRequestRef.current += 1
    }
  }, [sessionUserId, refreshConsent, refreshDueSummary])

  useEffect(() => {
    if (dueSummary && dueSummary.due > 0) {
      document.title = `(${dueSummary.due}) ${baseTitle}`
    } else {
      document.title = baseTitle
    }
    return () => { document.title = baseTitle }
  }, [dueSummary])

  async function signOut() {
    if (!auth) return
    setSignOutConfirm(null)
    try {
      const { error: signOutError } = await auth.signOut()
      if (signOutError) throw signOutError
    } catch (reason) {
      setError(message(reason))
    }
  }

  function handleSignOutClick() {
    const userId = session?.user.id ?? null
    const hasCapture = hasCaptureDraft(userId)
    const hasReview = hasReviewDraft(userId)
    if (hasCapture || hasReview) {
      setSignOutConfirm({ hasCapture, hasReview })
      return
    }
    void signOut()
  }

  const announceViewSwitch = useCallback((nextView: WorkspaceView) => {
    if (nextView === viewRef.current) return
    pendingFocusMainRef.current = true
    setViewAnnouncement(VIEW_ANNOUNCEMENTS[nextView])
  }, [])

  const openCapture = useCallback(() => {
    if (viewRef.current !== 'workspace' && latestTokenRef.current) {
      refreshDueSummary(latestTokenRef.current)
    }
    setDeepLinkSourceId(null)
    setSelectedSource(null)
    setSourcesInitialStatusFilter('all')
    setView('workspace')
    syncViewHistory('workspace')
    announceViewSwitch('workspace')
  }, [announceViewSwitch, refreshDueSummary])

  const openSources = useCallback((sourceToReview: LearningSource | null = null, statusFilter: SourceStatusFilter = 'all') => {
    setDeepLinkSourceId(null)
    setSelectedSource(sourceToReview)
    setSourcesInitialStatusFilter(statusFilter)
    setView('sources')
    syncViewHistory('sources', sourceToReview)
    announceViewSwitch('sources')
  }, [announceViewSwitch])

  const openReview = useCallback((
    autoStart: boolean,
    conceptId: string | null = null,
    earlyNew = false,
    conceptName: string | null = null,
  ) => {
    setDeepLinkSourceId(null)
    setSelectedSource(null)
    setSourcesInitialStatusFilter('all')
    setSelectedConceptId(conceptId)
    setSelectedConceptName(conceptName)
    setIncludeEarlyNew(earlyNew)
    setAutoStartReview(autoStart)
    setHasOpenedReview(true)
    clearCompletedReviewSummary()
    setReviewLaunchId((current) => current + 1)
    setView('review')
    syncViewHistory('review')
    announceViewSwitch('review')
  }, [announceViewSwitch, clearCompletedReviewSummary])

  const handleSelectView = useCallback((nextView: WorkspaceView) => {
    if (nextView === 'workspace') {
      openCapture()
    } else if (nextView === 'sources') {
      openSources(null)
    } else if (nextView === 'review') {
      if (hasActiveReviewSessionRef.current || hasCompletedReviewSessionRef.current) {
        setDeepLinkSourceId(null)
        setSelectedSource(null)
        setSourcesInitialStatusFilter('all')
        setView('review')
        syncViewHistory('review')
        announceViewSwitch('review')
      } else {
        openReview(dueCountRef.current > 0)
      }
    } else {
      if (nextView === 'settings' && consentRef.current && !consentRef.current.isGranted) {
        setHasShownConsentModal(true)
      }
      setDeepLinkSourceId(null)
      setSelectedSource(null)
      setSourcesInitialStatusFilter('all')
      setView(nextView)
      syncViewHistory(nextView)
      announceViewSwitch(nextView)
    }
  }, [announceViewSwitch, openCapture, openReview, openSources])

  const handleDeepLinkResolved = useCallback(() => {
    setDeepLinkSourceId(null)
  }, [])

  const handleCaptureOpenConsent = useCallback(() => {
    if (consentRef.current && !consentRef.current.isGranted) {
      setConsentDismissed(false)
    } else {
      handleSelectView('settings')
    }
  }, [handleSelectView])

  const handleSourceCaptured = useCallback((savedSource: LearningSource) => {
    setCapturedSources((current) => [
      savedSource,
      ...current.filter((existing) => existing.id !== savedSource.id),
    ])
  }, [])

  const handleSourceProcessed = useCallback(() => {
    clearCompletedReviewSummary()
    if (latestTokenRef.current) {
      refreshDueSummary(latestTokenRef.current)
    }
  }, [clearCompletedReviewSummary, refreshDueSummary])

  const handleOpenSourcesDefault = useCallback(() => {
    openSources(null)
  }, [openSources])

  const handleReviewSource = useCallback((savedSource: LearningSource) => {
    openSources(savedSource)
  }, [openSources])

  const handleStartEarlyPractice = useCallback(() => {
    openReview(true, null, true)
  }, [openReview])

  const handleReviewActiveSessionChange = useCallback((active: boolean) => {
    hasActiveReviewSessionRef.current = active
    setHasActiveReviewSession(active)
    if (active) {
      clearCompletedReviewSummary()
    }
  }, [clearCompletedReviewSummary])

  const handleOpenProgress = useCallback(() => {
    handleSelectView('progress')
  }, [handleSelectView])

  const handleReviewSessionComplete = useCallback(() => {
    hasCompletedReviewSessionRef.current = true
    setHasCompletedReviewSession(true)
    pendingCaptureCompletedDueRef.current = true
    if (latestTokenRef.current) {
      refreshDueSummary(latestTokenRef.current)
    }
  }, [refreshDueSummary])

  const subjectSuggestionsKey = useMemo(() => {
    const unique = new Set<string>()
    for (const item of capturedSources) {
      if (item.subject?.trim()) unique.add(item.subject.trim())
    }
    for (const item of dueSummary?.topics ?? []) {
      if (item.subject?.trim()) unique.add(item.subject.trim())
    }
    return JSON.stringify(Array.from(unique).sort((a, b) => a.localeCompare(b)))
  }, [capturedSources, dueSummary?.topics])
  const subjectSuggestions = useMemo(() => JSON.parse(subjectSuggestionsKey) as string[], [subjectSuggestionsKey])

  const topicSuggestionsKey = useMemo(() => {
    const unique = new Set<string>()
    for (const item of capturedSources) {
      if (item.topic?.trim()) unique.add(item.topic.trim())
    }
    for (const item of dueSummary?.topics ?? []) {
      if (item.topic?.trim()) unique.add(item.topic.trim())
    }
    return JSON.stringify(Array.from(unique).sort((a, b) => a.localeCompare(b)))
  }, [capturedSources, dueSummary?.topics])
  const topicSuggestions = useMemo(() => JSON.parse(topicSuggestionsKey) as string[], [topicSuggestionsKey])

  const showActiveReviewIndicator = hasActiveReviewSession && view !== 'review'

  const navItems: NavItem[] = [
    { view: 'workspace', label: 'Capture' },
    { view: 'sources', label: 'Sources' },
    { view: 'review', label: 'Review', badgeCount: dueCount, hasActiveIndicator: showActiveReviewIndicator },
    { view: 'progress', label: 'Progress' },
    { view: 'settings', label: 'Settings' },
  ]

  const showConsentModal = Boolean(session && view !== 'settings' && consent && !consent.isGranted && !consentDismissed)

  const signOutDraftDescription = signOutConfirm
    ? signOutConfirm.hasCapture && signOutConfirm.hasReview
      ? 'You have unsaved capture notes and an unsaved review answer.'
      : signOutConfirm.hasCapture
        ? 'You have unsaved capture notes.'
        : 'You have an unsaved review answer.'
    : ''

  return (
    <Box
      sx={{
        minHeight: '100vh',
        bgcolor: 'background.default',
        pb: isMobile && session ? 0 : 'env(safe-area-inset-bottom, 0px)',
      }}
    >
      <Box
        component="a"
        href="#main-content"
        sx={{
          position: 'fixed',
          top: 8,
          left: 8,
          zIndex: 1400,
          px: 2,
          py: 1.25,
          borderRadius: 2,
          bgcolor: 'primary.main',
          color: 'primary.contrastText',
          fontWeight: 600,
          fontSize: '0.875rem',
          textDecoration: 'none',
          transform: 'translateY(-160%)',
          '&:focus': {
            transform: 'translateY(0)',
            outline: (t) => `2px solid ${t.palette.primary.light}`,
            outlineOffset: 2,
          },
        }}
      >
        Skip to main content
      </Box>

      <Box
        component="span"
        aria-live="polite"
        aria-atomic="true"
        sx={{
          position: 'absolute',
          width: 1,
          height: 1,
          p: 0,
          m: -1,
          overflow: 'hidden',
          clip: 'rect(0, 0, 0, 0)',
          whiteSpace: 'nowrap',
          border: 0,
        }}
      >
        {viewAnnouncement}
      </Box>

      <Box
        component="header"
        sx={{
          bgcolor: 'background.paper',
          borderBottom: 1,
          borderColor: 'divider',
          position: 'sticky',
          top: 0,
          zIndex: 10,
          pt: 'env(safe-area-inset-top, 0px)',
          pl: 'env(safe-area-inset-left, 0px)',
          pr: 'env(safe-area-inset-right, 0px)',
        }}
      >
        <Container maxWidth="md" sx={{ py: 1.25 }}>
          <Stack
            direction="row"
            spacing={2}
            sx={{ alignItems: 'center', justifyContent: 'space-between' }}
          >
            <Stack direction="row" spacing={1.25} sx={{ alignItems: 'center', minWidth: 0 }}>
              <BrandMark />
              <Typography
                component="span"
                variant="h6"
                sx={{
                  fontWeight: 650,
                  letterSpacing: '-0.02em',
                  whiteSpace: 'nowrap',
                  overflow: 'hidden',
                  textOverflow: 'ellipsis',
                }}
              >
                {isMobile ? 'Learning' : 'Learning Workspace'}
              </Typography>
            </Stack>

            <Stack direction="row" spacing={0.5} sx={{ alignItems: 'center', flexShrink: 0 }}>
              {session && !isMobile && (
                <Stack
                  component="nav"
                  aria-label="Primary navigation"
                  direction="row"
                  spacing={0.5}
                  sx={{ alignItems: 'center', flexShrink: 0 }}
                >
                  {navItems.map((item) => {
                    const isActive = view === item.view
                    const buttonLabel = item.view === 'review' && item.badgeCount && item.badgeCount > 0
                      ? `Review (${item.badgeCount})`
                      : item.label
                    const ariaLabel = item.hasActiveIndicator
                      ? `${buttonLabel}, active session`
                      : undefined
                    return (
                      <Button
                        key={item.view}
                        size="small"
                        variant={isActive ? 'contained' : 'text'}
                        color={isActive ? 'primary' : 'inherit'}
                        aria-current={isActive ? 'page' : undefined}
                        aria-label={ariaLabel}
                        onClick={() => handleSelectView(item.view)}
                        sx={{ whiteSpace: 'nowrap', minHeight: 40, px: 1.5, fontVariantNumeric: 'tabular-nums', gap: 0.75 }}
                      >
                        <span>{buttonLabel}</span>
                        {item.hasActiveIndicator && (
                          <Box
                            component="span"
                            aria-hidden="true"
                            sx={{
                              width: 7,
                              height: 7,
                              borderRadius: '50%',
                              bgcolor: 'primary.main',
                              flexShrink: 0,
                            }}
                          />
                        )}
                      </Button>
                    )
                  })}
                </Stack>
              )}

              {session ? (
                <IconButton
                  type="button"
                  size="small"
                  color="inherit"
                  aria-label="Keyboard shortcuts and FSRS guide"
                  onClick={() => setShortcutsOpen(true)}
                  sx={{ minWidth: { xs: 44, md: 40 }, minHeight: { xs: 44, md: 40 }, color: 'text.secondary' }}
                >
                  <HelpIcon />
                </IconButton>
              ) : (
                <IconButton
                  type="button"
                  size="small"
                  color="inherit"
                  aria-label={mode === 'dark' ? 'Switch to light mode' : 'Switch to dark mode'}
                  onClick={toggleMode}
                  sx={{ minWidth: 44, minHeight: 44, color: 'text.secondary' }}
                >
                  <ThemeToggleIcon mode={mode} />
                </IconButton>
              )}
            </Stack>
          </Stack>
        </Container>
      </Box>

      <Container
        ref={mainRef}
        id="main-content"
        component="main"
        tabIndex={-1}
        maxWidth="md"
        sx={{
          pt: { xs: 2.5, sm: 4 },
          pb: isMobile && session ? 'calc(84px + env(safe-area-inset-bottom, 0px))' : 4,
          pl: 'max(16px, env(safe-area-inset-left, 0px))',
          pr: 'max(16px, env(safe-area-inset-right, 0px))',
          '&:focus': { outline: 'none' },
        }}
      >
        {!auth ? (
          <Alert severity="error">Sign-in is currently unavailable. Please try again later.</Alert>
        ) : loading ? (
          <Stack spacing={2} role="status" aria-label="Loading session">
            <Typography color="text.secondary">Loading session…</Typography>
            <Skeleton variant="rounded" height={72} sx={{ borderRadius: 3 }} />
            <Skeleton variant="rounded" height={220} sx={{ borderRadius: 4 }} />
          </Stack>
        ) : session ? (
          <Stack spacing={3}>
            {error && <Alert severity="error">{error}</Alert>}

            {dueSummaryError && (
              <Alert
                severity="warning"
                action={
                  <Button
                    color="inherit"
                    size="small"
                    sx={{ minHeight: 44, whiteSpace: 'nowrap' }}
                    onClick={() => refreshDueSummary(session.access_token)}
                  >
                    Retry
                  </Button>
                }
                sx={{ alignItems: 'center' }}
              >
                {dueSummaryError}
              </Alert>
            )}

            {consentError && (
              <Alert
                severity="warning"
                action={
                  <Button
                    color="inherit"
                    size="small"
                    sx={{ minHeight: 44, whiteSpace: 'nowrap' }}
                    onClick={() => refreshConsent(session.access_token)}
                  >
                    Retry
                  </Button>
                }
                sx={{ alignItems: 'center' }}
              >
                {consentError}
              </Alert>
            )}

            {(hasShownConsentModal || showConsentModal) && consent && (
              <Suspense fallback={null}>
                <LazyProviderConsentModal
                  token={session.access_token}
                  consent={consent}
                  open={showConsentModal}
                  onGranted={(updated) => {
                    setHasShownConsentModal(true)
                    setConsent(updated)
                  }}
                  onDismiss={() => {
                    setHasShownConsentModal(true)
                    setConsentDismissed(true)
                  }}
                />
              </Suspense>
            )}

            <Box sx={{ display: view === 'workspace' ? 'block' : 'none' }}>
              <Stack spacing={3}>
                <DueReviewStrip
                  summary={dueSummary}
                  onStartReview={(conceptId, earlyNew, conceptName) =>
                    openReview(true, conceptId ?? null, earlyNew ?? false, conceptName ?? null)}
                />
                <CaptureCard
                  key={`${session.user.id}-capture`}
                  token={session.access_token}
                  userId={session.user.id}
                  isVisible={view === 'workspace'}
                  consentGranted={consent ? consent.isGranted : null}
                  subjectSuggestions={subjectSuggestions}
                  topicSuggestions={topicSuggestions}
                  onOpenConsent={handleCaptureOpenConsent}
                  onSourceCaptured={handleSourceCaptured}
                  onSourceProcessed={handleSourceProcessed}
                  onOpenSources={handleOpenSourcesDefault}
                  onReviewSource={handleReviewSource}
                  onPracticeNow={handleStartEarlyPractice}
                />
              </Stack>
            </Box>

            {view === 'sources' && (
              <Suspense fallback={<SourcesViewFallback />}>
                <LazySourcesPage
                  key={`${session.user.id}-sources-page`}
                  token={session.access_token}
                  recentlyCaptured={capturedSources}
                  selectedSource={selectedSource}
                  initialSourceId={deepLinkSourceId}
                  initialStatusFilter={sourcesInitialStatusFilter}
                  onDeepLinkResolved={handleDeepLinkResolved}
                  onSelectSource={(next) => openSources(next)}
                  onNavigateToCapture={openCapture}
                  onKnowledgeChanged={() => {
                    clearCompletedReviewSummary()
                    refreshDueSummary(session.access_token)
                  }}
                  onSourceDeleted={(sourceId) => {
                    setCapturedSources((current) => current.filter((item) => item.id !== sourceId))
                    setSelectedSource((current) => (current?.id === sourceId ? null : current))
                    clearCompletedReviewSummary()
                    refreshDueSummary(session.access_token)
                  }}
                />
              </Suspense>
            )}

            {(hasOpenedReview || view === 'review') && (
              <Box sx={{ display: view === 'review' ? 'block' : 'none' }}>
                <Suspense fallback={<ReviewViewFallback />}>
                  <LazyReviewFlow
                    key={`${session.user.id}-review-${reviewLaunchId}-${selectedConceptId ?? 'daily'}-${includeEarlyNew ? 'early' : 'due'}`}
                    token={session.access_token}
                    userId={session.user.id}
                    autoStart={autoStartReview}
                    isVisible={view === 'review'}
                    conceptId={selectedConceptId}
                    conceptName={selectedConceptName}
                    includeEarlyNew={includeEarlyNew}
                    dueCount={dueSummary?.due ?? null}
                    overdueCount={dueSummary?.overdue ?? null}
                    upcomingNewCount={dueSummary?.upcomingNewCount ?? 0}
                    activeRetrievalItems={dueSummary?.activeRetrievalItems ?? null}
                    nextDueAt={dueSummary?.nextDueAt ?? null}
                    onActiveSessionChange={handleReviewActiveSessionChange}
                    onStartEarlyPractice={handleStartEarlyPractice}
                    onOpenCapture={openCapture}
                    onOpenSources={handleOpenSourcesDefault}
                    onOpenProgress={handleOpenProgress}
                    onSessionComplete={handleReviewSessionComplete}
                  />
                </Suspense>
              </Box>
            )}

            {view === 'progress' && (
              <Suspense fallback={<ProgressViewFallback />}>
                <LazyProgressDashboard
                  key={`${session.user.id}-progress`}
                  token={session.access_token}
                  onStartReview={() => openReview(true)}
                  onStartConceptReview={(conceptId, conceptName) => openReview(true, conceptId, false, conceptName)}
                  onOpenSourcesNeedsReview={() => openSources(null, 'needs-review')}
                  onOpenCapture={openCapture}
                />
              </Suspense>
            )}

            {view === 'settings' && (
              <Stack component="section" spacing={2.5} aria-labelledby="settings-heading">
                <Box>
                  <Typography id="settings-heading" component="h1" variant="h4">Settings</Typography>
                  <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
                    Adjust appearance, recall workload, reminders, privacy consent, and account access.
                  </Typography>
                </Box>
                <SectionPaper>
                  <Suspense fallback={<SettingsPanelFallback height={72} label="Loading appearance settings" />}>
                    <LazyAppearanceSettings />
                  </Suspense>
                </SectionPaper>
                <Suspense
                  fallback={(
                    <SectionPaper>
                      <SettingsPanelFallback height={164} label="Loading review preferences" />
                    </SectionPaper>
                  )}
                >
                  <LazyReviewPreferencesSettings key={`${session.user.id}-preferences`} token={session.access_token} />
                </Suspense>
                <SectionPaper>
                  <Suspense fallback={<SettingsPanelFallback height={124} label="Loading AI privacy settings" />}>
                    <LazyProviderConsentSettings
                      key={`${session.user.id}-provider-consent`}
                      token={session.access_token}
                      onConsentChange={(next) => {
                        setConsent(next)
                        setConsentError('')
                      }}
                    />
                  </Suspense>
                </SectionPaper>
                <SectionPaper>
                  <Stack component="section" aria-labelledby="account-settings-heading" spacing={2}>
                    <Box>
                      <Typography id="account-settings-heading" component="h2" variant="h5">Account</Typography>
                      <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
                        {session.user.email
                          ? `Signed in as ${session.user.email}.`
                          : 'Manage your current session.'}
                      </Typography>
                    </Box>
                    <Box>
                      <Button
                        type="button"
                        variant="outlined"
                        color="secondary"
                        sx={{ minHeight: 44, width: { xs: '100%', sm: 'auto' } }}
                        onClick={handleSignOutClick}
                      >
                        Sign out
                      </Button>
                    </Box>
                  </Stack>
                </SectionPaper>
              </Stack>
            )}
          </Stack>
        ) : (
          <AuthForm />
        )}
      </Container>

      {session && isMobile && <MobileBottomNav items={navItems} currentView={view} onSelectView={handleSelectView} />}

      <ShortcutsHelpDialog open={shortcutsOpen} onClose={() => setShortcutsOpen(false)} />

      <Dialog
        open={Boolean(signOutConfirm)}
        onClose={() => setSignOutConfirm(null)}
        aria-labelledby="sign-out-confirm-title"
      >
        <DialogTitle id="sign-out-confirm-title">Sign out with unsaved drafts?</DialogTitle>
        <DialogContent>
          <Typography variant="body2" color="text.secondary">
            {signOutDraftDescription} Signing out will clear your unsaved drafts from this browser.
          </Typography>
        </DialogContent>
        <DialogActions sx={{ px: 3, pb: 2 }}>
          <Button onClick={() => setSignOutConfirm(null)} autoFocus sx={{ minHeight: 44 }}>
            Cancel
          </Button>
          <Button
            color="error"
            variant="contained"
            onClick={() => void signOut()}
            sx={{ minHeight: 44 }}
          >
            Sign out and clear drafts
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  )
}

function App() {
  return (
    <ThemeModeProvider>
      <AppContent />
    </ThemeModeProvider>
  )
}

export default App
