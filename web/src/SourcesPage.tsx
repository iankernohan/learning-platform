import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  IconButton,
  InputAdornment,
  Menu,
  MenuItem,
  Paper,
  Skeleton,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material'
import { alpha } from '@mui/material/styles'
import { KnowledgeReview } from './KnowledgeReview'
import { SectionPaper } from './SectionPaper'
import { SourceMarkdownPreview } from './SourceMarkdownPreview'
import { deleteSource, listSources } from './sources'
import type { LearningSource, SourceStatusFilter } from './sources'
import {
  formatCascadeImpact,
  formatSourceDate,
  getSourceTitle,
} from './sourceFormat'
import { formatRelativeRecallTime } from './fsrsScheduleFormat'

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

function mergeSources(recentlyCaptured: LearningSource[], fetched: LearningSource[]): LearningSource[] {
  const seen = new Set<string>()
  const merged: LearningSource[] = []
  for (const item of [...recentlyCaptured, ...fetched]) {
    if (!seen.has(item.id)) {
      seen.add(item.id)
      merged.push(item)
    }
  }
  return merged
}

function matchesClientFilter(item: LearningSource, query: string, status: SourceStatusFilter): boolean {
  const trimmed = query.trim().toLowerCase()
  if (trimmed) {
    const inText = item.originalText.toLowerCase().includes(trimmed)
    const inSubject = item.subject?.toLowerCase().includes(trimmed) ?? false
    const inTopic = item.topic?.toLowerCase().includes(trimmed) ?? false
    const inSource = item.source?.toLowerCase().includes(trimmed) ?? false
    const inTags = (item.tags ?? []).some((tag) => tag.toLowerCase().includes(trimmed))
    if (!inText && !inSubject && !inTopic && !inSource && !inTags) {
      return false
    }
  }

  if (status === 'needs-review') {
    return (item.needsReviewCount ?? 0) > 0
  }
  if (status === 'unprocessed') {
    if (item.processingStatus !== undefined && item.processingStatus !== 'Completed') {
      return true
    }
    if (item.conceptCount !== undefined) {
      return item.conceptCount === 0
    }
    return false
  }
  if (status === 'ready') {
    return (item.conceptCount ?? 0) > 0 && (item.needsReviewCount ?? 0) === 0
  }
  return true
}

function isTypingElement(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false
  const tag = target.tagName
  return tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || target.isContentEditable
}

function MoreActionsIcon() {
  return (
    <svg
      width="20"
      height="20"
      viewBox="0 0 24 24"
      fill="currentColor"
      aria-hidden="true"
    >
      <circle cx="12" cy="5" r="1.75" />
      <circle cx="12" cy="12" r="1.75" />
      <circle cx="12" cy="19" r="1.75" />
    </svg>
  )
}

function SearchIcon() {
  return (
    <svg
      width="18"
      height="18"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
    >
      <circle cx="11" cy="11" r="8" />
      <path d="m21 21-4.3-4.3" />
    </svg>
  )
}

function SourcePipelineStatus({ item }: { item: LearningSource }) {
  const needsReview = item.needsReviewCount ?? 0
  const concepts = item.conceptCount
  const recallItems = item.activeRetrievalItemCount
  const hasCounts = concepts !== undefined || recallItems !== undefined

  const summaryParts: string[] = []
  if (concepts !== undefined && concepts > 0) {
    summaryParts.push(`${concepts} ${concepts === 1 ? 'concept' : 'concepts'}`)
  }
  if (recallItems !== undefined && recallItems > 0) {
    summaryParts.push(`${recallItems} ${recallItems === 1 ? 'recall item' : 'recall items'}`)
  }
  if (item.nextDueAt) {
    summaryParts.push(`next recall ${formatRelativeRecallTime(item.nextDueAt)}`)
  }

  if (needsReview > 0) {
    return (
      <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap', alignItems: 'center' }}>
        <Chip
          size="small"
          color="warning"
          variant="outlined"
          label={`${needsReview} ${needsReview === 1 ? 'needs review' : 'need review'}`}
          sx={{ fontVariantNumeric: 'tabular-nums' }}
        />
        {summaryParts.length > 0 && (
          <Typography variant="body2" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
            {summaryParts.join(' · ')}
          </Typography>
        )}
      </Stack>
    )
  }

  if (item.processingStatus === 'Failed') {
    return (
      <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap', alignItems: 'center' }}>
        <Chip size="small" color="error" variant="outlined" label="Processing failed" />
      </Stack>
    )
  }

  if (item.processingStatus === 'Processing') {
    return (
      <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap', alignItems: 'center' }}>
        <Chip size="small" color="info" variant="outlined" label="Processing…" />
      </Stack>
    )
  }

  if (summaryParts.length > 0) {
    return (
      <Typography variant="body2" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
        {summaryParts.join(' · ')}
      </Typography>
    )
  }

  if (item.processingStatus === 'Pending' || (hasCounts && (concepts ?? 0) === 0)) {
    return (
      <Typography variant="body2" color="text.secondary">
        Not processed yet
      </Typography>
    )
  }

  return null
}

const MAX_VISIBLE_TAGS = 3

