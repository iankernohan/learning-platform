import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { FormEvent, ReactNode } from 'react'
import type { Session } from '@supabase/supabase-js'
import {
  Alert,
  Badge,
  Box,
  Button,
  Chip,
  Container,
  Paper,
  Stack,
  TextField,
  Typography,
  useMediaQuery,
} from '@mui/material'
import { alpha, useTheme } from '@mui/material/styles'
import { auth } from './auth'
import { CaptureCard } from './CaptureCard'
import { SourcesPage } from './SourcesPage'
import { ReviewFlow } from './ReviewFlow'
import { ProgressDashboard } from './ProgressDashboard'
import { ReviewPreferencesSettings } from './ReviewPreferencesSettings'
import { ProviderConsentModal, ProviderConsentSettings } from './ProviderConsentSettings'
import { AppearanceSettings } from './AppearanceSettings'
import { ThemeModeProvider } from './themeMode'
import { getProviderConsent } from './providerConsent'
import { getProgressDashboard } from './progress'
import type { ProviderConsent } from './providerConsent'
import { clearReviewDrafts, getDueSummary, syncReviewDraftOwner } from './reviewSessions'
import type { DueTopicSummary } from './reviewSessions'
import { clearCaptureDrafts, syncCaptureDraftOwner } from './captureDraft'
import type { LearningSource } from './sources'
import { formatRelativeRecallTime, formatScheduleDateAutoYear } from './fsrsScheduleFormat'

type WorkspaceView = 'workspace' | 'sources' | 'review' | 'progress' | 'settings'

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

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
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
        borderRadius: 1.75,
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
          <path d="m12.83 2.18a2 2 0 0 0-1.66 0L2.6 6.08a1 1 0 0 0 0 1.83l8.58 3.91a2 2 0 0 0 1.66 0l8.58-3.9a1 1 0 0 0 0-1.83Z" />
          <path d="m22 12.5-8.97 4.08a2 2 0 0 1-1.66 0L2 12.5" />
          <path d="m22 17.5-8.97 4.08a2 2 0 0 1-1.66 0L2 17.5" />
        </svg>
      )
    case 'review':
      return (
        <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="M9.937 15.5A2 2 0 0 0 8.5 14.063l-6.135-1.582a.5.5 0 0 1 0-.962L8.5 9.936A2 2 0 0 0 9.937 8.5l1.582-6.135a.5.5 0 0 1 .963 0L14.063 8.5A2 2 0 0 0 15.5 9.937l6.135 1.581a.5.5 0 0 1 0 .964L15.5 14.063a2 2 0 0 0-1.437 1.437l-1.582 6.135a.5.5 0 0 1-.963 0z" />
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
          <line x1="4" x2="4" y1="21" y2="14" />
          <line x1="4" x2="4" y1="10" y2="3" />
          <line x1="12" x2="12" y1="21" y2="12" />
          <line x1="12" x2="12" y1="8" y2="3" />
          <line x1="20" x2="20" y1="21" y2="16" />
          <line x1="20" x2="20" y1="12" y2="3" />
          <line x1="2" x2="6" y1="14" y2="14" />
          <line x1="10" x2="14" y1="8" y2="8" />
          <line x1="18" x2="22" y1="16" y2="16" />
        </svg>
      )
  }
}

