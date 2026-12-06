import { useCallback, useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import type { Session } from '@supabase/supabase-js'
import {
  Alert,
  Box,
  Button,
  Chip,
  Collapse,
  Container,
  Divider,
  Paper,
  Stack,
  TextField,
  Typography,
} from '@mui/material'
import { auth } from './auth'
import { captureAndProcessSource, listSources } from './sources'
import { ReviewFlow } from './ReviewFlow'
import { ProgressDashboard } from './ProgressDashboard'
import { ReviewPreferencesSettings } from './ReviewPreferencesSettings'
import { KnowledgeReview } from './KnowledgeReview'
import { ProviderConsentModal, ProviderConsentSettings } from './ProviderConsentSettings'
import { AppearanceSettings } from './AppearanceSettings'
import { ThemeModeProvider } from './themeMode'
import { getProviderConsent } from './providerConsent'
import { getProgressDashboard } from './progress'
import type { ProviderConsent } from './providerConsent'
import { getDueSummary } from './reviewSessions'
import type { DueTopicSummary } from './reviewSessions'
import type { LearningSource } from './sources'

type WorkspaceView = 'workspace' | 'review' | 'progress' | 'settings'

interface DueSummary {
  due: number
  overdue: number
  activeRetrievalItems: number
  topics?: DueTopicSummary[]
}

const baseTitle = 'Personal Learning & Retention Platform'

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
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
    <Paper variant="outlined" sx={{ mt: 4, p: 4, maxWidth: 440, mx: 'auto', borderRadius: 3 }}>
      <Box component="form" onSubmit={(event: FormEvent) => { event.preventDefault(); void submit(false) }}>
        <Stack spacing={2.5}>
          <Box>
            <Typography component="h2" variant="h5">Sign in or sign up</Typography>
            <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
              Capture learning notes and retain them through spaced retrieval practice.
            </Typography>
          </Box>
          {error && <Alert severity="error">{error}</Alert>}
          {notice && <Alert severity="info">{notice}</Alert>}
          <TextField label="Email" type="email" required autoComplete="email" value={email} onChange={(event) => setEmail(event.target.value)} />
          <TextField label="Password" type="password" required autoComplete="current-password" value={password} onChange={(event) => setPassword(event.target.value)} />
          <Stack direction="row" spacing={1.5}>
            <Button type="submit" variant="contained" disabled={busy}>Sign in</Button>
            <Button type="button" variant="outlined" disabled={busy} onClick={() => {
              if (!email || !password) { setError('Enter your email and password.'); return }
              void submit(true)
            }}>Sign up</Button>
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
  onStartReview: (conceptId?: string) => void
}) {
  if (!summary) return null

  if (summary.due > 0) {
    const topics = summary.topics ?? []
    return (
      <Paper
        variant="outlined"
        sx={{
          px: 2.5,
          py: 1.5,
          borderRadius: 2.5,
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 2,
          flexWrap: 'wrap',
          bgcolor: 'background.paper',
        }}
      >
        <Stack spacing={1} sx={{ flex: 1, minWidth: 220 }}>
          <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
            <Typography variant="body1" sx={{ fontWeight: 600 }}>
              {summary.due} {summary.due === 1 ? 'review' : 'reviews'} due
            </Typography>
            {summary.overdue > 0 && (
              <Chip size="small" color="warning" variant="outlined" label={`${summary.overdue} overdue`} />
            )}
          </Stack>
          {topics.length > 0 && (
            <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 0.75 }}>
              {topics.map((topic) => (
                <Chip
                  key={topic.conceptId}
                  size="small"
                  variant="outlined"
                  clickable
                  label={`${topic.conceptName} (${topic.dueCount})`}
                  onClick={() => onStartReview(topic.conceptId)}
                />
              ))}
            </Stack>
          )}
        </Stack>
        <Button variant="contained" size="small" onClick={() => onStartReview()}>
          Start review
        </Button>
      </Paper>
    )
  }

  if (summary.activeRetrievalItems > 0) {
    return (
      <Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', px: 0.5 }}>
        <Typography variant="body2" color="text.secondary">
          All caught up · no reviews due right now.
        </Typography>
        <Button size="small" onClick={() => onStartReview()}>
          Open review
        </Button>
      </Box>
    )
  }

  return null
}

