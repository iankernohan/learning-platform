import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import type { Session } from '@supabase/supabase-js'
import { Alert, Box, Button, Container, Stack, TextField, Typography } from '@mui/material'
import { auth } from './auth'
import { createSource, listSources } from './sources'
import { ReviewFlow } from './ReviewFlow'
import { ProgressDashboard } from './ProgressDashboard'
import { ReviewPreferencesSettings } from './ReviewPreferencesSettings'
import { KnowledgeReview } from './KnowledgeReview'
import { ProviderConsentSettings } from './ProviderConsentSettings'
import type { LearningSource } from './sources'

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
    <Box component="form" onSubmit={(event: FormEvent) => { event.preventDefault(); void submit(false) }}>
      <Stack spacing={2} sx={{ mt: 3, maxWidth: 480 }}>
        <Typography component="h2" variant="h5">Sign in or sign up</Typography>
        {error && <Alert severity="error">{error}</Alert>}
        {notice && <Alert severity="info">{notice}</Alert>}
        <TextField label="Email" type="email" required autoComplete="email" value={email} onChange={(event) => setEmail(event.target.value)} />
        <TextField label="Password" type="password" required autoComplete="current-password" value={password} onChange={(event) => setPassword(event.target.value)} />
        <Stack direction="row" spacing={2}>
          <Button type="submit" variant="contained" disabled={busy}>Sign in</Button>
          <Button type="button" disabled={busy} onClick={() => {
            if (!email || !password) { setError('Enter your email and password.'); return }
            void submit(true)
          }}>Sign up</Button>
        </Stack>
      </Stack>
    </Box>
  )
}

function Sources({ token }: { token: string }) {
  const [initialToken] = useState(token)
  const [items, setItems] = useState<LearningSource[]>([])
  const [total, setTotal] = useState(0)
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [listError, setListError] = useState('')
  const [formError, setFormError] = useState('')
  const [success, setSuccess] = useState('')
  const [selectedSource, setSelectedSource] = useState<LearningSource | null>(null)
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
    if (!originalText.trim()) { setFormError('Original text must not be empty.'); return }
    setSaving(true)
    try {
      const created = await createSource(token, {
        originalText,
        subject: subject || null,
        topic: topic || null,
        source: source || null,
        tags: tags.trim() ? tags.split(',').map((tag) => tag.trim()).filter(Boolean) : null,
      })
      setItems((current) => [created, ...current])
      setTotal((current) => current + 1)
      setOriginalText('')
      setSubject('')
      setTopic('')
      setSource('')
      setTags('')
      setSuccess('Source saved.')
    } catch (error) {
      setFormError(message(error))
    } finally {
      setSaving(false)
    }
  }

  return (
    <Stack spacing={3} sx={{ mt: 3 }}>
      <Box component="form" autoComplete="off" onSubmit={(event: FormEvent) => void submit(event)}>
        <Stack spacing={2}>
          <Typography component="h2" variant="h5">Capture a source</Typography>
          {formError && <Alert severity="error">{formError}</Alert>}
          {success && <Alert severity="success">{success}</Alert>}
          <TextField label="Original text" multiline minRows={4} disabled={saving} value={originalText} onChange={(event) => setOriginalText(event.target.value)} />
          <TextField label="Subject" disabled={saving} value={subject} onChange={(event) => setSubject(event.target.value)} />
          <TextField label="Topic" disabled={saving} value={topic} onChange={(event) => setTopic(event.target.value)} />
          <TextField label="Source" disabled={saving} value={source} onChange={(event) => setSource(event.target.value)} />
          <TextField label="Tags (comma-separated)" disabled={saving} value={tags} onChange={(event) => setTags(event.target.value)} />
          <Box><Button type="submit" variant="contained" disabled={saving || loading}>{saving ? 'Saving…' : 'Save source'}</Button></Box>
        </Stack>
      </Box>
      <Box>
        <Typography component="h2" variant="h5">Your sources</Typography>
        {listError && <Alert severity="error">{listError}</Alert>}
        {loading && <Typography>Loading sources…</Typography>}
        {!loading && !listError && items.length === 0 && <Typography>No sources yet.</Typography>}
        <Stack component="ul" spacing={2} sx={{ pl: 2 }}>
          {items.map((item) => (
            <Box component="li" key={item.id}>
              <Typography sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{item.originalText}</Typography>
              {[item.subject, item.topic, item.source, ...(item.tags ?? [])].filter(Boolean).join(' · ')}
              <Box>
                <Button onClick={() => setSelectedSource(item)}>Review knowledge</Button>
              </Box>
            </Box>
          ))}
        </Stack>
        {!loading && (listError || items.length < total) && <Button onClick={() => void loadMore()}>{listError ? 'Retry loading' : 'Load more'}</Button>}
      </Box>
      {selectedSource && <KnowledgeReview
        key={selectedSource.id}
        token={token}
        source={selectedSource}
        onClose={() => setSelectedSource(null)}
      />}
    </Stack>
  )
}

function App() {
  const [session, setSession] = useState<Session | null>(null)
  const [loading, setLoading] = useState(Boolean(auth))
  const [error, setError] = useState('')
  const [showPreferences, setShowPreferences] = useState(false)
  const [showProgress, setShowProgress] = useState(false)

  useEffect(() => {
    if (!auth) return
    const { data: { subscription } } = auth.onAuthStateChange((_event, nextSession) => {
      setSession(nextSession)
      setLoading(false)
      setError('')
    })
    return () => subscription.unsubscribe()
  }, [])

  async function signOut() {
    if (!auth) return
    try {
      const { error: signOutError } = await auth.signOut()
      if (signOutError) throw signOutError
    } catch (reason) {
      setError(message(reason))
    }
  }

  return (
    <Container component="main" sx={{ py: 4 }}>
      <Typography component="h1" variant="h4">Personal Learning &amp; Retention Platform</Typography>
      {!auth ? <Alert severity="error" sx={{ mt: 3 }}>Configure the public Supabase URL and anon key to sign in.</Alert>
        : loading ? <Typography sx={{ mt: 3 }}>Loading session…</Typography>
          : session ? <>
            <Button sx={{ mt: 2 }} onClick={() => void signOut()}>Sign out</Button>
            <Button sx={{ mt: 2 }} onClick={() => setShowPreferences((show) => !show)}>
              {showPreferences ? 'Hide review settings' : 'Review settings'}
            </Button>
            <Button sx={{ mt: 2 }} onClick={() => setShowProgress((show) => !show)}>
              {showProgress ? 'Hide progress' : 'Progress'}
            </Button>
            {error && <Alert severity="error">{error}</Alert>}
            <ProviderConsentSettings key={`${session.user.id}-provider-consent`} token={session.access_token} />
            {showProgress && <ProgressDashboard key={`${session.user.id}-progress`} token={session.access_token} />}
            {showPreferences && <ReviewPreferencesSettings key={`${session.user.id}-preferences`} token={session.access_token} />}
            <ReviewFlow key={`${session.user.id}-review`} token={session.access_token} />
            <Sources key={`${session.user.id}-sources`} token={session.access_token} />
          </> : <AuthForm />}
    </Container>
  )
}

export default App