function AuthForm() {
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState('')
  const [error, setError] = useState('')

  async function submit(signUp: boolean) {
    if (!auth) return
    setBusy(true)
    setError('')
    setNotice('')
    try {
      const result = signUp
        ? await auth.signUp({ email, password })
        : await auth.signInWithPassword({ email, password })
      if (result.error) throw result.error
      if (signUp && !result.data.session) setNotice('Check your email to confirm your account, then sign in.')
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Paper
      variant="outlined"
      sx={{
        mt: { xs: 2, sm: 6 },
        p: { xs: 2.5, sm: 4 },
        maxWidth: 420,
        mx: 'auto',
        borderRadius: 3,
      }}
    >
      <Box component="form" onSubmit={(event: FormEvent) => { event.preventDefault(); void submit(false) }}>
        <Stack spacing={2.5}>
          <Stack spacing={1}>
            <Stack direction="row" spacing={1.25} sx={{ alignItems: 'center' }}>
              <BrandMark />
              <Typography component="h2" variant="h5">Sign in or sign up</Typography>
            </Stack>
            <Typography variant="body2" color="text.secondary">
              Capture learning notes and retain them through spaced retrieval practice.
            </Typography>
          </Stack>
          {error && <Alert severity="error">{error}</Alert>}
          {notice && <Alert severity="info">{notice}</Alert>}
          <TextField
            label="Email"
            type="email"
            required
            fullWidth
            autoComplete="email"
            value={email}
            onChange={(event) => setEmail(event.target.value)}
          />
          <TextField
            label="Password"
            type="password"
            required
            fullWidth
            autoComplete="current-password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
          />
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
            <Button type="submit" variant="contained" disabled={busy} fullWidth sx={{ minHeight: 44 }}>
              Sign in
            </Button>
            <Button
              type="button"
              variant="outlined"
              disabled={busy}
              fullWidth
              sx={{ minHeight: 44 }}
              onClick={() => {
                if (!email || !password) { setError('Enter your email and password.'); return }
                void submit(true)
              }}
            >
              Sign up
            </Button>
          </Stack>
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
          borderRadius: 2.5,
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
              <Chip size="small" color="warning" variant="outlined" label={`${summary.overdue} overdue`} />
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
            Practice new items
          </Button>
        )}
      </Box>
    )
  }

  return null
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

interface NavItem {
  view: WorkspaceView
  label: string
  badgeCount?: number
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
          const accessibleLabel = hasBadge
            ? `${item.label}, ${item.badgeCount} due`
            : item.label
          const icon: ReactNode = hasBadge ? (
            <Badge
              badgeContent={item.badgeCount}
              color="primary"
              max={99}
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
                minHeight: 'calc(56px + env(safe-area-inset-bottom, 0px))',
                px: 0.5,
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
                  fontSize: '0.72rem',
                  fontWeight: isActive ? 600 : 500,
                  lineHeight: 1.2,
                  whiteSpace: 'nowrap',
                  overflow: 'hidden',
                  textOverflow: 'ellipsis',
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
  const isMobile = useMediaQuery(theme.breakpoints.down('md'), { noSsr: true })
  const [session, setSession] = useState<Session | null>(null)
  const [loading, setLoading] = useState(Boolean(auth))
  const [error, setError] = useState('')
  const [view, setView] = useState<WorkspaceView>(() => initialViewFromUrl())
  const [hasOpenedReview, setHasOpenedReview] = useState(() => initialViewFromUrl() === 'review')
  const [hasActiveReviewSession, setHasActiveReviewSession] = useState(false)
  const [reviewLaunchId, setReviewLaunchId] = useState(0)
  const [autoStartReview, setAutoStartReview] = useState(false)
  const [selectedConceptId, setSelectedConceptId] = useState<string | null>(null)
  const [selectedConceptName, setSelectedConceptName] = useState<string | null>(null)
  const [includeEarlyNew, setIncludeEarlyNew] = useState(false)
  const [consent, setConsent] = useState<ProviderConsent | null>(null)
  const [consentDismissed, setConsentDismissed] = useState(false)
  const [dueSummary, setDueSummary] = useState<DueSummary | null>(null)
  const [capturedSources, setCapturedSources] = useState<LearningSource[]>([])
  const [selectedSource, setSelectedSource] = useState<LearningSource | null>(null)
  const activeUserIdRef = useRef<string | null>(null)
  const dueSummaryRequestRef = useRef(0)
  const consentRequestRef = useRef(0)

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
        } else if (duePayload) {
          setDueSummary({
            due: duePayload.totalDueCount,
            overdue: duePayload.overdueCount,
            activeRetrievalItems: duePayload.totalDueCount,
            upcomingNewCount: duePayload.upcomingNewCount ?? 0,
            nextDueAt: duePayload.nextDueAt ?? null,
            topics: duePayload.topics,
          })
        } else {
          setDueSummary(null)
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
        setConsentDismissed(false)
        setDueSummary(null)
        setCapturedSources([])
        setSelectedSource(null)
        setHasActiveReviewSession(false)
        if (previousUserId !== null) {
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
  }, [])