function Sources({
  token,
  onSourceProcessed,
}: {
  token: string
  onSourceProcessed?: () => void
}) {
  const [initialToken] = useState(token)
  const [items, setItems] = useState<LearningSource[]>([])
  const [total, setTotal] = useState(0)
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [listError, setListError] = useState('')
  const [formError, setFormError] = useState('')
  const [success, setSuccess] = useState('')
  const [fallbackNotice, setFallbackNotice] = useState('')
  const [selectedSource, setSelectedSource] = useState<LearningSource | null>(null)
  const [showOptionalDetails, setShowOptionalDetails] = useState(false)
  const [originalText, setOriginalText] = useState('')
  const [subject, setSubject] = useState('')
  const [topic, setTopic] = useState('')
  const [source, setSource] = useState('')
  const [tags, setTags] = useState('')

  useEffect(() => {
    let active = true
    listSources(initialToken, 0).then((page) => {
      if (active) { setItems(page.items); setTotal(page.totalCount) }
    }).catch((error: unknown) => {
      if (active) setListError(message(error))
    }).finally(() => {
      if (active) setLoading(false)
    })
    return () => { active = false }
  }, [initialToken])

  async function loadMore() {
    setLoading(true)
    setListError('')
    try {
      const page = await listSources(token, items.length)
      setItems((current) => [...current, ...page.items.filter((item) => !current.some((existing) => existing.id === item.id))])
      setTotal(page.totalCount)
    } catch (error) {
      setListError(message(error))
    } finally {
      setLoading(false)
    }
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setFormError('')
    setSuccess('')
    setFallbackNotice('')
    if (!originalText.trim()) { setFormError('Original text must not be empty.'); return }
    setSaving(true)
    try {
      const result = await captureAndProcessSource(token, {
        originalText,
        subject: subject || null,
        topic: topic || null,
        source: source || null,
        tags: tags.trim() ? tags.split(',').map((tag) => tag.trim()).filter(Boolean) : null,
      })
      setItems((current) => [result.source, ...current])
      setTotal((current) => current + 1)
      setOriginalText('')
      setSubject('')
      setTopic('')
      setSource('')
      setTags('')

      if (result.extracted) {
        const parts = ['Source saved and knowledge extracted.']
        if (result.itemsGenerated > 0) {
          parts.push(`Generated ${result.itemsGenerated} retrieval ${result.itemsGenerated === 1 ? 'item' : 'items'}.`)
          onSourceProcessed?.()
        }
        if (result.needsReviewCount > 0) {
          parts.push(`${result.needsReviewCount} ${result.needsReviewCount === 1 ? 'concept needs' : 'concepts need'} review.`)
        }
        setSuccess(parts.join(' '))
        if (result.aiUnavailable) {
          setFallbackNotice('Retrieval item generation is currently unavailable; you can generate items later from Review knowledge.')
        } else if (result.consentRequired) {
          setFallbackNotice('Retrieval item generation was skipped because external AI consent has not been granted.')
        } else if (result.processingError) {
          setFallbackNotice(`Retrieval item generation could not be completed: ${result.processingError}`)
        }
      } else if (result.consentRequired) {
        setFallbackNotice('Source saved. Automatic AI processing was skipped because external AI consent has not been granted.')
      } else if (result.aiUnavailable) {
        setFallbackNotice('Source saved. AI processing is currently unavailable; you can process this source later.')
      } else if (result.processingError) {
        setFallbackNotice(`Source saved, but automatic processing could not be completed: ${result.processingError}`)
      } else {
        setSuccess('Source saved.')
      }
    } catch (error) {
      setFormError(message(error))
    } finally {
      setSaving(false)
    }
  }

  if (selectedSource) {
    return (
      <Paper variant="outlined" sx={{ p: 3, borderRadius: 3 }}>
        <KnowledgeReview
          key={selectedSource.id}
          token={token}
          source={selectedSource}
          onClose={() => setSelectedSource(null)}
        />
      </Paper>
    )
  }

  return (
    <Stack spacing={4}>
      <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
        <Box component="form" autoComplete="off" onSubmit={(event: FormEvent) => void submit(event)}>
          <Stack spacing={2}>
            <Box>
              <Typography component="h2" variant="h5">Capture learning notes</Typography>
              <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
                Paste or write notes from what you are studying — including multi-page material.
              </Typography>
            </Box>
            {formError && <Alert severity="error">{formError}</Alert>}
            {success && <Alert severity="success">{success}</Alert>}
            {fallbackNotice && <Alert severity="info">{fallbackNotice}</Alert>}
            <TextField
              label="Original text"
              placeholder="Paste or write your learning notes here…"
              multiline
              minRows={6}
              maxRows={18}
              fullWidth
              disabled={saving}
              value={originalText}
              onChange={(event) => setOriginalText(event.target.value)}
            />
            <Collapse in={showOptionalDetails} unmountOnExit={false}>
              <Box
                sx={{
                  display: 'grid',
                  gridTemplateColumns: { xs: '1fr', sm: '1fr 1fr' },
                  gap: 2,
                  pt: 0.5,
                }}
              >
                <TextField label="Subject" disabled={saving} value={subject} onChange={(event) => setSubject(event.target.value)} />
                <TextField label="Topic" disabled={saving} value={topic} onChange={(event) => setTopic(event.target.value)} />
                <TextField label="Source" disabled={saving} value={source} onChange={(event) => setSource(event.target.value)} />
                <TextField label="Tags (comma-separated)" disabled={saving} value={tags} onChange={(event) => setTags(event.target.value)} />
              </Box>
            </Collapse>
            <Stack direction="row" spacing={2} sx={{ justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap' }}>
              <Button
                type="button"
                size="small"
                color="secondary"
                onClick={() => setShowOptionalDetails((show) => !show)}
              >
                {showOptionalDetails ? 'Hide optional details' : 'Add optional details'}
              </Button>
              <Button type="submit" variant="contained" disabled={saving || loading}>
                {saving ? 'Saving & processing…' : 'Save & process'}
              </Button>
            </Stack>
          </Stack>
        </Box>
      </Paper>

      <Box>
        <Typography component="h2" variant="h5" sx={{ mb: 1.5 }}>Your sources</Typography>
        {listError && <Alert severity="error" sx={{ mb: 2 }}>{listError}</Alert>}
        {loading && <Typography color="text.secondary">Loading sources…</Typography>}
        {!loading && !listError && items.length === 0 && (
          <Typography color="text.secondary">No sources yet.</Typography>
        )}
        {items.length > 0 && (
          <Paper variant="outlined" sx={{ borderRadius: 3, overflow: 'hidden' }}>
            <Stack component="ul" divider={<Divider />} sx={{ listStyle: 'none', m: 0, p: 0 }}>
              {items.map((item) => {
                const meta = [item.subject, item.topic, item.source, ...(item.tags ?? [])].filter(Boolean).join(' · ')
                return (
                  <Box
                    component="li"
                    key={item.id}
                    sx={{
                      p: 2.5,
                      display: 'flex',
                      flexDirection: { xs: 'column', sm: 'row' },
                      justifyContent: 'space-between',
                      alignItems: { xs: 'flex-start', sm: 'flex-start' },
                      gap: 2,
                    }}
                  >
                    <Box sx={{ minWidth: 0, flex: 1 }}>
                      {meta && (
                        <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.5, fontWeight: 500 }}>
                          {meta}
                        </Typography>
                      )}
                      <Typography
                        sx={{
                          whiteSpace: 'pre-wrap',
                          overflowWrap: 'anywhere',
                          display: '-webkit-box',
                          WebkitLineClamp: 3,
                          WebkitBoxOrient: 'vertical',
                          overflow: 'hidden',
                        }}
                      >
                        {item.originalText}
                      </Typography>
                    </Box>
                    <Button
                      size="small"
                      variant="outlined"
                      sx={{ flexShrink: 0 }}
                      onClick={() => setSelectedSource(item)}
                    >
                      Review knowledge
                    </Button>
                  </Box>
                )
              })}
            </Stack>
          </Paper>
        )}
        {!loading && (listError || items.length < total) && (
          <Box sx={{ mt: 2 }}>
            <Button variant="outlined" size="small" onClick={() => void loadMore()}>
              {listError ? 'Retry loading' : 'Load more'}
            </Button>
          </Box>
        )}
      </Box>
    </Stack>
  )
}

