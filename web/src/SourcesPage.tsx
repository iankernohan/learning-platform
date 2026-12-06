import { useEffect, useState } from 'react'
import {
  Alert,
  Box,
  Button,
  Chip,
  Divider,
  Paper,
  Stack,
  Typography,
} from '@mui/material'
import { KnowledgeReview } from './KnowledgeReview'
import { listSources } from './sources'
import type { LearningSource } from './sources'

function message(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.'
}

function formatDate(value: string) {
  const parsed = new Date(value)
  if (Number.isNaN(parsed.getTime())) return ''
  return parsed.toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' })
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

export function SourcesPage({
  token,
  recentlyCaptured = [],
  initialSelectedSource = null,
  onClearInitialSelectedSource,
  onNavigateToCapture,
}: {
  token: string
  recentlyCaptured?: LearningSource[]
  initialSelectedSource?: LearningSource | null
  onClearInitialSelectedSource?: () => void
  onNavigateToCapture?: () => void
}) {
  const [fetchedItems, setFetchedItems] = useState<LearningSource[]>([])
  const [total, setTotal] = useState(0)
  const [loadedToken, setLoadedToken] = useState<string | null>(null)
  const [loadingMore, setLoadingMore] = useState(false)
  const [listError, setListError] = useState('')
  const [userSelectedSource, setUserSelectedSource] = useState<LearningSource | null>(null)

  const loading = loadedToken !== token
  const selectedSource = userSelectedSource ?? initialSelectedSource

  useEffect(() => {
    let active = true
    listSources(token, 0)
      .then((page) => {
        if (active) {
          setFetchedItems(page.items)
          setTotal(page.totalCount)
          setListError('')
          setLoadedToken(token)
        }
      })
      .catch((error: unknown) => {
        if (active) {
          setListError(message(error))
          setLoadedToken(token)
        }
      })
    return () => {
      active = false
    }
  }, [token])

  const items = mergeSources(recentlyCaptured, fetchedItems)
  const effectiveTotal = Math.max(total, items.length)

  async function loadMore() {
    setLoadingMore(true)
    setListError('')
    try {
      const page = await listSources(token, fetchedItems.length)
      setFetchedItems((current) => [
        ...current,
        ...page.items.filter((item) => !current.some((existing) => existing.id === item.id)),
      ])
      setTotal(page.totalCount)
    } catch (error) {
      setListError(message(error))
    } finally {
      setLoadingMore(false)
    }
  }

  async function retryLoad() {
    setLoadedToken(null)
    setListError('')
    try {
      const page = await listSources(token, 0)
      setFetchedItems(page.items)
      setTotal(page.totalCount)
    } catch (error) {
      setListError(message(error))
    } finally {
      setLoadedToken(token)
    }
  }

  if (selectedSource) {
    return (
      <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
        <KnowledgeReview
          key={selectedSource.id}
          token={token}
          source={selectedSource}
          onClose={() => {
            setUserSelectedSource(null)
            onClearInitialSelectedSource?.()
          }}
        />
      </Paper>
    )
  }

  return (
    <Stack spacing={2.5}>
      <Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 2, flexWrap: 'wrap' }}>
        <Box>
          <Typography component="h2" variant="h5">Your sources</Typography>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 0.25 }}>
            Browse saved learning material and inspect extracted knowledge.
          </Typography>
        </Box>
        {!loading && effectiveTotal > 0 && (
          <Chip size="small" variant="outlined" label={`${effectiveTotal} ${effectiveTotal === 1 ? 'source' : 'sources'}`} />
        )}
      </Box>

      {listError && <Alert severity="error">{listError}</Alert>}
      {loading && <Typography color="text.secondary">Loading sources…</Typography>}

      {!loading && !listError && items.length === 0 && (
        <Paper variant="outlined" sx={{ p: { xs: 2.5, sm: 3.5 }, borderRadius: 3 }}>
          <Stack spacing={1.5} sx={{ alignItems: 'flex-start' }}>
            <Typography color="text.secondary">No sources yet.</Typography>
            {onNavigateToCapture && (
              <Button variant="outlined" size="small" sx={{ minHeight: 44 }} onClick={onNavigateToCapture}>
                Capture notes
              </Button>
            )}
          </Stack>
        </Paper>
      )}

      {items.length > 0 && (
        <Paper variant="outlined" sx={{ borderRadius: 3, overflow: 'hidden' }}>
          <Stack component="ul" divider={<Divider />} sx={{ listStyle: 'none', m: 0, p: 0 }}>
            {items.map((item) => {
              const metadataChips = [
                item.subject ? { key: 'subject', label: item.subject } : null,
                item.topic ? { key: 'topic', label: item.topic } : null,
                item.source ? { key: 'source', label: item.source } : null,
                ...(item.tags ?? []).map((tag, index) => ({ key: `tag-${index}-${tag}`, label: `#${tag}` })),
              ].filter((chip): chip is { key: string; label: string } => chip !== null)
              const formattedDate = formatDate(item.createdAt)

              return (
                <Box
                  component="li"
                  key={item.id}
                  sx={{
                    p: { xs: 2, sm: 2.5 },
                    display: 'flex',
                    flexDirection: { xs: 'column', sm: 'row' },
                    justifyContent: 'space-between',
                    alignItems: { xs: 'stretch', sm: 'flex-start' },
                    gap: 2,
                  }}
                >
                  <Box sx={{ minWidth: 0, flex: 1 }}>
                    {(metadataChips.length > 0 || formattedDate) && (
                      <Stack
                        direction="row"
                        spacing={0.75}
                        sx={{ mb: 1, flexWrap: 'wrap', gap: 0.75, alignItems: 'center' }}
                      >
                        {metadataChips.map((chip) => (
                          <Chip
                            key={chip.key}
                            size="small"
                            variant="outlined"
                            label={chip.label}
                            sx={{ maxWidth: '100%' }}
                          />
                        ))}
                        {formattedDate && (
                          <Typography variant="caption" color="text.secondary">
                            {formattedDate}
                          </Typography>
                        )}
                      </Stack>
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
                    sx={{
                      flexShrink: 0,
                      minHeight: 44,
                      alignSelf: { xs: 'flex-start', sm: 'center' },
                    }}
                    onClick={() => setUserSelectedSource(item)}
                  >
                    Review knowledge
                  </Button>
                </Box>
              )
            })}
          </Stack>
        </Paper>
      )}

      {!loading && (listError || fetchedItems.length < total) && (
        <Box>
          <Button
            variant="outlined"
            size="small"
            disabled={loadingMore}
            sx={{ minHeight: 44 }}
            onClick={() => void (listError ? retryLoad() : loadMore())}
          >
            {listError ? 'Retry loading' : loadingMore ? 'Loading more…' : 'Load more'}
          </Button>
        </Box>
      )}
    </Stack>
  )
}
