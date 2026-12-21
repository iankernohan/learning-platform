import { useCallback, useEffect, useId, useState } from 'react'
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  Collapse,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  Skeleton,
  Stack,
  Typography,
} from '@mui/material'
import {
  getProviderConsent,
  grantProviderConsent,
  withdrawProviderConsent,
} from './providerConsent'
import type { ProviderConsent } from './providerConsent'

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

function DisclosureSummaryBullets({ providerSummary }: { providerSummary?: string | null }) {
  const providerRetentionNote = providerSummary?.trim()
    ? `Content sent to ${providerSummary.trim()} is subject to the configured provider's API data-handling policy (no model training by default; abuse-monitoring logs may be retained up to 30 days).`
    : 'OpenAI API content is not used for model training by default, though abuse-monitoring logs may be retained up to 30 days.'

  return (
    <Box
      component="ul"
      sx={{
        m: 0,
        pl: 2.25,
        display: 'flex',
        flexDirection: 'column',
        gap: 1,
        color: 'text.secondary',
        typography: 'body2',
      }}
    >
      <Box component="li">
        <Typography component="span" variant="body2" color="text.primary" sx={{ fontWeight: 600 }}>
          What is sent:{' '}
        </Typography>
        Only the note text, active answer, or photo (with camera and location metadata removed) needed for that step — never your account or database IDs.
      </Box>
      <Box component="li">
        <Typography component="span" variant="body2" color="text.primary" sx={{ fontWeight: 600 }}>
          What is never stored:{' '}
        </Typography>
        Uploaded note photos are never stored in this app. {providerRetentionNote}
      </Box>
      <Box component="li">
        <Typography component="span" variant="body2" color="text.primary" sx={{ fontWeight: 600 }}>
          Your control:{' '}
        </Typography>
        Avoid confidential or third-party data. You can still save notes without AI, and withdraw consent anytime in Settings.
      </Box>
    </Box>
  )
}

function DisclosureContent({
  id,
  providerSummary,
}: {
  id?: string
  providerSummary?: string | null
}) {
  const trimmedProvider = providerSummary?.trim() || null
  const providerIntro = trimmedProvider
    ? `These optional workflows use ${trimmedProvider} when a provider is configured.`
    : 'These optional workflows use the OpenAI API with GPT-6 Luna (gpt-6-luna) when a provider is configured.'
  const providerRetentionStatement = trimmedProvider
    ? `Content sent to ${trimmedProvider} is subject to the configured provider's API data-handling policy (no model training by default). Its standard abuse-monitoring process may retain prompts and responses for up to 30 days; this is not a zero-retention guarantee.`
    : 'OpenAI says API content is not used to train models by default. Its standard abuse-monitoring process may retain prompts and responses for up to 30 days; this is not a zero-retention guarantee.'
  const imageProviderTarget = trimmedProvider ?? 'OpenAI GPT-6 Luna'

  return (
    <Box
      id={id}
      sx={{
        display: 'flex',
        flexDirection: 'column',
        gap: 1.25,
      }}
    >
      <Typography variant="body2" color="text.secondary">
        {providerIntro} {providerRetentionStatement}
      </Typography>
      <Typography variant="body2" color="text.secondary">
        Extraction sends only the original source text, not its metadata or internal identifiers. Optional
        image-to-text transcription sends only the selected note photo (with EXIF metadata stripped) and an
        optional Subject/Topic hint ephemerally (store: false) to {imageProviderTarget} for transcription; uploaded
        images are never stored in this application. Retrieval generation sends accepted concept and connection text
        and supporting evidence using temporary aliases; it does not resend the full original source or database IDs.
        Answer evaluation sends the active answer with the current question, reference answer, rubric, and approved
        evidence. A follow-up also includes the earlier answer and follow-up question. Account, source, session, and
        review-history IDs are not sent. Provider instructions and output schemas are also included.
      </Typography>
      <Typography variant="body2" color="text.secondary">
        Do not submit sensitive, confidential, or third-party information to these workflows. Source material
        remains in this application, and raw provider requests, answers, and responses are not written to
        application telemetry.
      </Typography>
      <Typography variant="body2" color="text.secondary">
        Answers and evaluation results may be kept in this application's append-only review history. Withdrawing
        consent blocks future external AI calls but does not delete sources, saved answers, evaluations, or
        review history already stored here.
      </Typography>
      <Typography variant="body2" color="text.secondary">
        Providers remain disabled by default. Consent does not enable a provider or guarantee availability;
        without both current consent and server-side provider configuration, requests are blocked.
      </Typography>
    </Box>
  )
}