  useEffect(() => {
    if (typeof window === 'undefined') return
    function handlePopState() {
      const params = new URLSearchParams(window.location.search)
      const nextView = initialViewFromUrl()
      setView(nextView)
      if (nextView === 'review') {
        setHasOpenedReview(true)
      }
      if (nextView !== 'sources' || !params.get('sourceId')) {
        setSelectedSource(null)
      }
    }
    window.addEventListener('popstate', handlePopState)
    return () => window.removeEventListener('popstate', handlePopState)
  }, [])

  const sessionUserId = session?.user.id ?? null
  const sessionToken = session?.access_token ?? null
  const latestTokenRef = useRef(sessionToken)
  useEffect(() => {
    latestTokenRef.current = sessionToken
  }, [sessionToken])

  useEffect(() => {
    if (!sessionUserId || !latestTokenRef.current) return
    const token = latestTokenRef.current
    const consentRequestId = ++consentRequestRef.current
    getProviderConsent(token)
      .then((status) => {
        if (consentRequestRef.current === consentRequestId) {
          setConsent(status)
        }
      })
      .catch(() => {
        if (consentRequestRef.current === consentRequestId) {
          setConsent(null)
        }
      })
    refreshDueSummary(token)
    return () => {
      consentRequestRef.current += 1
      dueSummaryRequestRef.current += 1
    }
  }, [sessionUserId, refreshDueSummary])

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
    try {
      const { error: signOutError } = await auth.signOut()
      if (signOutError) throw signOutError
    } catch (reason) {
      setError(message(reason))
    }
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

  function openCapture() {
    if (view !== 'workspace' && session) {
      refreshDueSummary(session.access_token)
    }
    setSelectedSource(null)
    setView('workspace')
    syncViewHistory('workspace')
  }

  function openSources(sourceToReview: LearningSource | null = null) {
    setSelectedSource(sourceToReview)
    setView('sources')
    syncViewHistory('sources', sourceToReview)
  }

  function openReview(
    autoStart: boolean,
    conceptId: string | null = null,
    earlyNew = false,
    conceptName: string | null = null,
  ) {
    setSelectedSource(null)
    setSelectedConceptId(conceptId)
    setSelectedConceptName(conceptName)
    setIncludeEarlyNew(earlyNew)
    setAutoStartReview(autoStart)
    setHasOpenedReview(true)
    setReviewLaunchId((current) => current + 1)
    setView('review')
    syncViewHistory('review')
  }

  const dueCount = dueSummary?.due ?? 0

  function handleSelectView(nextView: WorkspaceView) {
    if (nextView === 'workspace') {
      openCapture()
    } else if (nextView === 'sources') {
      openSources(null)
    } else if (nextView === 'review') {
      if (hasActiveReviewSession) {
        setSelectedSource(null)
        setView('review')
        syncViewHistory('review')
      } else {
        openReview(dueCount > 0)
      }
    } else {
      setSelectedSource(null)
      setView(nextView)
      syncViewHistory(nextView)
    }
  }

  const subjectSuggestions = useMemo(() => {
    const unique = new Set<string>()
    for (const item of capturedSources) {
      if (item.subject?.trim()) unique.add(item.subject.trim())
    }
    for (const item of dueSummary?.topics ?? []) {
      if (item.subject?.trim()) unique.add(item.subject.trim())
    }
    return Array.from(unique).sort((a, b) => a.localeCompare(b))
  }, [capturedSources, dueSummary?.topics])

  const topicSuggestions = useMemo(() => {
    const unique = new Set<string>()
    for (const item of capturedSources) {
      if (item.topic?.trim()) unique.add(item.topic.trim())
    }
    for (const item of dueSummary?.topics ?? []) {
      if (item.topic?.trim()) unique.add(item.topic.trim())
    }
    return Array.from(unique).sort((a, b) => a.localeCompare(b))
  }, [capturedSources, dueSummary?.topics])

  const navItems: NavItem[] = [
    { view: 'workspace', label: 'Capture' },
    { view: 'sources', label: 'Sources' },
    { view: 'review', label: 'Review', badgeCount: dueCount },
    { view: 'progress', label: 'Progress' },
    { view: 'settings', label: 'Settings' },
  ]

