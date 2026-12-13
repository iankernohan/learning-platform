import { useCallback, useEffect, useRef, useState } from 'react'
import {
  Alert,
  Box,
  Button,
  Chip,
  Collapse,
  Divider,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from '@mui/material'
import {
  correctConcept,
  correctRelationship,
  getSourceKnowledge,
  processSource,
  reviewConcept,
  reviewRelationship,
} from './knowledge'
import { RetrievalItems } from './RetrievalItems'
import { ProviderTransmissionNotice } from './ProviderTransmissionNotice'
import type {
  ConceptCorrection,
  KnowledgeConcept,
  KnowledgeGraph,
  KnowledgeRelationship,
  KnowledgeReviewAction,
  KnowledgeReviewEvent,
} from './knowledge'
import type { LearningSource } from './sources'

type ConceptDraft = ConceptCorrection

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

function conceptDrafts(concepts: KnowledgeConcept[]): Record<string, ConceptDraft> {
  return Object.fromEntries(concepts.map((concept) => [concept.id, conceptDraft(concept)]))
}

function conceptDraft(concept: KnowledgeConcept): ConceptDraft {
  return {
    name: concept.name,
    definition: concept.definition,
    explanation: concept.explanation ?? '',
    applicationEvidence: concept.applicationEvidence ?? '',
  }
}

function isConceptDraftDirty(draft: ConceptDraft, concept: KnowledgeConcept) {
  const baseline = conceptDraft(concept)
  return draft.name !== baseline.name ||
    draft.definition !== baseline.definition ||
    draft.explanation !== baseline.explanation ||
    draft.applicationEvidence !== baseline.applicationEvidence
}

function historyFor(
  history: KnowledgeReviewEvent[],
  conceptId: string | null,
  relationshipId: string | null,
) {
  return history.filter((event) =>
    (conceptId !== null && event.conceptId === conceptId) ||
    (relationshipId !== null && event.relationshipId === relationshipId))
}

function ReviewHistory({ events }: { events: KnowledgeReviewEvent[] }) {
  if (events.length === 0) return null
  return (
    <Stack spacing={1}>
      <Typography variant="subtitle2">Review history</Typography>
      <Stack component="ul" spacing={1} sx={{ m: 0, p: 0, listStyle: 'none' }}>
        {events.map((event) => (
          <Box
            component="li"
            key={event.id}
            sx={{
              p: 1.25,
              borderRadius: 1.5,
              bgcolor: 'background.default',
              border: 1,
              borderColor: 'divider',
            }}
          >
            <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 600 }}>
              {event.action} · {event.actor} · {new Date(event.createdAt).toLocaleString()}
            </Typography>
            {event.oldValue && <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>Before: {event.oldValue}</Typography>}
            {event.newValue && <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>After: {event.newValue}</Typography>}
            {event.note && <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>Note: {event.note}</Typography>}
          </Box>
        ))}
      </Stack>
    </Stack>
  )
}

function ItemState({
  status,
  confidence,
  flags,
}: {
  status: string
  confidence: number
  flags: string[]
}) {
  const statusColor = status === 'Accepted'
    ? 'success'
    : status === 'Rejected'
      ? 'default'
      : 'warning'

  return (
    <Stack direction="row" spacing={0.75} useFlexGap sx={{ flexWrap: 'wrap', alignItems: 'center' }}>
      <Chip size="small" label={status} color={statusColor} variant="outlined" />
      <Chip size="small" variant="outlined" label={`Confidence: ${confidence}`} />
      {flags.map((flag) => <Chip size="small" color="warning" variant="outlined" label={flag} key={flag} />)}
      {flags.length === 0 && <Typography variant="caption" color="text.secondary">No review flags</Typography>}
    </Stack>
  )
}