export function SourcesPage({
  token,
  recentlyCaptured = [],
  selectedSource: controlledSelectedSource,
  onSelectSource,
  initialSelectedSource = null,
  initialSourceId = null,
  onDeepLinkResolved,
  onClearInitialSelectedSource,
  onNavigateToCapture,
  onSourceDeleted,
  onKnowledgeChanged,
}: {
  token: string
  recentlyCaptured?: LearningSource[]
  selectedSource?: LearningSource | null
  onSelectSource?: (source: LearningSource | null) => void
  initialSelectedSource?: LearningSource | null
  initialSourceId?: string | null
  onDeepLinkResolved?: () => void
  onClearInitialSelectedSource?: () => void
  onNavigateToCapture?: () => void
  onSourceDeleted?: (sourceId: string) => void
  onKnowledgeChanged?: () => void
}) {
  const [fetchedItems, setFetchedItems] = useState<LearningSource[]>([])
  const [total, setTotal] = useState(0)
  const [loadedFilterKey, setLoadedFilterKey] = useState<string | null>(null)
  const [retrying, setRetrying] = useState(false)
  const [loadingMore, setLoadingMore] = useState(false)
  const [initialError, setInitialError] = useState('')
  const [loadMoreError, setLoadMoreError] = useState('')
  const [deepLinkNotice, setDeepLinkNotice] = useState('')
  const [internalSelectedSource, setInternalSelectedSource] = useState<LearningSource | null>(null)
  const [sourcesToDelete, setSourcesToDelete] = useState<LearningSource[]>([])
  const [deleting, setDeleting] = useState(false)
  const [deleteError, setDeleteError] = useState('')
  const [deleteNotice, setDeleteNotice] = useState('')
  const [paginationAnnouncement, setPaginationAnnouncement] = useState('')
  const [searchInput, setSearchInput] = useState('')
  const [debouncedQuery, setDebouncedQuery] = useState('')
  const [statusFilter, setStatusFilter] = useState<SourceStatusFilter>('all')
  const [selectionMode, setSelectionMode] = useState(false)
  const [selectedIds, setSelectedIds] = useState<Set<string>>(() => new Set())
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null)
  const [menuSource, setMenuSource] = useState<LearningSource | null>(null)

  const latestTokenRef = useRef(token)
  const requestIdRef = useRef(0)
  const savedScrollYRef = useRef(0)
  const searchInputRef = useRef<HTMLInputElement | null>(null)
  const headingRef = useRef<HTMLHeadingElement | null>(null)
  const emptyCaptureButtonRef = useRef<HTMLButtonElement | null>(null)
  const rowButtonRefs = useRef<Record<string, HTMLButtonElement | null>>({})

  useEffect(() => {
    latestTokenRef.current = token
  }, [token])

  const isControlled = onSelectSource !== undefined
  const activeSelectedSource = isControlled
    ? (controlledSelectedSource ?? null)
    : (internalSelectedSource ?? initialSelectedSource)

  const selectSource = useCallback((next: LearningSource | null) => {
    if (next && !activeSelectedSource) {
      savedScrollYRef.current = typeof window !== 'undefined' ? window.scrollY : 0
      if (typeof window !== 'undefined' && typeof window.scrollTo === 'function') {
        window.scrollTo(0, 0)
      }
    }
    if (isControlled) {
      onSelectSource(next)
    } else {
      setInternalSelectedSource(next)
      if (!next) {
        onClearInitialSelectedSource?.()
      }
    }
  }, [activeSelectedSource, isControlled, onClearInitialSelectedSource, onSelectSource])

  const previousSelectedIdRef = useRef<string | null>(activeSelectedSource?.id ?? null)
  useEffect(() => {
    const previousId = previousSelectedIdRef.current
    const currentId = activeSelectedSource?.id ?? null
    previousSelectedIdRef.current = currentId
    if (previousId && !currentId && typeof window !== 'undefined' && typeof window.scrollTo === 'function') {
      window.scrollTo(0, savedScrollYRef.current)
    }
  }, [activeSelectedSource])

  useEffect(() => {
    const trimmed = searchInput.trim()
    if (trimmed === debouncedQuery) return
    const timer = window.setTimeout(() => {
      setDebouncedQuery(trimmed)
    }, 200)
    return () => window.clearTimeout(timer)
  }, [searchInput, debouncedQuery])

  const activeFilter = useMemo(
    () => (debouncedQuery || statusFilter !== 'all'
      ? { q: debouncedQuery || undefined, status: statusFilter }
      : undefined),
    [debouncedQuery, statusFilter],
  )
  const activeFilterKey = `${debouncedQuery}\0${statusFilter}`
  const loading = loadedFilterKey !== activeFilterKey || retrying

  const retryLoad = useCallback(async () => {
    const requestId = ++requestIdRef.current
    setRetrying(true)
    setInitialError('')
    setLoadMoreError('')
    try {
      const page = await listSources(latestTokenRef.current, 0, activeFilter)
      if (requestIdRef.current !== requestId) return
      setFetchedItems(page.items)
      setTotal(page.totalCount)
      setInitialError('')
      setLoadedFilterKey(activeFilterKey)
    } catch (error) {
      if (requestIdRef.current !== requestId) return
      setInitialError(message(error))
      setLoadedFilterKey(activeFilterKey)
    } finally {
      if (requestIdRef.current === requestId) {
        setRetrying(false)
      }
    }
  }, [activeFilter, activeFilterKey])

  useEffect(() => {
    const requestId = ++requestIdRef.current
    listSources(latestTokenRef.current, 0, activeFilter)
      .then((page) => {
        if (requestIdRef.current !== requestId) return
        setFetchedItems(page.items)
        setTotal(page.totalCount)
        setInitialError('')
        setLoadMoreError('')
        setLoadedFilterKey(activeFilterKey)
      })
      .catch((error: unknown) => {
        if (requestIdRef.current !== requestId) return
        setInitialError(message(error))
        setLoadedFilterKey(activeFilterKey)
      })
    return () => {
      requestIdRef.current += 1
    }
  }, [activeFilter, activeFilterKey])

  const isFilterActive = searchInput.trim().length > 0 || statusFilter !== 'all'

  const mergedItems = useMemo(
    () => mergeSources(recentlyCaptured, fetchedItems),
    [recentlyCaptured, fetchedItems],
  )

  const items = useMemo(
    () => (isFilterActive
      ? mergedItems.filter((item) => matchesClientFilter(item, searchInput, statusFilter))
      : mergedItems),
    [isFilterActive, mergedItems, searchInput, statusFilter],
  )

  const effectiveTotal = isFilterActive
    ? Math.max(total, items.length)
    : Math.max(total, mergedItems.length)
  const remainingCount = Math.max(0, total - fetchedItems.length)

  const deepLinkAttemptedRef = useRef<string | null>(null)
  useEffect(() => {
    if (!initialSourceId || activeSelectedSource) {
      if (!initialSourceId) {
        deepLinkAttemptedRef.current = null
      }
      return
    }
    const existing = mergedItems.find((item) => item.id === initialSourceId)
    if (existing) {
      deepLinkAttemptedRef.current = initialSourceId
      const timer = window.setTimeout(() => {
        setDeepLinkNotice('')
        selectSource(existing)
        onDeepLinkResolved?.()
      }, 0)
      return () => window.clearTimeout(timer)
    }
    if (loadedFilterKey !== activeFilterKey || retrying || initialError) return
    if (deepLinkAttemptedRef.current === initialSourceId) return
    deepLinkAttemptedRef.current = initialSourceId

    let cancelled = false
    const MAX_EXTRA_PAGES = 5
    const startOffset = fetchedItems.length
    const startTotal = total
    async function findAcrossPages() {
      if (startOffset >= startTotal) {
        if (!cancelled) {
          setDeepLinkNotice('The linked source could not be found.')
          onDeepLinkResolved?.()
        }
        return
      }
      const collected: LearningSource[] = []
      let nextOffset = startOffset
      let currentTotal = startTotal
      let matched: LearningSource | null = null
      let failed = false

      for (let pageIndex = 0; pageIndex < MAX_EXTRA_PAGES && nextOffset < currentTotal; pageIndex += 1) {
        try {
          const extraPage = await listSources(latestTokenRef.current, nextOffset)
          if (cancelled) return
          currentTotal = extraPage.totalCount
          collected.push(...extraPage.items)
          const match = extraPage.items.find((item) => item.id === initialSourceId)
          if (match) {
            matched = match
            break
          }
          if (extraPage.items.length === 0) break
          nextOffset += extraPage.items.length
        } catch {
          failed = true
          break
        }
      }

      if (cancelled) return
      if (collected.length > 0) {
        setTotal(currentTotal)
        setFetchedItems((current) => {
          const additions = collected.filter((item) => !current.some((e) => e.id === item.id))
          return additions.length > 0 ? [...current, ...additions] : current
        })
      }

      if (matched) {
        setDeepLinkNotice('')
        selectSource(matched)
        onDeepLinkResolved?.()
      } else if (failed) {
        setDeepLinkNotice('Could not look up the linked source right now.')
        onDeepLinkResolved?.()
      } else {
        setDeepLinkNotice('The linked source could not be found in recent pages.')
        onDeepLinkResolved?.()
      }
    }
    void findAcrossPages()
    return () => {
      cancelled = true
    }
  }, [
    activeFilterKey,
    activeSelectedSource,
    fetchedItems.length,
    initialError,
    initialSourceId,
    loadedFilterKey,
    mergedItems,
    onDeepLinkResolved,
    retrying,
    selectSource,
    total,
  ])

  useEffect(() => {
    function handleKeyDown(event: KeyboardEvent) {
      if (sourcesToDelete.length > 0 || menuAnchor !== null) return
      if (event.key === '/' && !activeSelectedSource && !event.ctrlKey && !event.metaKey && !event.altKey) {
        if (isTypingElement(event.target)) return
        if (searchInputRef.current) {
          event.preventDefault()
          searchInputRef.current.focus()
        }
      } else if (event.key === 'Escape' && activeSelectedSource) {
        if (isTypingElement(event.target)) return
        event.preventDefault()
        selectSource(null)
      }
    }
    window.addEventListener('keydown', handleKeyDown)
    return () => window.removeEventListener('keydown', handleKeyDown)
  }, [activeSelectedSource, menuAnchor, selectSource, sourcesToDelete.length])

  async function loadMore() {
    setLoadingMore(true)
    setLoadMoreError('')
    try {
      const page = await listSources(latestTokenRef.current, fetchedItems.length, activeFilter)
      let addedCount = 0
      setFetchedItems((current) => {
        const nextItems = page.items.filter((item) => !current.some((existing) => existing.id === item.id))
        addedCount = nextItems.length
        return [...current, ...nextItems]
      })
      setTotal(page.totalCount)
      if (addedCount > 0) {
        setPaginationAnnouncement(`Loaded ${addedCount} more ${addedCount === 1 ? 'source' : 'sources'}.`)
      }
    } catch (error) {
      setLoadMoreError(message(error))
    } finally {
      setLoadingMore(false)
    }
  }

  function applyQueryFilter(term: string) {
    const trimmed = term.trim()
    const next = searchInput.trim().toLowerCase() === trimmed.toLowerCase() ? '' : trimmed
    setSearchInput(next)
    setDebouncedQuery(next)
  }

  function clearFilters() {
    setSearchInput('')
    setDebouncedQuery('')
    setStatusFilter('all')
  }

  function closeMenu() {
    setMenuAnchor(null)
    setMenuSource(null)
  }

  function openDeleteDialog(targets: LearningSource[]) {
    setDeleteError('')
    setSourcesToDelete(targets)
  }

  function closeDeleteDialog() {
    if (deleting) return
    setSourcesToDelete([])
    setDeleteError('')
  }

  function toggleRowSelection(id: string) {
    setSelectedIds((current) => {
      const next = new Set(current)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  }

  function exitSelectionMode() {
    setSelectionMode(false)
    setSelectedIds(new Set())
  }

  function focusAfterDeletion(deletedIds: Set<string>) {
    const remaining = items.filter((item) => !deletedIds.has(item.id))
    const firstDeletedIndex = items.findIndex((item) => deletedIds.has(item.id))
    const nextCandidate = remaining[Math.min(Math.max(0, firstDeletedIndex), remaining.length - 1)]
    window.setTimeout(() => {
      if (nextCandidate && rowButtonRefs.current[nextCandidate.id]) {
        rowButtonRefs.current[nextCandidate.id]?.focus()
      } else if (emptyCaptureButtonRef.current) {
        emptyCaptureButtonRef.current.focus()
      } else {
        headingRef.current?.focus()
      }
    }, 0)
  }

  async function confirmDelete() {
    if (sourcesToDelete.length === 0) return
    setDeleting(true)
    setDeleteError('')
    const deletedIds = new Set<string>()
    let fetchedDeletedCount = 0

    try {
      for (const target of sourcesToDelete) {
        await deleteSource(latestTokenRef.current, target.id)
        deletedIds.add(target.id)
        if (fetchedItems.some((item) => item.id === target.id)) {
          fetchedDeletedCount += 1
        }
        onSourceDeleted?.(target.id)
      }

      setFetchedItems((current) => current.filter((item) => !deletedIds.has(item.id)))
      if (fetchedDeletedCount > 0) {
        setTotal((current) => Math.max(0, current - fetchedDeletedCount))
      }
      if (activeSelectedSource && deletedIds.has(activeSelectedSource.id)) {
        selectSource(null)
      }
      setSelectedIds((current) => {
        const next = new Set(current)
        for (const id of deletedIds) next.delete(id)
        return next
      })
      if (selectionMode && deletedIds.size === sourcesToDelete.length) {
        setSelectionMode(false)
      }
      setSourcesToDelete([])
      setDeleteNotice(
        deletedIds.size === 1
          ? 'Source deleted.'
          : `${deletedIds.size} sources deleted.`,
      )
      focusAfterDeletion(deletedIds)
    } catch (error) {
      if (deletedIds.size > 0) {
        setFetchedItems((current) => current.filter((item) => !deletedIds.has(item.id)))
        if (fetchedDeletedCount > 0) {
          setTotal((current) => Math.max(0, current - fetchedDeletedCount))
        }
        setSourcesToDelete((current) => current.filter((item) => !deletedIds.has(item.id)))
      }
      setDeleteError(message(error))
    } finally {
      setDeleting(false)
    }
  }

  const singleTarget = sourcesToDelete.length === 1 ? sourcesToDelete[0] : null
  const cascadeSummary = formatCascadeImpact(sourcesToDelete)
  const singleTargetMetadata = singleTarget
    ? [
        singleTarget.subject,
        singleTarget.topic,
        singleTarget.source,
        ...(singleTarget.tags ?? []).map((tag) => `#${tag}`),
      ].filter((value): value is string => Boolean(value))
    : []

  const deleteDialog = (
    <Dialog
      open={sourcesToDelete.length > 0}
      onClose={closeDeleteDialog}
      aria-labelledby="delete-source-dialog-title"
      aria-describedby="delete-source-dialog-description"
    >
      <DialogTitle id="delete-source-dialog-title">
        {sourcesToDelete.length > 1
          ? `Delete ${sourcesToDelete.length} learning sources?`
          : 'Delete learning source?'}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={1.5}>
          <DialogContentText id="delete-source-dialog-description">
            {sourcesToDelete.length > 1
              ? `This action is permanent and cannot be undone. Deleting these ${sourcesToDelete.length} sources will permanently remove them along with their extracted concepts, retrieval items, and any associated review history.`
              : 'This action is permanent and cannot be undone. Deleting this source will permanently remove it along with its extracted concepts, retrieval items, and any associated review history.'}
          </DialogContentText>
          {cascadeSummary && (
            <Typography variant="body2" sx={{ fontWeight: 550 }}>
              {cascadeSummary}
            </Typography>
          )}
          {singleTarget && (
            <Paper variant="outlined" sx={{ p: 1.5, borderRadius: 2, bgcolor: 'surface.subtle' }}>
              {(singleTargetMetadata.length > 0 || formatSourceDate(singleTarget.createdAt)) && (
                <Stack direction="row" spacing={0.75} useFlexGap sx={{ mb: 0.75, flexWrap: 'wrap', alignItems: 'center' }}>
                  {singleTargetMetadata.map((label, index) => (
                    <Chip
                      key={`${index}-${label}`}
                      size="small"
                      variant="outlined"
                      label={label}
                      sx={{ maxWidth: '100%' }}
                    />
                  ))}
                  {formatSourceDate(singleTarget.createdAt) && (
                    <Typography component="time" dateTime={singleTarget.createdAt} variant="body2" color="text.secondary">
                      {formatSourceDate(singleTarget.createdAt)}
                    </Typography>
                  )}
                </Stack>
              )}
              <Typography
                variant="body2"
                sx={{
                  whiteSpace: 'pre-wrap',
                  overflowWrap: 'anywhere',
                  display: '-webkit-box',
                  WebkitLineClamp: 3,
                  WebkitBoxOrient: 'vertical',
                  overflow: 'hidden',
                }}
              >
                {singleTarget.originalText}
              </Typography>
            </Paper>
          )}
          {sourcesToDelete.length > 1 && (
            <Paper variant="outlined" sx={{ p: 1.5, borderRadius: 2, bgcolor: 'surface.subtle' }}>
              <Stack component="ul" spacing={0.75} sx={{ m: 0, pl: 2 }}>
                {sourcesToDelete.slice(0, 5).map((source) => (
                  <Typography component="li" variant="body2" key={source.id} sx={{ overflowWrap: 'anywhere' }}>
                    {getSourceTitle(source)}
                  </Typography>
                ))}
                {sourcesToDelete.length > 5 && (
                  <Typography component="li" variant="body2" color="text.secondary">
                    +{sourcesToDelete.length - 5} more sources
                  </Typography>
                )}
              </Stack>
            </Paper>
          )}
          {deleteError && <Alert severity="error">{deleteError}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={closeDeleteDialog} disabled={deleting} autoFocus sx={{ minHeight: 44 }}>
          Cancel
        </Button>
        <Button
          onClick={() => void confirmDelete()}
          color="error"
          variant="contained"
          disabled={deleting}
          sx={{ minHeight: 44 }}
        >
          {deleting
            ? 'Deleting…'
            : sourcesToDelete.length > 1
              ? `Delete ${sourcesToDelete.length} sources`
              : 'Delete source'}
        </Button>
      </DialogActions>
    </Dialog>
  )

  const showToolbar = !loading && (effectiveTotal > 0 || mergedItems.length > 0 || isFilterActive)
  const selectedTargets = items.filter((item) => selectedIds.has(item.id))

  return (
    <>
      {activeSelectedSource && (
        <SectionPaper>
          <KnowledgeReview
            key={activeSelectedSource.id}
            token={token}
            source={activeSelectedSource}
            onClose={() => selectSource(null)}
            onDelete={() => openDeleteDialog([activeSelectedSource])}
            onKnowledgeChanged={onKnowledgeChanged}
          />
        </SectionPaper>
      )}

      <Box
        component="section"
        aria-labelledby="sources-heading"
        sx={{ display: activeSelectedSource ? 'none' : 'block' }}
      >
        <Stack spacing={2.5}>
          <Box sx={{ display: 'flex', alignItems: 'flex-start', justifyContent: 'space-between', gap: 2, flexWrap: 'wrap' }}>
            <Box>
              <Typography
                id="sources-heading"
                ref={headingRef}
                tabIndex={-1}
                component="h1"
                variant="h4"
                sx={{ '&:focus': { outline: 'none' } }}
              >
                Your sources
              </Typography>
              <Typography variant="body2" color="text.secondary" sx={{ mt: 0.25 }}>
                Browse saved study notes, review extracted concepts, and manage recall items.
              </Typography>
            </Box>
            <Stack direction="row" spacing={1} useFlexGap sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
              {!loading && effectiveTotal > 0 && (
                <Chip
                  size="small"
                  variant="outlined"
                  label={`${effectiveTotal} ${effectiveTotal === 1 ? 'source' : 'sources'}`}
                  sx={{ fontVariantNumeric: 'tabular-nums' }}
                />
              )}
              {!loading && items.length > 0 && (
                <Button
                  size="small"
                  variant={selectionMode ? 'contained' : 'outlined'}
                  color={selectionMode ? 'secondary' : 'inherit'}
                  onClick={() => (selectionMode ? exitSelectionMode() : setSelectionMode(true))}
                  sx={{ minHeight: 44 }}
                >
                  {selectionMode ? 'Done' : 'Select'}
                </Button>
              )}
            </Stack>
          </Box>

          {deepLinkNotice && (
            <Alert severity="warning" onClose={() => setDeepLinkNotice('')}>
              {deepLinkNotice}
            </Alert>
          )}

          {deleteNotice && (
            <Alert severity="success" role="status" onClose={() => setDeleteNotice('')}>
              {deleteNotice}
            </Alert>
          )}

          {showToolbar && (
            <Stack spacing={1.5}>
              <Stack
                direction={{ xs: 'column', sm: 'row' }}
                spacing={1.25}
                useFlexGap
                sx={{ alignItems: { xs: 'stretch', sm: 'center' } }}
              >
                <TextField
                  inputRef={searchInputRef}
                  placeholder="Search notes, topics, or tags…"
                  value={searchInput}
                  onChange={(event) => setSearchInput(event.target.value)}
                  fullWidth
                  slotProps={{
                    htmlInput: { 'aria-label': 'Search sources' },
                    input: {
                      startAdornment: (
                        <InputAdornment position="start" sx={{ color: 'text.secondary' }}>
                          <SearchIcon />
                        </InputAdornment>
                      ),
                      endAdornment: searchInput ? (
                        <InputAdornment position="end">
                          <Button
                            size="small"
                            variant="text"
                            onClick={() => {
                              setSearchInput('')
                              setDebouncedQuery('')
                            }}
                            sx={{ minWidth: 44, minHeight: 44, px: 1 }}
                          >
                            Clear
                          </Button>
                        </InputAdornment>
                      ) : undefined,
                      sx: { minHeight: 44 },
                    },
                  }}
                />
                <ToggleButtonGroup
                  exclusive
                  size="small"
                  value={statusFilter}
                  aria-label="Filter sources by status"
                  onChange={(_event, next: SourceStatusFilter | null) => {
                    if (next) setStatusFilter(next)
                  }}
                  sx={{ flexShrink: 0 }}
                >
                  <ToggleButton value="all" sx={{ px: 1.5, whiteSpace: 'nowrap' }}>
                    All
                  </ToggleButton>
                  <ToggleButton value="needs-review" sx={{ px: 1.5, whiteSpace: 'nowrap' }}>
                    Needs review
                  </ToggleButton>
                  <ToggleButton value="unprocessed" sx={{ px: 1.5, whiteSpace: 'nowrap' }}>
                    Unprocessed
                  </ToggleButton>
                </ToggleButtonGroup>
              </Stack>

              {isFilterActive && (
                <Stack direction="row" spacing={1} useFlexGap sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                  <Typography variant="body2" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                    Showing {items.length} {items.length === 1 ? 'matching source' : 'matching sources'}
                  </Typography>
                  <Button
                    size="small"
                    variant="text"
                    onClick={clearFilters}
                    sx={{ minHeight: 44 }}
                  >
                    Clear filters
                  </Button>
                </Stack>
              )}
            </Stack>
          )}

          {selectionMode && items.length > 0 && (
            <Paper
              variant="outlined"
              sx={{
                px: 2,
                py: 1.25,
                borderRadius: 3,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'space-between',
                gap: 1.5,
                flexWrap: 'wrap',
                bgcolor: 'surface.subtle',
              }}
            >
              <Typography variant="body2" sx={{ fontWeight: 550, fontVariantNumeric: 'tabular-nums' }}>
                {selectedTargets.length} selected
              </Typography>
              <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
                <Button
                  size="small"
                  variant="text"
                  onClick={() => {
                    if (selectedTargets.length === items.length) {
                      setSelectedIds(new Set())
                    } else {
                      setSelectedIds(new Set(items.map((item) => item.id)))
                    }
                  }}
                  sx={{ minHeight: 44 }}
                >
                  {selectedTargets.length === items.length ? 'Clear selection' : 'Select all shown'}
                </Button>
                <Button
                  size="small"
                  variant="contained"
                  color="error"
                  disabled={selectedTargets.length === 0}
                  onClick={() => openDeleteDialog(selectedTargets)}
                  sx={{ minHeight: 44 }}
                >
                  Delete selected
                </Button>
              </Stack>
            </Paper>
          )}

          {initialError && (
            <Alert
              severity="error"
              action={
                <Button
                  color="inherit"
                  size="small"
                  sx={{ minHeight: 44, whiteSpace: 'nowrap' }}
                  onClick={() => void retryLoad()}
                >
                  Retry loading
                </Button>
              }
              sx={{ alignItems: 'center' }}
            >
              {initialError}
            </Alert>
          )}

          {loading && (
            <Paper variant="outlined" sx={{ borderRadius: 4, overflow: 'hidden' }}>
              <Stack spacing={0} role="status" aria-label="Loading sources">
                <Typography
                  variant="body2"
                  color="text.secondary"
                  sx={{ px: { xs: 2, sm: 2.5 }, pt: 2, pb: 1 }}
                >
                  Loading sources…
                </Typography>
                {[0, 1, 2].map((index) => (
                  <Box
                    key={index}
                    sx={{
                      px: { xs: 2, sm: 2.5 },
                      py: 2,
                      borderTop: 1,
                      borderColor: 'divider',
                    }}
                  >
                    <Skeleton variant="text" width="38%" height={24} />
                    <Skeleton variant="text" width="26%" height={18} sx={{ mt: 0.5 }} />
                    <Skeleton variant="text" width="92%" height={20} sx={{ mt: 1 }} />
                    <Skeleton variant="text" width="74%" height={20} />
                  </Box>
                ))}
              </Stack>
            </Paper>
          )}

          {!loading && !initialError && items.length === 0 && !isFilterActive && (
            <SectionPaper>
              <Stack spacing={1.5} sx={{ alignItems: 'flex-start', maxWidth: '56ch' }}>
                <Typography component="h3" variant="h6">
                  No sources yet.
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  Your saved study notes live here so you can re-read original text, review extracted concepts, and manage recall items.
                </Typography>
                {onNavigateToCapture && (
                  <Button
                    ref={emptyCaptureButtonRef}
                    variant="contained"
                    size="small"
                    sx={{ minHeight: 44 }}
                    onClick={onNavigateToCapture}
                  >
                    Capture notes
                  </Button>
                )}
              </Stack>
            </SectionPaper>
          )}

          {!loading && !initialError && items.length === 0 && isFilterActive && (
            <SectionPaper>
              <Stack spacing={1.5} sx={{ alignItems: 'flex-start' }}>
                <Typography component="h3" variant="h6">
                  No matching sources
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  Try a different search term or reset your active filters.
                </Typography>
                <Button variant="outlined" size="small" sx={{ minHeight: 44 }} onClick={clearFilters}>
                  Clear filters
                </Button>
              </Stack>
            </SectionPaper>
          )}

          {!loading && items.length > 0 && (
            <Paper variant="outlined" sx={{ borderRadius: 4, overflow: 'hidden' }}>
              <Stack component="ul" sx={{ listStyle: 'none', m: 0, p: 0 }}>
                {items.map((item) => {
                  const rowTitle = getSourceTitle(item)
                  const hasExplicitHeading = Boolean(item.topic?.trim() || item.subject?.trim())
                  const formattedDate = formatSourceDate(item.createdAt)
                  const tags = item.tags ?? []
                  const visibleTags = tags.slice(0, MAX_VISIBLE_TAGS)
                  const hiddenTagCount = Math.max(0, tags.length - MAX_VISIBLE_TAGS)
                  const isSelected = selectedIds.has(item.id)
                  const secondarySubject = item.topic?.trim() && item.subject?.trim()
                    ? item.subject.trim()
                    : null

                  return (
                    <Box
                      component="li"
                      key={item.id}
                      onClick={() => {
                        if (selectionMode) {
                          toggleRowSelection(item.id)
                        } else {
                          selectSource(item)
                        }
                      }}
                      sx={{
                        p: { xs: 2, sm: 2.5 },
                        borderBottom: 1,
                        borderColor: 'divider',
                        '&:last-of-type': { borderBottom: 0 },
                        display: 'flex',
                        flexDirection: { xs: 'column', sm: 'row' },
                        justifyContent: 'space-between',
                        alignItems: { xs: 'stretch', sm: 'flex-start' },
                        gap: 2,
                        cursor: 'pointer',
                        transition: 'background-color 150ms ease',
                        bgcolor: isSelected
                          ? (theme) => alpha(theme.palette.primary.main, theme.palette.mode === 'dark' ? 0.14 : 0.06)
                          : 'transparent',
                        '&:hover': {
                          bgcolor: isSelected
                            ? (theme) => alpha(theme.palette.primary.main, theme.palette.mode === 'dark' ? 0.18 : 0.09)
                            : 'action.hover',
                        },
                      }}
                    >
                      <Stack direction="row" spacing={1.5} sx={{ minWidth: 0, flex: 1, alignItems: 'flex-start' }}>
                        {selectionMode && (
                          <Checkbox
                            checked={isSelected}
                            onClick={(event) => event.stopPropagation()}
                            onChange={() => toggleRowSelection(item.id)}
                            slotProps={{ input: { 'aria-label': `Select ${rowTitle}` } }}
                            sx={{ p: 1.25, m: -1, flexShrink: 0 }}
                          />
                        )}
                        <Stack spacing={1} sx={{ minWidth: 0, flex: 1 }}>
                          {hasExplicitHeading ? (
                            <Typography
                              component="h3"
                              variant="subtitle1"
                              sx={{ fontWeight: 600, overflowWrap: 'anywhere', lineHeight: 1.35 }}
                            >
                              {rowTitle}
                            </Typography>
                          ) : (
                            <SourceMarkdownPreview
                              markdown={item.originalText}
                              component="h3"
                              variant="body1"
                              fontWeight={500}
                            />
                          )}

                          {(secondarySubject || item.source || formattedDate) && (
                            <Stack
                              direction="row"
                              spacing={1}
                              useFlexGap
                              sx={{ flexWrap: 'wrap', alignItems: 'center' }}
                            >
                              {secondarySubject && (
                                <Button
                                  size="small"
                                  variant="text"
                                  onClick={(event) => {
                                    event.stopPropagation()
                                    applyQueryFilter(secondarySubject)
                                  }}
                                  sx={{
                                    px: 0.75,
                                    mx: -0.75,
                                    minWidth: 0,
                                    minHeight: 44,
                                    fontSize: '0.875rem',
                                    fontWeight: 550,
                                    color: 'primary.main',
                                    textDecoration: 'none',
                                    '&:hover': { textDecoration: 'underline', bgcolor: 'transparent' },
                                  }}
                                >
                                  {secondarySubject}
                                </Button>
                              )}
                              {item.source && (
                                <Typography variant="body2" color="text.secondary" sx={{ overflowWrap: 'anywhere' }}>
                                  From: {item.source}
                                </Typography>
                              )}
                              {formattedDate && (
                                <Typography
                                  component="time"
                                  dateTime={item.createdAt}
                                  variant="body2"
                                  color="text.secondary"
                                >
                                  {formattedDate}
                                </Typography>
                              )}
                            </Stack>
                          )}

                          {hasExplicitHeading && (
                            <SourceMarkdownPreview
                              markdown={item.originalText}
                              component="div"
                              variant="body2"
                              color="text.secondary"
                              maxWidth="72ch"
                            />
                          )}

                          {visibleTags.length > 0 && (
                            <Stack direction="row" spacing={0.75} useFlexGap sx={{ flexWrap: 'wrap', alignItems: 'center' }}>
                              {visibleTags.map((tag, index) => (
                                <Chip
                                  key={`tag-${index}-${tag}`}
                                  size="small"
                                  variant="outlined"
                                  clickable
                                  label={`#${tag}`}
                                  onClick={(event) => {
                                    event.stopPropagation()
                                    applyQueryFilter(tag)
                                  }}
                                  sx={{ maxWidth: '100%' }}
                                />
                              ))}
                              {hiddenTagCount > 0 && (
                                <Typography variant="caption" color="text.secondary">
                                  +{hiddenTagCount} more
                                </Typography>
                              )}
                            </Stack>
                          )}

                          <SourcePipelineStatus item={item} />
                        </Stack>
                      </Stack>

                      {!selectionMode && (
                        <Stack
                          direction="row"
                          spacing={0.75}
                          useFlexGap
                          sx={{
                            flexShrink: 0,
                            alignSelf: { xs: 'flex-start', sm: 'center' },
                            flexWrap: 'wrap',
                            alignItems: 'center',
                          }}
                          onClick={(event) => event.stopPropagation()}
                        >
                          <Button
                            ref={(node) => {
                              rowButtonRefs.current[item.id] = node
                            }}
                            size="small"
                            variant="outlined"
                            aria-label={`Review knowledge: ${rowTitle}`}
                            sx={{ minHeight: 44 }}
                            onClick={() => selectSource(item)}
                          >
                            Review knowledge
                          </Button>
                          <IconButton
                            aria-label={`More actions for ${rowTitle}`}
                            aria-haspopup="menu"
                            aria-expanded={menuSource?.id === item.id}
                            onClick={(event) => {
                              setMenuAnchor(event.currentTarget)
                              setMenuSource(item)
                            }}
                            sx={{ minWidth: 44, minHeight: 44, color: 'text.secondary' }}
                          >
                            <MoreActionsIcon />
                          </IconButton>
                        </Stack>
                      )}
                    </Box>
                  )
                })}
              </Stack>
            </Paper>
          )}

          {loadMoreError && (
            <Alert
              severity="error"
              action={
                <Button
                  color="inherit"
                  size="small"
                  disabled={loadingMore}
                  sx={{ minHeight: 44, whiteSpace: 'nowrap' }}
                  onClick={() => void loadMore()}
                >
                  Retry loading more
                </Button>
              }
              sx={{ alignItems: 'center' }}
            >
              {loadMoreError}
            </Alert>
          )}

          {!loading && !initialError && items.length > 0 && remainingCount > 0 && (
            <Stack
              direction={{ xs: 'column', sm: 'row' }}
              spacing={1.5}
              useFlexGap
              sx={{ alignItems: { xs: 'flex-start', sm: 'center' }, justifyContent: 'space-between' }}
            >
              <Typography variant="body2" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                Showing {items.length} of {effectiveTotal}
              </Typography>
              <Button
                variant="outlined"
                size="small"
                disabled={loadingMore}
                sx={{ minHeight: 44 }}
                onClick={() => void loadMore()}
              >
                {loadingMore ? 'Loading more…' : `Load more (${remainingCount} remaining)`}
              </Button>
            </Stack>
          )}

          <Box
            role="status"
            aria-live="polite"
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
            {paginationAnnouncement}
          </Box>
        </Stack>
      </Box>

      <Menu
        anchorEl={menuAnchor}
        open={Boolean(menuAnchor && menuSource)}
        onClose={closeMenu}
      >
        <MenuItem
          sx={{ minHeight: 44 }}
          onClick={() => {
            const target = menuSource
            closeMenu()
            if (target) selectSource(target)
          }}
        >
          Review knowledge
        </MenuItem>
        <MenuItem
          sx={{ minHeight: 44, color: 'error.main' }}
          onClick={() => {
            const target = menuSource
            closeMenu()
            if (target) openDeleteDialog([target])
          }}
        >
          Delete source
        </MenuItem>
      </Menu>

      {deleteDialog}
    </>
  )
}