export function ProviderConsentModal({
  token,
  consent,
  open,
  onGranted,
  onDismiss,
}: {
  token: string
  consent: ProviderConsent
  open: boolean
  onGranted: (next: ProviderConsent) => void
  onDismiss: () => void
}) {
  const [accepted, setAccepted] = useState(false)
  const [showFullDisclosure, setShowFullDisclosure] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const fullDisclosureId = useId()

  async function grant() {
    setBusy(true)
    setError('')
    try {
      const updated = await grantProviderConsent(token, consent.disclosureVersion)
      setAccepted(false)
      setShowFullDisclosure(false)
      onGranted(updated)
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  function handleDismiss() {
    setAccepted(false)
    setShowFullDisclosure(false)
    setError('')
    onDismiss()
  }

  return (
    <Dialog
      open={open}
      onClose={busy ? undefined : handleDismiss}
      maxWidth="sm"
      fullWidth
      aria-labelledby="provider-consent-modal-title"
    >
      <DialogTitle id="provider-consent-modal-title">
        External AI processing disclosure
      </DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2}>
          <Typography variant="body2" color="text.secondary">
            Optional AI features turn your study notes into concepts, retrieval questions, and answer feedback.
          </Typography>
          <DisclosureSummaryBullets providerSummary={consent.providerSummary} />
          <Box>
            <Button
              type="button"
              size="small"
              variant="text"
              aria-expanded={showFullDisclosure}
              aria-controls={fullDisclosureId}
              onClick={() => setShowFullDisclosure((current) => !current)}
              sx={{ minHeight: 44, px: 1, ml: -1 }}
            >
              {showFullDisclosure ? 'Hide full technical details' : 'Read full technical details'}
            </Button>
            {showFullDisclosure && (
              <Box
                sx={{
                  mt: 1,
                  p: 1.75,
                  border: 1,
                  borderColor: 'divider',
                  borderRadius: 2,
                  bgcolor: 'surface.subtle',
                }}
              >
                <DisclosureContent
                  id={fullDisclosureId}
                  providerSummary={consent.providerSummary}
                />
              </Box>
            )}
          </Box>
          {error && <Alert severity="error">{error}</Alert>}
          <FormControlLabel
            sx={{ alignItems: 'flex-start', minHeight: 44, '& .MuiCheckbox-root': { pt: 0.25 } }}
            control={(
              <Checkbox
                checked={accepted}
                disabled={busy}
                onChange={(event) => setAccepted(event.target.checked)}
              />
            )}
            label="I have read this disclosure and consent to the described external AI processing."
          />
          <Typography variant="caption" color="text.secondary">
            You can review this disclosure or change your consent at any time in Settings.
          </Typography>
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, py: 2, flexWrap: 'wrap', gap: 1 }}>
        <Button onClick={handleDismiss} disabled={busy} color="inherit" sx={{ minHeight: 44 }}>
          Not now
        </Button>
        <Button
          variant="contained"
          sx={{ minHeight: 44 }}
          disabled={busy || !accepted}
          onClick={() => void grant()}
        >
          {busy ? 'Saving consent…' : 'Consent to external AI processing'}
        </Button>
      </DialogActions>
    </Dialog>
  )
}