function initialViewFromUrl(): WorkspaceView {
  if (typeof window === 'undefined') return 'workspace'
  const params = new URLSearchParams(window.location.search)
  const param = params.get('view') ?? params.get('tab')
  if (param === 'review' || param === 'progress' || param === 'settings' || param === 'workspace') {
    return param
  }
  return 'workspace'
}

function AppContent() {
  const [session, setSession] = useState<Session | null>(null)
  const [loading, setLoading] = useState(Boolean(auth))
  const [error, setError] = useState('')
  const [view, setView] = useState<WorkspaceView>(() => initialViewFromUrl())
  const [autoStartReview, setAutoStartReview] = useState(false)
  const [selectedConceptId, setSelectedConceptId] = useState<string | null>(null)
  const [consent, setConsent] = useState<ProviderConsent | null>(null)
  const [consentDismissed, setConsentDismissed] = useState(false)
  const [dueSummary, setDueSummary] = useState<DueSummary | null>(null)
  const activeUserIdRef = useRef<string | null>(null)
  const dueSummaryRequestRef = useRef(0)
  const consentRequestRef = useRef(0)

  const refreshDueSummary = useCallback((token: string) => {
    const requestId = ++dueSummaryRequestRef.current
    Promise.allSettled([getProgressDashboard(token), getDueSummary(token)])
      .then(([dashboardResult, dueResult]) => {
        if (dueSummaryRequestRef.current !== requestId) return
        if (dashboardResult.status === 'fulfilled') {
          const dashboard = dashboardResult.value
          setDueSummary({
            due: dashboard.counts.due.due,
            overdue: dashboard.counts.due.overdue,
            activeRetrievalItems: dashboard.counts.activeRetrievalItems,
            topics: dueResult.status === 'fulfilled' ? dueResult.value.topics : undefined,
          })
        } else if (dueResult.status === 'fulfilled') {
          const due = dueResult.value
          setDueSummary({
            due: due.totalDueCount,
            overdue: due.overdueCount,
            activeRetrievalItems: due.totalDueCount,
            topics: due.topics,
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
        dueSummaryRequestRef.current += 1
        consentRequestRef.current += 1
        setConsent(null)
        setConsentDismissed(false)
        setDueSummary(null)
        if (previousUserId !== null) {
          setView('workspace')
        }
        setAutoStartReview(false)
        setSelectedConceptId(null)
      }
    })
    return () => subscription.unsubscribe()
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

  function openWorkspace() {
    if (view !== 'workspace' && session) {
      refreshDueSummary(session.access_token)
    }
    setView('workspace')
  }

  function openReview(autoStart: boolean, conceptId: string | null = null) {
    setSelectedConceptId(conceptId)
    setAutoStartReview(autoStart)
    setView('review')
  }

  const showConsentModal = Boolean(session && view !== 'settings' && consent && !consent.isGranted && !consentDismissed)

  return (
    <Box
      sx={{
        minHeight: '100vh',
        bgcolor: 'background.default',
        pb: 'env(safe-area-inset-bottom, 0px)',
      }}
    >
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
        <Container maxWidth="md" sx={{ py: 1.5 }}>
          <Stack
            direction={{ xs: 'column', sm: 'row' }}
            spacing={1.5}
            sx={{ alignItems: { xs: 'flex-start', sm: 'center' }, justifyContent: 'space-between' }}
          >
            <Typography component="h1" variant="h6" sx={{ fontWeight: 650, letterSpacing: '-0.02em' }}>
              {baseTitle}
            </Typography>
            {session && (
              <Stack component="nav" aria-label="Primary navigation" direction="row" spacing={0.5} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                <Button
                  size="small"
                  variant={view === 'workspace' ? 'contained' : 'text'}
                  color={view === 'workspace' ? 'primary' : 'inherit'}
                  onClick={openWorkspace}
                >
                  Workspace
                </Button>
                <Button
                  size="small"
                  variant={view === 'review' ? 'contained' : 'text'}
                  color={view === 'review' ? 'primary' : 'inherit'}
                  onClick={() => openReview(false)}
                >
                  {dueSummary && dueSummary.due > 0 ? `Review (${dueSummary.due})` : 'Review'}
                </Button>
                <Button
                  size="small"
                  variant={view === 'progress' ? 'contained' : 'text'}
                  color={view === 'progress' ? 'primary' : 'inherit'}
                  onClick={() => setView('progress')}
                >
                  Progress
                </Button>
                <Button
                  size="small"
                  variant={view === 'settings' ? 'contained' : 'text'}
                  color={view === 'settings' ? 'primary' : 'inherit'}
                  onClick={() => setView('settings')}
                >
                  Settings
                </Button>
                <Divider orientation="vertical" flexItem sx={{ mx: 0.5 }} />
                <Button size="small" color="secondary" onClick={() => void signOut()}>
                  Sign out
                </Button>
              </Stack>
            )}
          </Stack>
        </Container>
      </Box>

      <Container
        component="main"
        maxWidth="md"
        sx={{
          py: 4,
          pl: 'max(16px, env(safe-area-inset-left, 0px))',
          pr: 'max(16px, env(safe-area-inset-right, 0px))',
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
                  onStartReview={(conceptId) => openReview(true, conceptId ?? null)}
                />
                <Sources
                  key={`${session.user.id}-sources`}
                  token={session.access_token}
                  onSourceProcessed={() => refreshDueSummary(session.access_token)}
                />
              </Stack>
            </Box>

            {view === 'review' && (
              <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
                <ReviewFlow
                  key={`${session.user.id}-review-${selectedConceptId ?? 'daily'}`}
                  token={session.access_token}
                  autoStart={autoStartReview}
                  conceptId={selectedConceptId}
                  onSessionComplete={() => {
                    refreshDueSummary(session.access_token)
                  }}
                />
              </Paper>
            )}

            {view === 'progress' && (
              <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
                <ProgressDashboard key={`${session.user.id}-progress`} token={session.access_token} />
              </Paper>
            )}

            {view === 'settings' && (
              <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
                <Stack spacing={4} divider={<Divider />}>
                  <AppearanceSettings />
                  <ReviewPreferencesSettings key={`${session.user.id}-preferences`} token={session.access_token} />
                  <ProviderConsentSettings
                    key={`${session.user.id}-provider-consent`}
                    token={session.access_token}
                    onConsentChange={setConsent}
                  />
                </Stack>
              </Paper>
            )}
          </Stack>
        ) : (
          <AuthForm />
        )}
      </Container>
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
