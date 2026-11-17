import { useCallback, useEffect, useState } from 'react'
import {
  Alert,
  Box,
  Button,
  Checkbox,
  FormControlLabel,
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

export function ProviderConsentSettings({ token }: { token: string }) {
  const [consent, setConsent] = useState<ProviderConsent | null>(null)
  const [accepted, setAccepted] = useState(false)
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  const loadConsent = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      setConsent(await getProviderConsent(token))
    } catch (reason) {
      setError(message(reason))
    } finally {
      setLoading(false)
    }
  }, [token])

  useEffect(() => {
    let active = true
    getProviderConsent(token)
      .then((status) => {
        if (active) {
          setConsent(status)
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
  }, [token])

  async function grant() {
    if (!consent) return
    setBusy(true)
    setError('')
    setNotice('')
    try {
      setConsent(await grantProviderConsent(token, consent.disclosureVersion))
      setAccepted(false)
      setNotice('AI provider consent saved.')
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  async function withdraw() {
    setBusy(true)
    setError('')
    setNotice('')
    try {
      await withdrawProviderConsent(token)
      setConsent((current) => current
        ? { ...current, isGranted: false, withdrawnAt: new Date().toISOString() }
        : current)
      setAccepted(false)
      setNotice('AI provider consent withdrawn. External AI workflows are now blocked.')
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Box component="section" aria-labelledby="provider-consent-heading" sx={{ mt: 3 }}>
      <Stack spacing={1.5}>
        <Typography id="provider-consent-heading" component="h2" variant="h5">
          External AI processing and consent
        </Typography>
        <Alert severity="info">
          <Typography component="p">
            These optional workflows use the OpenAI API with GPT-6 Luna (gpt-6-luna) when a provider is configured.
            OpenAI says API content is not used to train models by default. Its standard abuse-monitoring process may
            retain prompts and responses for up to 30 days; this is not a zero-retention guarantee.
          </Typography>
          <Typography component="p">
            Extraction sends only the original source text, not its metadata or internal identifiers. Retrieval
            generation sends accepted concept and connection text and supporting evidence using temporary aliases;
            it does not resend the full original source or database IDs. Answer evaluation sends the active answer
            with the current question, reference answer, rubric, and approved evidence. A follow-up also includes the
            earlier answer and follow-up question. Account, source, session, and review-history IDs are not sent.
            Provider instructions and output schemas are also included.
          </Typography>
          <Typography component="p">
            Do not submit sensitive, confidential, or third-party information to these workflows. Source material
            remains in this application, and raw provider requests, answers, and responses are not written to
            application telemetry.
          </Typography>
          <Typography component="p">
            Answers and evaluation results may be kept in this application's append-only review history. Withdrawing
            consent blocks future external AI calls but does not delete sources, saved answers, evaluations, or
            review history already stored here.
          </Typography>
          <Typography component="p">
            Providers remain disabled by default. Consent does not enable a provider or guarantee availability;
            without both current consent and server-side provider configuration, requests are blocked.
          </Typography>
        </Alert>
        {error && <Alert severity="error">{error}</Alert>}
        {notice && <Alert severity="success">{notice}</Alert>}
        {loading && <Typography role="status">Loading AI provider consent…</Typography>}
        {!loading && !consent && error && (
          <Button onClick={() => void loadConsent()} disabled={busy}>Retry loading consent</Button>
        )}
        {!loading && consent?.isGranted && (
          <Stack direction="row" spacing={2} sx={{ alignItems: 'center' }}>
            <Typography role="status">You have consented to the current disclosure.</Typography>
            <Button onClick={() => void withdraw()} disabled={busy}>
              {busy ? 'Withdrawing…' : 'Withdraw AI consent'}
            </Button>
          </Stack>
        )}
        {!loading && consent && !consent.isGranted && (
          <>
            <FormControlLabel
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