  const showConsentModal = Boolean(session && view !== 'settings' && consent && !consent.isGranted && !consentDismissed)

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
          borderRadius: 1.5,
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
        <Container maxWidth="md" sx={{ py: isMobile ? 1.25 : 1.25 }}>
          <Stack
            direction="row"
            spacing={2}
            sx={{ alignItems: 'center', justifyContent: 'space-between' }}
          >
            <Stack direction="row" spacing={1.25} sx={{ alignItems: 'center', minWidth: 0 }}>
              <BrandMark />
              <Typography
                component="h1"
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
                  return (
                    <Button
                      key={item.view}
                      size="small"
                      variant={isActive ? 'contained' : 'text'}
                      color={isActive ? 'primary' : 'inherit'}
                      aria-current={isActive ? 'page' : undefined}
                      onClick={() => handleSelectView(item.view)}
                      sx={{ whiteSpace: 'nowrap', minHeight: 40, px: 1.5, fontVariantNumeric: 'tabular-nums' }}
                    >
                      {buttonLabel}
                    </Button>
                  )
                })}
              </Stack>
            )}
          </Stack>
        </Container>
      </Box>

      <Container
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
          <Alert severity="error">Configure the public Supabase URL and anon key to sign in.</Alert>
        ) : loading ? (
          <Typography color="text.secondary">Loading session…</Typography>
        ) : session ? (
          <Stack spacing={3}>
            {error && <Alert severity="error">{error}</Alert>}

            {consent && (
              <ProviderConsentModal
                token={session.access_token}
                consent={consent}
                open={showConsentModal}
                onGranted={(updated) => setConsent(updated)}
                onDismiss={() => setConsentDismissed(true)}
              />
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
                  onOpenConsent={() => {
                    if (consent && !consent.isGranted) {
                      setConsentDismissed(false)
                    } else {
                      handleSelectView('settings')
                    }
                  }}
                  onSourceCaptured={(savedSource) => {
                    setCapturedSources((current) => [
                      savedSource,
                      ...current.filter((existing) => existing.id !== savedSource.id),
                    ])
                  }}
                  onSourceProcessed={() => refreshDueSummary(session.access_token)}
                  onOpenSources={() => openSources(null)}
                  onReviewSource={(savedSource) => openSources(savedSource)}
                  onPracticeNow={() => openReview(true, null, true)}
                />
              </Stack>
            </Box>

            {view === 'sources' && (
              <SourcesPage
                key={`${session.user.id}-sources-page`}
                token={session.access_token}
                recentlyCaptured={capturedSources}
                selectedSource={selectedSource}
                onSelectSource={(next) => openSources(next)}
                onNavigateToCapture={openCapture}
                onSourceDeleted={(sourceId) => {
                  setCapturedSources((current) => current.filter((item) => item.id !== sourceId))
                  setSelectedSource((current) => (current?.id === sourceId ? null : current))
                  refreshDueSummary(session.access_token)
                }}
              />
            )}

            {(hasOpenedReview || view === 'review') && (
              <Box sx={{ display: view === 'review' ? 'block' : 'none' }}>
                <ReviewFlow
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
                  onActiveSessionChange={setHasActiveReviewSession}
                  onStartEarlyPractice={() => openReview(true, null, true)}
                  onOpenCapture={openCapture}
                  onOpenSources={() => openSources(null)}
                  onOpenProgress={() => handleSelectView('progress')}
                  onSessionComplete={() => {
                    refreshDueSummary(session.access_token)
                  }}
                />
              </Box>
            )}

            {view === 'progress' && (
              <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
                <ProgressDashboard key={`${session.user.id}-progress`} token={session.access_token} />
              </Paper>
            )}

            {view === 'settings' && (
              <Stack spacing={2.5} aria-label="Settings">
                <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
                  <AppearanceSettings />
                </Paper>
                <ReviewPreferencesSettings key={`${session.user.id}-preferences`} token={session.access_token} />
                <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
                  <ProviderConsentSettings
                    key={`${session.user.id}-provider-consent`}
                    token={session.access_token}
                    onConsentChange={setConsent}
                  />
                </Paper>
                <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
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
                        onClick={() => void signOut()}
                      >
                        Sign out
                      </Button>
                    </Box>
                  </Stack>
                </Paper>
              </Stack>
            )}
          </Stack>
        ) : (
          <AuthForm />
        )}
      </Container>

      {session && isMobile && <MobileBottomNav items={navItems} currentView={view} onSelectView={handleSelectView} />}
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