export function ProviderConsentSettings({
  token,
  onConsentChange,
}: {
  token: string
  onConsentChange?: (consent: ProviderConsent) => void
}) {
  const [consent, setConsent] = useState<ProviderConsent | null>(null)
  const [accepted, setAccepted] = useState(false)
  const [disclosureExpanded, setDisclosureExpanded] = useState(false)
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const disclosureId = useId()

  const loadConsent = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const status = await getProviderConsent(token)
      setConsent(status)
      onConsentChange?.(status)
    } catch (reason) {
      setError(message(reason))
    } finally {
      setLoading(false)
    }
  }, [token, onConsentChange])

  useEffect(() => {
    let active = true
    getProviderConsent(token)
      .then((status) => {
        if (active) {
          setConsent(status)
          onConsentChange?.(status)
          setError('')
        }
      })
      .catch((reason: unknown) => {
        if (active) setError(message(reason))
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => { active = false }
  }, [token, onConsentChange])

  async function grant() {
    if (!consent) return
    setBusy(true)
    setError('')
    setNotice('')
    try {
      const updated = await grantProviderConsent(token, consent.disclosureVersion)
      setConsent(updated)
      onConsentChange?.(updated)
      setAccepted(false)
      setNotice('AI provider consent saved.')
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  async function withdraw() {
    if (!consent) return
    setBusy(true)
    setError('')
    setNotice('')
    try {
      await withdrawProviderConsent(token)
      const next = { ...consent, isGranted: false, withdrawnAt: new Date().toISOString() }
      setConsent(next)
      onConsentChange?.(next)
      setAccepted(false)
      setNotice('AI provider consent withdrawn. External AI workflows are now blocked.')
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Box component="section" aria-labelledby="provider-consent-heading">
      <Stack spacing={2}>
        <Box>
          <Stack direction="row" spacing={1.25} sx={{ alignItems: 'center', flexWrap: 'wrap', rowGap: 0.75 }}>
            <Typography id="provider-consent-heading" component="h2" variant="h5">
              External AI &amp; Privacy
            </Typography>
            {!loading && consent && (
              <Chip
                size="small"
                color={consent.isGranted ? 'success' : 'warning'}
                variant="outlined"
                label={consent.isGranted ? 'Active' : 'Paused'}
              />
            )}
          </Stack>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
            Review what is sent to external AI providers and manage your processing consent.
          </Typography>
        </Box>

        <Box sx={{ p: 2, border: 1, borderColor: 'divider', borderRadius: 2, bgcolor: 'surface.subtle' }}>
          <Stack spacing={1.5}>
            <DisclosureSummaryBullets providerSummary={consent?.providerSummary} />
            <Box>
              <Button
                type="button"
                size="small"
                variant="text"
                aria-expanded={disclosureExpanded}
                aria-controls={disclosureId}
                onClick={() => setDisclosureExpanded((expanded) => !expanded)}
                sx={{ minHeight: 44, px: 1, ml: -1 }}
              >
                {disclosureExpanded ? 'Show less' : 'Show more'}
              </Button>
              <Collapse id={disclosureId} in={disclosureExpanded} unmountOnExit>
                <Box
                  sx={{
                    mt: 1,
                    pt: 1.5,
                    borderTop: 1,
                    borderColor: 'divider',
                  }}
                >
                  <DisclosureContent providerSummary={consent?.providerSummary} />
                </Box>
              </Collapse>
            </Box>
          </Stack>
        </Box>

        {error && <Alert severity="error">{error}</Alert>}
        {notice && <Alert severity="success" role="status">{notice}</Alert>}
        {loading && (
          <Stack spacing={1} role="status" aria-label="Loading AI provider consent">
            <Skeleton variant="rounded" height={44} width="60%" sx={{ borderRadius: 2 }} />
            <Skeleton variant="rounded" height={44} width={220} sx={{ borderRadius: 2 }} />
          </Stack>
        )}
        {!loading && !consent && error && (
          <Box>
            <Button sx={{ minHeight: 44 }} onClick={() => void loadConsent()} disabled={busy}>
              Retry loading consent
            </Button>
          </Box>
        )}
        {!loading && consent?.isGranted && (
          <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', flexWrap: 'wrap', gap: 1 }}>
            <Typography role="status" variant="body2">You have consented to the current disclosure.</Typography>
            <Button
              variant="outlined"
              color="secondary"
              size="small"
              sx={{ minHeight: 44 }}
              onClick={() => void withdraw()}
              disabled={busy}
            >
              {busy ? 'Withdrawing…' : 'Withdraw AI consent'}
            </Button>
          </Stack>
        )}
        {!loading && consent && !consent.isGranted && (
          <>
            <FormControlLabel
              sx={{ alignItems: 'flex-start', minHeight: 44, '& .MuiCheckbox-root': { pt: 0.25 } }}
              control={(
                <Checkbox
                  checked={accepted}
                  disabled={busy}
                  onChange={(event) => setAccepted(event.target.checked)}
                />
              )}
              label="I have read this disclosure and consent to the described external AI processing."
            />
            <Box>
              <Button
                variant="contained"
                sx={{ minHeight: 44, width: { xs: '100%', sm: 'auto' } }}
                disabled={busy || !accepted}
                onClick={() => void grant()}
              >
                {busy ? 'Saving consent…' : 'Consent to external AI processing'}
              </Button>
            </Box>
          </>
        )}
      </Stack>
    </Box>
  )
}