function ConceptEditor({
  concept,
  graph,
  draft,
  note,
  busy,
  onDraftChange,
  onNoteChange,
  onCorrect,
  onReview,
}: {
  concept: KnowledgeConcept
  graph: KnowledgeGraph
  draft: ConceptDraft
  note: string
  busy: boolean
  onDraftChange: (draft: ConceptDraft) => void
  onNoteChange: (note: string) => void
  onCorrect: () => void
  onReview: (action: KnowledgeReviewAction) => void
}) {
  return (
    <Stack spacing={1.5} sx={{ pt: 1.5, borderTop: 1, borderColor: 'divider' }}>
      <Box
        sx={{
          p: 1.25,
          borderRadius: 1.5,
          bgcolor: 'background.default',
          border: 1,
          borderColor: 'divider',
        }}
      >
        <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 600, mb: 0.5 }}>
          Source evidence
        </Typography>
        <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
          {concept.evidence}
        </Typography>
      </Box>
      <TextField label="Concept name" size="small" fullWidth value={draft.name} disabled={busy} onChange={(event) => onDraftChange({ ...draft, name: event.target.value })} />
      <TextField label="Definition" size="small" fullWidth multiline minRows={2} value={draft.definition} disabled={busy} onChange={(event) => onDraftChange({ ...draft, definition: event.target.value })} />
      <TextField label="Explanation (optional)" size="small" fullWidth multiline minRows={2} value={draft.explanation} disabled={busy} onChange={(event) => onDraftChange({ ...draft, explanation: event.target.value })} />
      <TextField
        label="Application evidence (optional exact source excerpt)"
        size="small"
        fullWidth
        multiline
        minRows={2}
        value={draft.applicationEvidence}
        disabled={busy}
        onChange={(event) => onDraftChange({ ...draft, applicationEvidence: event.target.value })}
      />
      {concept.applicationEvidence && (
        <Typography variant="body2" color="text.secondary" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
          Current application evidence: {concept.applicationEvidence}
        </Typography>
      )}
      <Box>
        <Button size="small" variant="outlined" disabled={busy} onClick={onCorrect} sx={{ minHeight: 40 }}>
          Save concept correction
        </Button>
      </Box>
      <TextField label="Clarification note" size="small" fullWidth value={note} disabled={busy} onChange={(event) => onNoteChange(event.target.value)} />
      <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
        <Button size="small" variant="outlined" disabled={busy || !note.trim()} onClick={() => onReview('clarify')} sx={{ minHeight: 40 }}>
          Request concept clarification
        </Button>
      </Stack>
      <ReviewHistory events={historyFor(graph.reviewHistory, concept.id, null)} />
    </Stack>
  )
}

