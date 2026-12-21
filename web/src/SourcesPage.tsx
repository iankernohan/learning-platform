import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import {
  Alert,
  Box,
  Button,
  ButtonBase,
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
  Tooltip,
  Typography,
} from '@mui/material'
import { alpha } from '@mui/material/styles'
import { KnowledgeReview } from './KnowledgeReview'
import { SectionPaper } from './SectionPaper'
import { SourceMarkdownPreview } from './SourceMarkdownPreview'
import { useSingleKeyShortcutsEnabled } from './keyboardShortcuts'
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

function matchesStatus(item: LearningSource, status: SourceStatusFilter): boolean {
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

function matchesClientFilter(
  item: LearningSource,
  query: string,
  subjectFilter: string | null,
  tagFilter: string | null,
  status: SourceStatusFilter,
): boolean {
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

  if (subjectFilter) {
    const targetSubject = subjectFilter.trim().toLowerCase()
    if ((item.subject?.trim().toLowerCase() ?? '') !== targetSubject) {
      return false
    }
  }

  if (tagFilter) {
    const targetTag = tagFilter.trim().toLowerCase()
    if (!(item.tags ?? []).some((tag) => tag.trim().toLowerCase() === targetTag)) {
      return false
    }
  }

  return matchesStatus(item, status)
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

function SelectListIcon() {
  return (
    <svg
      width="16"
      height="16"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.9"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
    >
      <rect x="3" y="5" width="6" height="6" rx="1.5" />
      <path d="m4.5 8 1.25 1.25L7.75 7" />
      <path d="M13 8h8" />
      <rect x="3" y="13" width="6" height="6" rx="1.5" />
      <path d="M13 16h8" />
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
  initialStatusFilter = 'all',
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
  initialStatusFilter?: SourceStatusFilter
}) {
  const singleKeyShortcutsEnabled = useSingleKeyShortcutsEnabled()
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
  const [deleteProgress, setDeleteProgress] = useState<{ completed: number; total: number } | null>(null)
  const [deleteError, setDeleteError] = useState('')
  const [deleteNotice, setDeleteNotice] = useState('')
  const [paginationAnnouncement, setPaginationAnnouncement] = useState('')
  const [searchInput, setSearchInput] = useState('')
  const [debouncedQuery, setDebouncedQuery] = useState('')
  const [subjectFilter, setSubjectFilter] = useState<string | null>(null)
  const [tagFilter, setTagFilter] = useState<string | null>(null)
  const [statusFilter, setStatusFilter] = useState<SourceStatusFilter>(initialStatusFilter)
  const [statusSnapshot, setStatusSnapshot] = useState<{
    queryKey: string
    items: LearningSource[]
    totalCount: number
    complete: boolean
  } | null>(null)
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

  const serverQuery = debouncedQuery || tagFilter || subjectFilter || undefined
  const queryKey = `${debouncedQuery}\0${subjectFilter ?? ''}\0${tagFilter ?? ''}`
  const activeFilter = useMemo(
    () => (serverQuery || statusFilter !== 'all'
      ? { q: serverQuery, status: statusFilter }
      : undefined),
    [serverQuery, statusFilter],
  )
  const activeFilterKey = `${queryKey}\0${statusFilter}`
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
      if (statusFilter === 'all') {
        setStatusSnapshot({
          queryKey,
          items: page.items,
          totalCount: page.totalCount,
          complete: page.items.length >= page.totalCount,
        })
      }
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
  }, [activeFilter, activeFilterKey, queryKey, statusFilter])

  useEffect(() => {
    const requestId = ++requestIdRef.current
    listSources(latestTokenRef.current, 0, activeFilter)
      .then((page) => {
        if (requestIdRef.current !== requestId) return
        setFetchedItems(page.items)
        setTotal(page.totalCount)
        if (statusFilter === 'all') {
          setStatusSnapshot({
            queryKey,
            items: page.items,
            totalCount: page.totalCount,
            complete: page.items.length >= page.totalCount,
          })
        }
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
  }, [activeFilter, activeFilterKey, queryKey, statusFilter])

  const isMetadataFilterActive = subjectFilter !== null || tagFilter !== null
  const isFilterActive = searchInput.trim().length > 0 || isMetadataFilterActive || statusFilter !== 'all'

  const mergedItems = useMemo(
    () => mergeSources(recentlyCaptured, fetchedItems),
    [recentlyCaptured, fetchedItems],
  )

  const items = useMemo(
    () => (isFilterActive
      ? mergedItems.filter((item) => matchesClientFilter(item, searchInput, subjectFilter, tagFilter, statusFilter))
      : mergedItems),
    [isFilterActive, mergedItems, searchInput, subjectFilter, tagFilter, statusFilter],
  )

  const effectiveTotal = isMetadataFilterActive
    ? items.length + Math.max(0, total - fetchedItems.length)
    : isFilterActive
      ? Math.max(total, items.length)
      : Math.max(total, mergedItems.length)
  const remainingCount = Math.max(0, total - fetchedItems.length)

  const statusCounts = useMemo(() => {
    const hasSnapshotForQuery = statusSnapshot?.queryKey === queryKey
    if (hasSnapshotForQuery) {
      const baseItems = mergeSources(recentlyCaptured, statusSnapshot.items).filter((item) =>
        matchesClientFilter(item, searchInput, subjectFilter, tagFilter, 'all'),
      )
      const allCount = isMetadataFilterActive
        ? baseItems.length + Math.max(0, statusSnapshot.totalCount - statusSnapshot.items.length)
        : Math.max(statusSnapshot.totalCount, baseItems.length)
      return {
        all: allCount,
        needsReview: baseItems.filter((item) => matchesStatus(item, 'needs-review')).length,
        unprocessed: baseItems.filter((item) => matchesStatus(item, 'unprocessed')).length,
        complete: statusSnapshot.complete,
      }
    }
    if (statusFilter === 'all') {
      const baseItems = mergedItems.filter((item) =>
        matchesClientFilter(item, searchInput, subjectFilter, tagFilter, 'all'),
      )
      return {
        all: effectiveTotal,
        needsReview: baseItems.filter((item) => matchesStatus(item, 'needs-review')).length,
        unprocessed: baseItems.filter((item) => matchesStatus(item, 'unprocessed')).length,
        complete: fetchedItems.length >= total,
      }
    }
    return {
      all: null,
      needsReview: statusFilter === 'needs-review' ? items.length : null,
      unprocessed: statusFilter === 'unprocessed' ? items.length : null,
      complete: fetchedItems.length >= total,
    }
  }, [
    effectiveTotal,
    fetchedItems.length,
    isMetadataFilterActive,
    items.length,
    mergedItems,
    queryKey,
    recentlyCaptured,
    searchInput,
    statusFilter,
    statusSnapshot,
    subjectFilter,
    tagFilter,
    total,
  ])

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
      if (
        singleKeyShortcutsEnabled &&
        event.key === '/' &&
        !activeSelectedSource &&
        !event.ctrlKey &&
        !event.metaKey &&
        !event.altKey
      ) {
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
  }, [activeSelectedSource, menuAnchor, selectSource, singleKeyShortcutsEnabled, sourcesToDelete.length])

  async function loadMore() {
    setLoadingMore(true)
    setLoadMoreError('')
    try {
      const page = await listSources(latestTokenRef.current, fetchedItems.length, activeFilter)
      let addedCount = 0
      const mergedPageItems = [...fetchedItems]
      for (const item of page.items) {
        if (!mergedPageItems.some((existing) => existing.id === item.id)) {
          mergedPageItems.push(item)
          addedCount += 1
        }
      }
      setFetchedItems(mergedPageItems)
      setTotal(page.totalCount)
      if (statusFilter === 'all') {
        setStatusSnapshot({
          queryKey,
          items: mergedPageItems,
          totalCount: page.totalCount,
          complete: mergedPageItems.length >= page.totalCount,
        })
      }
      if (addedCount > 0) {
        setPaginationAnnouncement(`Loaded ${addedCount} more ${addedCount === 1 ? 'source' : 'sources'}.`)
      }
    } catch (error) {
      setLoadMoreError(message(error))
    } finally {
      setLoadingMore(false)
    }
  }

  function applySubjectFilter(subject: string) {
    const trimmed = subject.trim()
    setSubjectFilter((current) =>
      current?.trim().toLowerCase() === trimmed.toLowerCase() ? null : trimmed,
    )
  }

  function applyTagFilter(tag: string) {
    const trimmed = tag.trim()
    setTagFilter((current) =>
      current?.trim().toLowerCase() === trimmed.toLowerCase() ? null : trimmed,
    )
  }

  function clearFilters() {
    setSearchInput('')
    setDebouncedQuery('')
    setSubjectFilter(null)
    setTagFilter(null)
    setStatusFilter('all')
  }

  function closeMenu() {
    setMenuAnchor(null)
    setMenuSource(null)
  }

  function openDeleteDialog(targets: LearningSource[]) {
    setDeleteError('')
    setDeleteProgress(null)
    setSourcesToDelete(targets)
  }

  function closeDeleteDialog() {
    if (deleting) return
    setSourcesToDelete([])
    setDeleteProgress(null)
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
    const batch = sourcesToDelete
    const batchTotal = batch.length
    setDeleting(true)
    setDeleteError('')
    if (batchTotal > 1) {
      setDeleteProgress({ completed: 0, total: batchTotal })
    }
    const deletedIds = new Set<string>()
    let fetchedDeletedCount = 0

    try {
      for (let index = 0; index < batchTotal; index += 1) {
        const target = batch[index]
        if (batchTotal > 1) {
          setDeleteProgress({ completed: index, total: batchTotal })
        }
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
      setStatusSnapshot((current) => {
        if (!current) return current
        const nextItems = current.items.filter((item) => !deletedIds.has(item.id))
        const removed = current.items.length - nextItems.length
        return {
          ...current,
          items: nextItems,
          totalCount: Math.max(0, current.totalCount - removed),
        }
      })
      if (activeSelectedSource && deletedIds.has(activeSelectedSource.id)) {
        selectSource(null)
      }
      setSelectedIds((current) => {
        const next = new Set(current)
        for (const id of deletedIds) next.delete(id)
        return next
      })
      if (selectionMode && deletedIds.size === batchTotal) {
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
        setStatusSnapshot((current) => {
          if (!current) return current
          const nextItems = current.items.filter((item) => !deletedIds.has(item.id))
          const removed = current.items.length - nextItems.length
          return {
            ...current,
            items: nextItems,
            totalCount: Math.max(0, current.totalCount - removed),
          }
        })
        setSelectedIds((current) => {
          const next = new Set(current)
          for (const id of deletedIds) next.delete(id)
          return next
        })
        setSourcesToDelete((current) => current.filter((item) => !deletedIds.has(item.id)))
        const remainingBatchCount = batchTotal - deletedIds.size
        setDeleteError(
          `Deleted ${deletedIds.size} of ${batchTotal} ${batchTotal === 1 ? 'source' : 'sources'}. ${remainingBatchCount} ${remainingBatchCount === 1 ? 'source remains' : 'sources remain'}. ${message(error)}`,
        )
      } else {
        setDeleteError(message(error))
      }
    } finally {
      setDeleting(false)
      setDeleteProgress(null)
    }
  }

  const singleTarget = sourcesToDelete.length === 1 ? sourcesToDelete[0] : null
  const cascadeSummary = formatCascadeImpact(sourcesToDelete)
  const deleteProgressLabel = deleting && deleteProgress && deleteProgress.total > 1
    ? `Deleting ${Math.min(deleteProgress.completed + 1, deleteProgress.total)} of ${deleteProgress.total}…`
    : null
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
          {deleteProgressLabel && (
            <Alert severity="info" role="status" sx={{ fontVariantNumeric: 'tabular-nums' }}>
              {deleteProgressLabel}
            </Alert>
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
          sx={{ minHeight: 44, fontVariantNumeric: 'tabular-nums' }}
        >
          {deleteProgressLabel
            ? deleteProgressLabel
            : deleting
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
        sx={{ display: activeSelectedSource ? 'none' : 'block', minWidth: 0, width: '100%' }}
      >
        <Stack spacing={2.5}>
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
            <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
              Browse saved study notes, review extracted concepts, and manage recall items.
            </Typography>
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

          {showToolbar && (() => {
            const allLabel = statusCounts.all !== null ? `All (${statusCounts.all})` : 'All'
            const needsReviewLabel =
              statusCounts.needsReview !== null && (statusCounts.complete || statusCounts.needsReview > 0)
                ? `Needs review (${statusCounts.needsReview}${statusCounts.complete ? '' : '+'})`
                : 'Needs review'
            const unprocessedLabel =
              statusCounts.unprocessed !== null && (statusCounts.complete || statusCounts.unprocessed > 0)
                ? `Unprocessed (${statusCounts.unprocessed}${statusCounts.complete ? '' : '+'})`
                : 'Unprocessed'
            const toggleButtonSx = {
              px: 1.5,
              minHeight: 44,
              whiteSpace: 'nowrap',
              fontVariantNumeric: 'tabular-nums',
              flex: { xs: '1 1 auto', sm: '0 0 auto' },
            } as const

            return (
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
                        ) : singleKeyShortcutsEnabled ? (
                          <InputAdornment position="end" sx={{ display: { xs: 'none', sm: 'flex' } }}>
                            <Chip
                              aria-hidden="true"
                              size="small"
                              variant="outlined"
                              label="/"
                              sx={{
                                height: 22,
                                fontSize: '0.72rem',
                                fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace',
                                color: 'text.secondary',
                                pointerEvents: 'none',
                              }}
                            />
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
                    sx={{
                      flexShrink: { xs: 1, md: 0 },
                      flexWrap: 'wrap',
                      maxWidth: '100%',
                      minWidth: 0,
                      gap: 0.75,
                      '& .MuiToggleButtonGroup-grouped, & .MuiToggleButtonGroup-middleButton, & .MuiToggleButtonGroup-lastButton': {
                        border: 1,
                        borderColor: 'interactiveBorder.main',
                        borderRadius: '8px !important',
                        ml: 0,
                        '&.Mui-selected': {
                          borderColor: 'primary.main',
                        },
                      },
                    }}
                  >
                    <ToggleButton value="all" sx={toggleButtonSx}>
                      {allLabel}
                    </ToggleButton>
                    <ToggleButton value="needs-review" sx={toggleButtonSx}>
                      {needsReviewLabel}
                    </ToggleButton>
                    <ToggleButton value="unprocessed" sx={toggleButtonSx}>
                      {unprocessedLabel}
                    </ToggleButton>
                  </ToggleButtonGroup>
                </Stack>

                {isFilterActive && (
                  <Stack direction="row" spacing={1} useFlexGap sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                    <Typography variant="body2" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                      {isMetadataFilterActive && remainingCount > 0
                        ? `Showing ${items.length} loaded ${items.length === 1 ? 'match' : 'matches'} (${remainingCount} more to check)`
                        : remainingCount > 0
                          ? `Showing ${items.length} of ${effectiveTotal}`
                          : `Showing ${items.length} ${items.length === 1 ? 'matching source' : 'matching sources'}`}
                    </Typography>
                    {subjectFilter && (
                      <Chip
                        size="small"
                        color="primary"
                        variant="outlined"
                        label={`Subject: ${subjectFilter}`}
                        onDelete={() => setSubjectFilter(null)}
                        aria-label={`Remove subject filter: ${subjectFilter}`}
                        sx={{
                          height: 'auto',
                          minHeight: { xs: 44, sm: 32 },
                          maxWidth: '100%',
                          '& .MuiChip-deleteIcon': { fontSize: 20 },
                        }}
                      />
                    )}
                    {tagFilter && (
                      <Chip
                        size="small"
                        color="primary"
                        variant="outlined"
                        label={`Tag: #${tagFilter}`}
                        onDelete={() => setTagFilter(null)}
                        aria-label={`Remove tag filter: #${tagFilter}`}
                        sx={{
                          height: 'auto',
                          minHeight: { xs: 44, sm: 32 },
                          maxWidth: '100%',
                          '& .MuiChip-deleteIcon': { fontSize: 20 },
                        }}
                      />
                    )}
                    <Button
                      size="small"
                      variant="text"
                      onClick={clearFilters}
                      sx={{ minHeight: 44, px: 1 }}
                    >
                      Clear filters
                    </Button>
                  </Stack>
                )}
              </Stack>
            )
          })()}

          {!loading && items.length > 0 && !selectionMode && (
            <Box
              sx={{
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'space-between',
                gap: 1.5,
                mt: -1,
                mb: -1.5,
              }}
            >
              <Typography variant="body2" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                {effectiveTotal > 0 && (!isMetadataFilterActive || remainingCount === 0)
                  ? `${effectiveTotal} ${effectiveTotal === 1 ? 'source' : 'sources'}`
                  : ''}
              </Typography>
              <Button
                size="small"
                variant="text"
                color="primary"
                startIcon={<SelectListIcon />}
                onClick={() => setSelectionMode(true)}
                sx={{ minHeight: 44, px: 1, mr: -1, flexShrink: 0 }}
              >
                Select
              </Button>
            </Box>
          )}

          {selectionMode && items.length > 0 && (
            <Paper
              variant="outlined"
              sx={{
                px: 2,
                py: 1,
                borderRadius: 3,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'space-between',
                gap: 1.25,
                flexWrap: 'wrap',
                bgcolor: 'surface.subtle',
              }}
            >
              <Typography variant="body2" sx={{ fontWeight: 600, fontVariantNumeric: 'tabular-nums' }}>
                {selectedTargets.length} selected
              </Typography>
              <Stack direction="row" spacing={1} useFlexGap sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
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
                  sx={{ minHeight: 44, px: 1 }}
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
                <Button
                  size="small"
                  variant="outlined"
                  color="secondary"
                  onClick={exitSelectionMode}
                  sx={{ minHeight: 44, bgcolor: 'background.paper' }}
                >
                  Done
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
                  {remainingCount > 0 ? 'No matching sources in loaded pages yet' : 'No matching sources'}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {remainingCount > 0
                    ? 'More sources match your search query on later pages. Load more to continue filtering, or reset your active filters.'
                    : 'Try a different search term or reset your active filters.'}
                </Typography>
                <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
                  {remainingCount > 0 && (
                    <Button
                      variant="contained"
                      size="small"
                      disabled={loadingMore}
                      sx={{ minHeight: 44 }}
                      onClick={() => void loadMore()}
                    >
                      {loadingMore ? 'Loading more…' : `Load more (${remainingCount} remaining)`}
                    </Button>
                  )}
                  <Button variant="outlined" size="small" sx={{ minHeight: 44 }} onClick={clearFilters}>
                    Clear filters
                  </Button>
                </Stack>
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
                  const isSubjectActive = secondarySubject !== null &&
                    subjectFilter?.trim().toLowerCase() === secondarySubject.toLowerCase()
                  const rowHeadingButtonSx = {
                    position: 'static',
                    display: 'block',
                    width: '100%',
                    textAlign: 'left',
                    font: 'inherit',
                    color: 'inherit',
                    borderRadius: 1,
                    '&::after': {
                      content: '""',
                      position: 'absolute',
                      inset: 0,
                    },
                    '&:focus-visible': {
                      outline: '2px solid',
                      outlineColor: 'primary.main',
                      outlineOffset: 2,
                    },
                  } as const

                  return (
                    <Box
                      component="li"
                      key={item.id}
                      sx={{
                        position: 'relative',
                        p: { xs: 2, sm: 2.5 },
                        borderBottom: 1,
                        borderColor: 'divider',
                        '&:last-of-type': { borderBottom: 0 },
                        display: 'flex',
                        flexDirection: { xs: 'column', sm: 'row' },
                        justifyContent: 'space-between',
                        alignItems: { xs: 'stretch', sm: 'flex-start' },
                        gap: 2,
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
                            onChange={() => toggleRowSelection(item.id)}
                            slotProps={{ input: { 'aria-label': `Select ${rowTitle}` } }}
                            sx={{ p: 1.25, m: -1, flexShrink: 0, position: 'relative', zIndex: 1 }}
                          />
                        )}
                        <Stack spacing={1} sx={{ minWidth: 0, flex: 1 }}>
                          {hasExplicitHeading ? (
                            <Typography
                              component="h3"
                              variant="subtitle1"
                              sx={{ fontWeight: 600, overflowWrap: 'anywhere', lineHeight: 1.35 }}
                            >
                              <ButtonBase
                                onClick={() => {
                                  if (selectionMode) {
                                    toggleRowSelection(item.id)
                                  } else {
                                    selectSource(item)
                                  }
                                }}
                                sx={rowHeadingButtonSx}
                              >
                                {rowTitle}
                              </ButtonBase>
                            </Typography>
                          ) : (
                            <Box component="h3" sx={{ m: 0 }}>
                              <ButtonBase
                                onClick={() => {
                                  if (selectionMode) {
                                    toggleRowSelection(item.id)
                                  } else {
                                    selectSource(item)
                                  }
                                }}
                                sx={rowHeadingButtonSx}
                              >
                                <SourceMarkdownPreview
                                  markdown={item.originalText}
                                  component="span"
                                  variant="body1"
                                  fontWeight={500}
                                />
                              </ButtonBase>
                            </Box>
                          )}

                          {(secondarySubject || item.source || formattedDate) && (
                            <Stack
                              direction="row"
                              spacing={1}
                              useFlexGap
                              sx={{ flexWrap: 'wrap', alignItems: 'center' }}
                            >
                              {secondarySubject && (
                                <Tooltip title={`Filter by subject: ${secondarySubject}`}>
                                  <Button
                                    size="small"
                                    variant={isSubjectActive ? 'outlined' : 'text'}
                                    aria-label={`Filter by subject: ${secondarySubject}`}
                                    aria-pressed={isSubjectActive}
                                    onClick={() => applySubjectFilter(secondarySubject)}
                                    sx={{
                                      position: 'relative',
                                      zIndex: 1,
                                      px: 0.75,
                                      ml: isSubjectActive ? 0 : -0.75,
                                      mr: 0,
                                      minWidth: 0,
                                      minHeight: 44,
                                      fontSize: '0.875rem',
                                      fontWeight: 550,
                                      color: 'primary.main',
                                      textDecoration: 'none',
                                      '&:hover': { textDecoration: 'underline', bgcolor: isSubjectActive ? undefined : 'transparent' },
                                    }}
                                  >
                                    {secondarySubject}
                                  </Button>
                                </Tooltip>
                              )}
                              {item.source && (
                                <Typography variant="body2" color="text.secondary" sx={{ overflowWrap: 'anywhere' }}>
                                  Reference: {item.source}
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
                              {visibleTags.map((tag, index) => {
                                const isTagActive = tagFilter?.trim().toLowerCase() === tag.trim().toLowerCase()
                                return (
                                  <Tooltip key={`tag-${index}-${tag}`} title={`Filter by tag: #${tag}`}>
                                    <Chip
                                      size="small"
                                      variant="outlined"
                                      color={isTagActive ? 'primary' : 'default'}
                                      clickable
                                      aria-label={`Filter by tag: #${tag}`}
                                      aria-pressed={isTagActive}
                                      label={`#${tag}`}
                                      onClick={() => applyTagFilter(tag)}
                                      sx={{
                                        position: 'relative',
                                        zIndex: 1,
                                        height: 'auto',
                                        minHeight: { xs: 44, sm: 32 },
                                        maxWidth: '100%',
                                      }}
                                    />
                                  </Tooltip>
                                )
                              })}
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
                            position: 'relative',
                            zIndex: 1,
                            flexShrink: 0,
                            alignSelf: { xs: 'flex-start', sm: 'center' },
                            flexWrap: 'wrap',
                            alignItems: 'center',
                          }}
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
              sx={{
                alignItems: { xs: 'flex-start', sm: 'center' },
                justifyContent: isFilterActive ? 'flex-end' : 'space-between',
              }}
            >
              {!isFilterActive && (
                <Typography variant="body2" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                  Showing {items.length} of {effectiveTotal}
                </Typography>
              )}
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
              width: '1px',
              height: '1px',
              p: 0,
              m: '-1px',
              overflow: 'hidden',
              clip: 'rect(0, 0, 0, 0)',
              clipPath: 'inset(50%)',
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