function ConceptRow({
  concept,
  graph,
  draft,
  note,
  expanded,
  busy,
  onToggleExpand,
  onDraftChange,
  onNoteChange,
  onCorrect,
  onReview,
}: {
  concept: KnowledgeConcept
  graph: KnowledgeGraph
  draft: ConceptDraft
  note: string
  expanded: boolean
  busy: boolean
  onToggleExpand: () => void
  onDraftChange: (draft: ConceptDraft) => void
  onNoteChange: (note: string) => void
  onCorrect: () => void
  onReview: (action: KnowledgeReviewAction) => void
}) {
  const isNeedsReview = concept.reviewStatus === 'NeedsReview' || concept.reviewStatus === 'ClarificationRequested'

  return (
    <Stack component="article" spacing={1.25} sx={{ border: 1, borderColor: 'divider', borderRadius: 2, p: { xs: 1.5, sm: 2 }, bgcolor: 'background.paper' }}>
      <Stack direction="row" spacing={1} sx={{ alignItems: 'flex-start', justifyContent: 'space-between', flexWrap: 'wrap', gap: 1 }}>
        <Stack spacing={0.75} sx={{ minWidth: 0, flex: 1 }}>
          <Typography component="h4" variant="subtitle1" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>
            {concept.name}
          </Typography>
          <ItemState status={concept.reviewStatus} confidence={concept.confidence} flags={concept.reviewFlags} />
        </Stack>
        <Stack direction="row" spacing={0.75} useFlexGap sx={{ flexWrap: 'wrap', flexShrink: 0 }}>
          {concept.reviewStatus !== 'Accepted' && (
            <Button size="small" variant={isNeedsReview ? 'contained' : 'outlined'} disabled={busy} onClick={() => onReview('accept')} sx={{ minHeight: 36 }}>
              Accept
            </Button>
          )}
          <Button size="small" variant="text" disabled={busy} onClick={onToggleExpand} sx={{ minHeight: 36 }}>
            {expanded ? 'Hide details' : isNeedsReview ? 'Edit' : 'Inspect / edit'}
          </Button>
          {concept.reviewStatus !== 'Rejected' && (
            <Button size="small" color="error" variant="text" disabled={busy} onClick={() => onReview('reject')} sx={{ minHeight: 36 }}>
              Reject
            </Button>
          )}
        </Stack>
      </Stack>
      {isNeedsReview && (
        <>
          <Typography variant="body2" color="text.secondary" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
            {concept.definition}
          </Typography>
          {!expanded && (
            <Typography variant="caption" color="text.secondary" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
              Evidence: {concept.evidence}
            </Typography>
          )}
        </>
      )}
      {expanded && (
        <ConceptEditor
          concept={concept}
          graph={graph}
          draft={draft}
          note={note}
          busy={busy}
          onDraftChange={onDraftChange}
          onNoteChange={onNoteChange}
          onCorrect={onCorrect}
          onReview={onReview}
        />
      )}
    </Stack>
  )
}

function RelationshipEditor({
  relationship,
  graph,
  relationshipType,
  note,
  busy,
  onTypeChange,
  onNoteChange,
  onCorrect,
  onReview,
}: {
  relationship: KnowledgeRelationship
  graph: KnowledgeGraph
  relationshipType: string
  note: string
  busy: boolean
  onTypeChange: (type: string) => void
  onNoteChange: (note: string) => void
  onCorrect: () => void
  onReview: (action: KnowledgeReviewAction) => void
}) {
  return (
    <Stack spacing={1.5} sx={{ pt: 1.5, borderTop: 1, borderColor: 'divider' }}>
      <Box
        sx={{
          p: 1.25,
          borderRadius: 1.5,
          bgcolor: 'background.default',
          border: 1,
          borderColor: 'divider',
        }}
      >
        <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 600, mb: 0.5 }}>
          Source evidence
        </Typography>
        <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
          {relationship.evidence}
        </Typography>
      </Box>
      <TextField
        label="Relationship type"
        select
        size="small"
        fullWidth
        value={relationshipType}
        disabled={busy}
        onChange={(event) => onTypeChange(event.target.value)}
      >
        {['Uses', 'DependsOn', 'ExampleOf', 'ContrastsWith', 'PartOf', 'RelatedTo'].map((type) => (
          <MenuItem key={type} value={type}>{type}</MenuItem>
        ))}
      </TextField>
      <Box>
        <Button size="small" variant="outlined" disabled={busy} onClick={onCorrect} sx={{ minHeight: 40 }}>
          Save relationship correction
        </Button>
      </Box>
      <TextField label="Clarification note" size="small" fullWidth value={note} disabled={busy} onChange={(event) => onNoteChange(event.target.value)} />
      <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
        <Button size="small" variant="outlined" disabled={busy || !note.trim()} onClick={() => onReview('clarify')} sx={{ minHeight: 40 }}>
          Request relationship clarification
        </Button>
      </Stack>
      <ReviewHistory events={historyFor(graph.reviewHistory, null, relationship.id)} />
    </Stack>
  )
}

function RelationshipRow({
  relationship,
  graph,
  labels,
  relationshipType,
  note,
  expanded,
  busy,
  onToggleExpand,
  onTypeChange,
  onNoteChange,
  onCorrect,
  onReview,
}: {
  relationship: KnowledgeRelationship
  graph: KnowledgeGraph
  labels: Map<string, string>
  relationshipType: string
  note: string
  expanded: boolean
  busy: boolean
  onToggleExpand: () => void
  onTypeChange: (type: string) => void
  onNoteChange: (note: string) => void
  onCorrect: () => void
  onReview: (action: KnowledgeReviewAction) => void
}) {
  const isNeedsReview = relationship.reviewStatus === 'NeedsReview' || relationship.reviewStatus === 'ClarificationRequested'
  const title = `${labels.get(relationship.fromConceptId) ?? 'Unknown concept'} — ${relationship.type} → ${labels.get(relationship.toConceptId) ?? 'Unknown concept'}`

  return (
    <Stack component="article" spacing={1.25} sx={{ border: 1, borderColor: 'divider', borderRadius: 2, p: { xs: 1.5, sm: 2 }, bgcolor: 'background.paper' }}>
      <Stack direction="row" spacing={1} sx={{ alignItems: 'flex-start', justifyContent: 'space-between', flexWrap: 'wrap', gap: 1 }}>
        <Stack spacing={0.75} sx={{ minWidth: 0, flex: 1 }}>
          <Typography component="h4" variant="subtitle1" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>
            {title}
          </Typography>
          <ItemState status={relationship.reviewStatus} confidence={relationship.confidence} flags={relationship.reviewFlags} />
        </Stack>
        <Stack direction="row" spacing={0.75} useFlexGap sx={{ flexWrap: 'wrap', flexShrink: 0 }}>
          {relationship.reviewStatus !== 'Accepted' && (
            <Button size="small" variant={isNeedsReview ? 'contained' : 'outlined'} disabled={busy} onClick={() => onReview('accept')} sx={{ minHeight: 36 }}>
              Accept
            </Button>
          )}
          <Button size="small" variant="text" disabled={busy} onClick={onToggleExpand} sx={{ minHeight: 36 }}>
            {expanded ? 'Hide details' : isNeedsReview ? 'Edit' : 'Inspect / edit'}
          </Button>
          {relationship.reviewStatus !== 'Rejected' && (
            <Button size="small" color="error" variant="text" disabled={busy} onClick={() => onReview('reject')} sx={{ minHeight: 36 }}>
              Reject
            </Button>
          )}
        </Stack>
      </Stack>
      {isNeedsReview && !expanded && (
        <Typography variant="caption" color="text.secondary" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
          Evidence: {relationship.evidence}
        </Typography>
      )}
      {expanded && (
        <RelationshipEditor
          relationship={relationship}
          graph={graph}
          relationshipType={relationshipType}
          note={note}
          busy={busy}
          onTypeChange={onTypeChange}
          onNoteChange={onNoteChange}
          onCorrect={onCorrect}
          onReview={onReview}
        />
      )}
    </Stack>
  )
}

export function KnowledgeReview({
  token,
  source,
  onClose,
  onDelete,
}: {
  token: string
  source: LearningSource
  onClose: () => void
  onDelete?: () => void
}) {
  const [graph, setGraph] = useState<KnowledgeGraph | null>(null)
  const graphRef = useRef<KnowledgeGraph | null>(null)
  const [drafts, setDrafts] = useState<Record<string, ConceptDraft>>({})
  const [relationshipTypes, setRelationshipTypes] = useState<Record<string, string>>({})
  const [notes, setNotes] = useState<Record<string, string>>({})
  const [expandedIds, setExpandedIds] = useState<Record<string, boolean>>({})
  const [acceptedOpen, setAcceptedOpen] = useState(true)
  const [rejectedOpen, setRejectedOpen] = useState(true)
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  const applyGraph = useCallback((
    next: KnowledgeGraph,
    resetConceptId?: string,
    resetRelationshipId?: string,
  ) => {
    const previous = graphRef.current
    setDrafts((current) => Object.fromEntries(next.concepts.map((concept) => {
      const draft = current[concept.id]
      const previousConcept = previous?.concepts.find((item) => item.id === concept.id)
      const preserve = concept.id !== resetConceptId &&
        draft !== undefined &&
        previousConcept !== undefined &&
        isConceptDraftDirty(draft, previousConcept)
      return [concept.id, preserve ? draft : conceptDraft(concept)]
    })))
    setRelationshipTypes((current) => Object.fromEntries(next.relationships.map((relationship) => {
      const type = current[relationship.id]
      const previousRelationship = previous?.relationships.find((item) => item.id === relationship.id)
      const preserve = relationship.id !== resetRelationshipId &&
        type !== undefined &&
        previousRelationship !== undefined &&
        type !== previousRelationship.type
      return [relationship.id, preserve ? type : relationship.type]
    })))
    graphRef.current = next
    setGraph(next)
  }, [])

  const loadKnowledge = useCallback(async (
    resetConceptId?: string,
    resetRelationshipId?: string,
  ): Promise<boolean> => {
    try {
      const next = await getSourceKnowledge(token, source.id)
      setError('')
      applyGraph(next, resetConceptId, resetRelationshipId)
      return true
    } catch (reason) {
      setError(message(reason))
      return false
    } finally {
      setLoading(false)
    }
  }, [applyGraph, source.id, token])

  useEffect(() => {
    let active = true
    getSourceKnowledge(token, source.id)
      .then((next) => {
        if (active) {
          setError('')
          applyGraph(next)
        }
      })
      .catch((reason: unknown) => {
        if (active) setError(message(reason))
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => { active = false }
  }, [applyGraph, source.id, token])

  async function runReview(
    action: () => Promise<unknown>,
    resetConceptId?: string,
    resetRelationshipId?: string,
  ) {
    setBusy(true)
    setError('')
    setNotice('')
    try {
      await action()
      if (await loadKnowledge(resetConceptId, resetRelationshipId)) setNotice('Knowledge updated.')
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  async function acceptAllPending() {
    if (!graph) return
    const pendingConcepts = graph.concepts.filter((c) => c.reviewStatus === 'NeedsReview' || c.reviewStatus === 'ClarificationRequested')
    const pendingRelationships = graph.relationships.filter((r) => r.reviewStatus === 'NeedsReview' || r.reviewStatus === 'ClarificationRequested')
    if (pendingConcepts.length === 0 && pendingRelationships.length === 0) return

    setBusy(true)
    setError('')
    setNotice('')
    try {
      for (const concept of pendingConcepts) {
        await reviewConcept(token, concept.id, 'accept')
      }
      for (const relationship of pendingRelationships) {
        await reviewRelationship(token, relationship.id, 'accept')
      }
      if (await loadKnowledge()) setNotice('All pending knowledge items accepted.')
    } catch (reason) {
      setError(message(reason))
      await loadKnowledge()
    } finally {
      setBusy(false)
    }
  }

  async function process() {
    setBusy(true)
    setError('')
    setNotice('')
    try {
      const next = await processSource(token, source.id)
      applyGraph(next)
      setNotice('Source processing completed.')
    } catch (reason) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  function toggleExpand(id: string) {
    setExpandedIds((current) => ({ ...current, [id]: !current[id] }))
  }

  const labels = new Map((graph?.concepts ?? []).map((concept) => [concept.id, concept.name]))
  const topicLabel = source.topic || source.subject || 'General'

  const isPending = (status: string) => status === 'NeedsReview' || status === 'ClarificationRequested'
  const needsReviewConcepts = (graph?.concepts ?? []).filter((c) => isPending(c.reviewStatus))
  const needsReviewRelationships = (graph?.relationships ?? []).filter((r) => isPending(r.reviewStatus))
  const needsReviewCount = needsReviewConcepts.length + needsReviewRelationships.length

  const acceptedConcepts = (graph?.concepts ?? []).filter((c) => c.reviewStatus === 'Accepted')
  const acceptedRelationships = (graph?.relationships ?? []).filter((r) => r.reviewStatus === 'Accepted')
  const acceptedCount = acceptedConcepts.length + acceptedRelationships.length

  const rejectedConcepts = (graph?.concepts ?? []).filter((c) => c.reviewStatus === 'Rejected')
  const rejectedRelationships = (graph?.relationships ?? []).filter((r) => r.reviewStatus === 'Rejected')
  const rejectedCount = rejectedConcepts.length + rejectedRelationships.length

  function renderConceptRow(concept: KnowledgeConcept) {
    return (
      <ConceptRow
        key={concept.id}
        concept={concept}
        graph={graph!}
        draft={drafts[concept.id] ?? conceptDraft(concept)}
        note={notes[concept.id] ?? ''}
        expanded={Boolean(expandedIds[concept.id])}
        busy={busy}
        onToggleExpand={() => toggleExpand(concept.id)}
        onDraftChange={(draft) => setDrafts((current) => ({ ...current, [concept.id]: draft }))}
        onNoteChange={(note) => setNotes((current) => ({ ...current, [concept.id]: note }))}
        onCorrect={() => {
          const draft = drafts[concept.id] ?? conceptDrafts([concept])[concept.id]
          void runReview(async () => {
            await correctConcept(token, concept.id, {
              name: draft.name,
              definition: draft.definition,
              explanation: draft.explanation || null,
              applicationEvidence: draft.applicationEvidence || null,
            })
          }, concept.id)
        }}
        onReview={(action) => void runReview(
          () => reviewConcept(token, concept.id, action, notes[concept.id]),
        )}
      />
    )
  }

  function renderRelationshipRow(relationship: KnowledgeRelationship) {
    return (
      <RelationshipRow
        key={relationship.id}
        relationship={relationship}
        graph={graph!}
        labels={labels}
        relationshipType={relationshipTypes[relationship.id] ?? relationship.type}
        note={notes[relationship.id] ?? ''}
        expanded={Boolean(expandedIds[relationship.id])}
        busy={busy}
        onToggleExpand={() => toggleExpand(relationship.id)}
        onTypeChange={(type) => setRelationshipTypes((current) => ({ ...current, [relationship.id]: type }))}
        onNoteChange={(note) => setNotes((current) => ({ ...current, [relationship.id]: note }))}
        onCorrect={() => void runReview(() => correctRelationship(
          token,
          relationship.id,
          relationshipTypes[relationship.id] ?? relationship.type,
        ), undefined, relationship.id)}
        onReview={(action) => void runReview(() => reviewRelationship(
          token,
          relationship.id,
          action,
          notes[relationship.id],
        ))}
      />
    )
  }

  return (
    <Stack spacing={2.5}>
      <Stack spacing={1}>
        <Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 1, flexWrap: 'wrap' }}>
          <Button
            size="small"
            variant="text"
            onClick={onClose}
            sx={{ minHeight: 40, px: 1, ml: -1, color: 'text.secondary' }}
          >
            ← Back to Sources
          </Button>
          {onDelete && (
            <Button
              size="small"
              variant="outlined"
              color="error"
              onClick={onDelete}
              sx={{ minHeight: 44 }}
            >
              Delete
            </Button>
          )}
        </Box>
        <Stack spacing={0.75}>
          <Typography component="h2" variant="h5">Knowledge review</Typography>
          <Typography variant="body2" color="text.secondary" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
            Source: {source.subject || source.topic || source.source || source.createdAt}
          </Typography>
        </Stack>
      </Stack>

      {error && <Alert severity="error">{error}</Alert>}
      {notice && <Alert severity="success">{notice}</Alert>}
      {loading && <Typography role="status" variant="body2" color="text.secondary">Loading knowledge…</Typography>}
      {!loading && !graph && (
        <Box>
          <Button variant="outlined" onClick={() => { setLoading(true); void loadKnowledge() }} sx={{ minHeight: 44 }}>
            Retry loading knowledge
          </Button>
        </Box>
      )}
      {!loading && graph && <>
        <Box>
          <Button
            variant="contained"
            disabled={busy}
            onClick={() => void process()}
            sx={{ minHeight: 44, width: { xs: '100%', sm: 'auto' } }}
          >
            {busy ? 'Processing…' : 'Process source'}
          </Button>
        </Box>
        {graph.concepts.length === 0 && graph.relationships.length === 0 && (
          <Typography variant="body2" color="text.secondary">
            No concepts or relationships are available for this source yet.
          </Typography>
        )}

        {(graph.concepts.length > 0 || graph.relationships.length > 0) && (
          <Stack spacing={1.5} component="section" aria-label="Needs Review">
            <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap' }}>
              <Typography component="h3" variant="h6">
                Needs Review ({needsReviewCount})
              </Typography>
              {needsReviewCount > 0 && (
                <Button
                  size="small"
                  variant="contained"
                  disabled={busy}
                  onClick={() => void acceptAllPending()}
                  sx={{ minHeight: 40 }}
                >
                  Accept all
                </Button>
              )}
            </Stack>
            {needsReviewCount === 0 ? (
              <Typography variant="body2" color="text.secondary">
                No flagged or low-confidence items need review.
              </Typography>
            ) : (
              <Stack spacing={1.25}>
                <Typography variant="subtitle2" color="text.secondary">
                  Topic: {topicLabel}
                </Typography>
                {needsReviewConcepts.map(renderConceptRow)}
                {needsReviewRelationships.map(renderRelationshipRow)}
              </Stack>
            )}
          </Stack>
        )}

        {acceptedCount > 0 && (
          <Stack spacing={1.25} component="section" aria-label="Accepted knowledge">
            <Stack direction="row" spacing={1} sx={{ alignItems: 'center', justifyContent: 'space-between' }}>
              <Typography component="h3" variant="h6">
                Accepted ({acceptedCount})
              </Typography>
              <Button
                size="small"
                variant="text"
                aria-expanded={acceptedOpen}
                onClick={() => setAcceptedOpen((open) => !open)}
                sx={{ minHeight: 36 }}
              >
                {acceptedOpen ? 'Hide' : 'Show'}
              </Button>
            </Stack>
            <Collapse in={acceptedOpen}>
              <Stack spacing={1.25}>
                <Typography variant="subtitle2" color="text.secondary">
                  Topic: {topicLabel}
                </Typography>
                {acceptedConcepts.map(renderConceptRow)}
                {acceptedRelationships.map(renderRelationshipRow)}
              </Stack>
            </Collapse>
          </Stack>
        )}

        {rejectedCount > 0 && (
          <Stack spacing={1.25} component="section" aria-label="Rejected knowledge">
            <Stack direction="row" spacing={1} sx={{ alignItems: 'center', justifyContent: 'space-between' }}>
              <Typography component="h3" variant="h6">
                Rejected ({rejectedCount})
              </Typography>
              <Button
                size="small"
                variant="text"
                aria-expanded={rejectedOpen}
                onClick={() => setRejectedOpen((open) => !open)}
                sx={{ minHeight: 36 }}
              >
                {rejectedOpen ? 'Hide' : 'Show'}
              </Button>
            </Stack>
            <Collapse in={rejectedOpen}>
              <Stack spacing={1.25}>
                <Typography variant="subtitle2" color="text.secondary">
                  Topic: {topicLabel}
                </Typography>
                {rejectedConcepts.map(renderConceptRow)}
                {rejectedRelationships.map(renderRelationshipRow)}
              </Stack>
            </Collapse>
          </Stack>
        )}

        <Divider />

        <RetrievalItems
          token={token}
          sourceId={source.id}
          approvedConceptCount={acceptedConcepts.length}
        />
      </>}
      <ProviderTransmissionNotice workflow="extraction" />
    </Stack>
  )
}
