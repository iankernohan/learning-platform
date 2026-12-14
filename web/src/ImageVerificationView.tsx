import { useState } from 'react'
import {
  Alert,
  Box,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  Stack,
  TextField,
  Typography,
} from '@mui/material'
import type { RotationDegrees } from './imagePreprocessor'

export type MergeNotesMode = 'insert' | 'append' | 'replace'

export type VerificationPageStatus = 'verified' | 'warnings' | 'failed' | 'retrying'

export interface VerificationPage {
  id: string
  fileName: string
  previewUrl: string
  rotationDegrees: RotationDegrees
  extractedMarkdown: string
  warnings: string[]
  hasIllegibleText: boolean
  failed: boolean
  retrying: boolean
  error?: string
}

export interface ImageVerificationViewProps {
  pages: VerificationPage[]
  currentIndex: number
  onSelectPage: (index: number) => void
  onChangeMarkdown: (pageId: string, markdown: string) => void
  onRetryHigherAccuracy: (pageId: string) => void
  onRemovePage: (pageId: string) => void
  onMerge: (mode: MergeNotesMode) => void
  onBackToStaging?: () => void
  onCancel: () => void
  hasExistingNotes: boolean
  busy?: boolean
  summaryMessage?: string
  batchError?: string
  consentRequiredError?: boolean
}

const MIN_ZOOM = 1
const MAX_ZOOM = 3
const ZOOM_STEP = 0.5

export function getVerificationPageStatus(page: VerificationPage): VerificationPageStatus {
  if (page.retrying) return 'retrying'
  if (page.failed) return 'failed'
  if (
    page.warnings.length > 0 ||
    page.hasIllegibleText ||
    /\[illegible\]/i.test(page.extractedMarkdown)
  ) {
    return 'warnings'
  }
  return 'verified'
}

function statusChipProps(status: VerificationPageStatus): {
  label: string
  color: 'success' | 'warning' | 'error' | 'info'
} {
  switch (status) {
    case 'retrying':
      return { label: 'Retrying…', color: 'info' }
    case 'failed':
      return { label: 'Failed', color: 'error' }
    case 'warnings':
      return { label: 'Needs review', color: 'warning' }
    case 'verified':
      return { label: 'Verified', color: 'success' }
  }
}

export function ImageVerificationView({
  pages,
  currentIndex,
  onSelectPage,
  onChangeMarkdown,
  onRetryHigherAccuracy,
  onRemovePage,
  onMerge,
  onBackToStaging,
  onCancel,
  hasExistingNotes,
  busy = false,
  summaryMessage,
  batchError,
  consentRequiredError = false,
}: ImageVerificationViewProps) {
  const [zoomDialogOpen, setZoomDialogOpen] = useState(false)
  const [zoomLevel, setZoomLevel] = useState(1)

  if (pages.length === 0) {
    return null
  }

  const safeIndex = Math.max(0, Math.min(currentIndex, pages.length - 1))
  const currentPage = pages[safeIndex]
  const pageStatus = getVerificationPageStatus(currentPage)
  const chipProps = statusChipProps(pageStatus)
  const hasIllegible =
    currentPage.hasIllegibleText || /\[illegible\]/i.test(currentPage.extractedMarkdown)

  const anyRetrying = pages.some((page) => page.retrying)
  const hasMergeableContent = pages.some(
    (page) => !page.failed && page.extractedMarkdown.trim().length > 0,
  )
  const canMerge = hasMergeableContent && !anyRetrying && !busy

  function handleSelectPage(nextIndex: number) {
    setZoomLevel(1)
    onSelectPage(nextIndex)
  }

  function handleZoomIn() {
    setZoomLevel((current) => Math.min(MAX_ZOOM, Number((current + ZOOM_STEP).toFixed(2))))
  }

  function handleZoomOut() {
    setZoomLevel((current) => Math.max(MIN_ZOOM, Number((current - ZOOM_STEP).toFixed(2))))
  }

  function handleZoomReset() {
    setZoomLevel(1)
  }

  return (
    <Box
      role="region"
      aria-label="Verify extracted notes"
      sx={{
        p: { xs: 2, sm: 2.5 },
        border: 1,
        borderColor: 'divider',
        borderRadius: 2,
        bgcolor: 'background.default',
      }}
    >
      <Stack spacing={2}>
        <Stack
          direction="row"
          spacing={1.5}
          sx={{ justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 1 }}
        >
          <Box>
            <Typography component="h3" variant="h6">
              Verify extracted notes
            </Typography>
            <Typography variant="body2" color="text.secondary">
              Review each page against its photo, fix any unclear text, then insert into your notes.
            </Typography>
          </Box>
          <Button
            type="button"
            variant="outlined"
            color="secondary"
            sx={{ minHeight: 44 }}
            onClick={onCancel}
          >
            Cancel
          </Button>
        </Stack>

        {summaryMessage && <Alert severity="success">{summaryMessage}</Alert>}
        {batchError && (
          <Alert severity={consentRequiredError ? 'warning' : 'error'}>
            {batchError}
          </Alert>
        )}

        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: 'center',
            justifyContent: 'space-between',
            flexWrap: 'wrap',
            gap: 1,
            p: 1.25,
            border: 1,
            borderColor: 'divider',
            borderRadius: 2,
            bgcolor: 'background.paper',
          }}
        >
          <Button
            type="button"
            variant="outlined"
            color="secondary"
            size="small"
            disabled={safeIndex === 0 || busy}
            sx={{ minHeight: 44, minWidth: 44 }}
            onClick={() => handleSelectPage(safeIndex - 1)}
          >
            Previous
          </Button>

          <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap', justifyContent: 'center' }}>
            <Typography variant="body2" sx={{ fontWeight: 600 }}>
              Page {safeIndex + 1} of {pages.length}
            </Typography>
            <Chip
              size="small"
              variant="outlined"
              color={chipProps.color}
              label={chipProps.label}
            />
          </Stack>

          <Button
            type="button"
            variant="outlined"
            color="secondary"
            size="small"
            disabled={safeIndex >= pages.length - 1 || busy}
            sx={{ minHeight: 44, minWidth: 44 }}
            onClick={() => handleSelectPage(safeIndex + 1)}
          >
            Next
          </Button>
        </Stack>

        <Box
          sx={{
            display: 'grid',
            gridTemplateColumns: { xs: '1fr', md: 'minmax(260px, 1fr) 1.35fr' },
            gap: 2,
            alignItems: 'start',
          }}
        >
          <Box
            sx={{
              border: 1,
              borderColor: 'divider',
              borderRadius: 2,
              bgcolor: 'background.paper',
              overflow: 'hidden',
            }}
          >
            <Box
              sx={{
                position: 'relative',
                height: { xs: 148, md: 360 },
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                overflow: 'auto',
                bgcolor: 'background.default',
                p: 1,
              }}
            >
              {currentPage.previewUrl ? (
                <Box
                  component="img"
                  src={currentPage.previewUrl}
                  alt={`Page ${safeIndex + 1}: ${currentPage.fileName}`}
                  onClick={() => setZoomDialogOpen(true)}
                  sx={{
                    maxWidth: '100%',
                    maxHeight: '100%',
                    objectFit: 'contain',
                    cursor: 'zoom-in',
                    transform: `rotate(${currentPage.rotationDegrees}deg) scale(${zoomLevel})`,
                    transformOrigin: 'center center',
                    transition: 'transform 150ms ease',
                  }}
                />
              ) : (
                <Typography variant="body2" color="text.secondary">
                  Preview unavailable
                </Typography>
              )}
            </Box>

            <Stack
              direction="row"
              spacing={1}
              sx={{
                p: 1,
                borderTop: 1,
                borderColor: 'divider',
                alignItems: 'center',
                justifyContent: 'space-between',
                flexWrap: 'wrap',
                gap: 0.75,
              }}
            >
              <Typography variant="caption" color="text.secondary" noWrap sx={{ maxWidth: 160 }}>
                {currentPage.fileName}
              </Typography>
              <Stack direction="row" spacing={0.75} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                <Box sx={{ display: { xs: 'none', md: 'flex' }, gap: 0.75, alignItems: 'center' }}>
                  <Button
                    type="button"
                    size="small"
                    variant="outlined"
                    color="secondary"
                    disabled={zoomLevel <= MIN_ZOOM}
                    aria-label="Zoom out"
                    sx={{ minHeight: 44, minWidth: 44 }}
                    onClick={handleZoomOut}
                  >
                    -
                  </Button>
                  <Button
                    type="button"
                    size="small"
                    variant="outlined"
                    color="secondary"
                    disabled={zoomLevel >= MAX_ZOOM}
                    aria-label="Zoom in"
                    sx={{ minHeight: 44, minWidth: 44 }}
                    onClick={handleZoomIn}
                  >
                    +
                  </Button>
                  {zoomLevel !== 1 && (
                    <Button
                      type="button"
                      size="small"
                      variant="text"
                      color="secondary"
                      sx={{ minHeight: 44 }}
                      onClick={handleZoomReset}
                    >
                      Reset
                    </Button>
                  )}
                </Box>
                <Button
                  type="button"
                  size="small"
                  variant="outlined"
                  color="secondary"
                  disabled={!currentPage.previewUrl}
                  sx={{ minHeight: 44 }}
                  onClick={() => setZoomDialogOpen(true)}
                >
                  Expand photo
                </Button>
              </Stack>
            </Stack>
          </Box>

          <Stack spacing={1.5}>
            {currentPage.failed && currentPage.error && (
              <Alert severity="error">{currentPage.error}</Alert>
            )}

            {(hasIllegible || currentPage.warnings.length > 0) && (
              <Stack direction="row" spacing={0.75} sx={{ flexWrap: 'wrap', gap: 0.75 }}>
                {hasIllegible && (
                  <Chip
                    size="small"
                    variant="outlined"
                    color="warning"
                    label="Contains [illegible] text"
                  />
                )}
                {currentPage.warnings.map((warning, index) => (
                  <Chip
                    key={`${currentPage.id}-warning-${index}`}
                    size="small"
                    variant="outlined"
                    color="warning"
                    label={warning}
                  />
                ))}
              </Stack>
            )}

            <TextField
              label={`Page ${safeIndex + 1} extracted Markdown`}
              placeholder="Extracted Markdown will appear here…"
              multiline
              minRows={8}
              maxRows={18}
              fullWidth
              disabled={currentPage.retrying}
              value={currentPage.extractedMarkdown}
              onChange={(event) => onChangeMarkdown(currentPage.id, event.target.value)}
            />

            <Stack
              direction="row"
              spacing={1}
              sx={{ justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 1 }}
            >
              <Button
                type="button"
                variant="outlined"
                color="secondary"
                disabled={currentPage.retrying || busy}
                sx={{ minHeight: 44 }}
                onClick={() => onRetryHigherAccuracy(currentPage.id)}
              >
                {currentPage.retrying ? 'Retrying…' : 'Retry (higher accuracy)'}
              </Button>
              <Button
                type="button"
                variant="outlined"
                color="error"
                disabled={currentPage.retrying || busy}
                sx={{ minHeight: 44 }}
                onClick={() => onRemovePage(currentPage.id)}
              >
                Remove page
              </Button>
            </Stack>
          </Stack>
        </Box>

        <Divider />

        <Stack
          direction="row"
          spacing={1.5}
          sx={{ justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 1 }}
        >
          <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 1 }}>
            {onBackToStaging && (
              <Button
                type="button"
                variant="text"
                color="secondary"
                disabled={busy || anyRetrying}
                sx={{ minHeight: 44 }}
                onClick={onBackToStaging}
              >
                Back to photos
              </Button>
            )}
          </Stack>

          <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', gap: 1 }}>
            {hasExistingNotes ? (
              <>
                <Button
                  type="button"
                  variant="outlined"
                  color="secondary"
                  disabled={!canMerge}
                  sx={{ minHeight: 44 }}
                  onClick={() => onMerge('replace')}
                >
                  Replace
                </Button>
                <Button
                  type="button"
                  variant="contained"
                  disabled={!canMerge}
                  sx={{ minHeight: 44 }}
                  onClick={() => onMerge('append')}
                >
                  Append
                </Button>
              </>
            ) : (
              <Button
                type="button"
                variant="contained"
                disabled={!canMerge}
                sx={{ minHeight: 44 }}
                onClick={() => onMerge('insert')}
              >
                Insert into notes
              </Button>
            )}
          </Stack>
        </Stack>
      </Stack>

      <Dialog
        open={zoomDialogOpen}
        onClose={() => setZoomDialogOpen(false)}
        fullWidth
        maxWidth="md"
        aria-labelledby="expanded-photo-title"
      >
        <DialogTitle id="expanded-photo-title">
          Page {safeIndex + 1}: {currentPage.fileName}
        </DialogTitle>
        <DialogContent dividers>
          <Box
            sx={{
              minHeight: 280,
              maxHeight: '70vh',
              overflow: 'auto',
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'center',
              bgcolor: 'background.default',
              p: 1,
            }}
          >
            {currentPage.previewUrl && (
              <Box
                component="img"
                src={currentPage.previewUrl}
                alt={`Expanded Page ${safeIndex + 1}: ${currentPage.fileName}`}
                sx={{
                  maxWidth: '100%',
                  maxHeight: '65vh',
                  objectFit: 'contain',
                  transform: `rotate(${currentPage.rotationDegrees}deg) scale(${zoomLevel})`,
                  transformOrigin: 'center center',
                  transition: 'transform 150ms ease',
                }}
              />
            )}
          </Box>
        </DialogContent>
        <DialogActions sx={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 1, px: 3, py: 1.5 }}>
          <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
            <Button
              type="button"
              variant="outlined"
              color="secondary"
              disabled={zoomLevel <= MIN_ZOOM}
              sx={{ minHeight: 44, minWidth: 44 }}
              onClick={handleZoomOut}
            >
              Zoom out
            </Button>
            <Typography variant="body2" color="text.secondary">
              {Math.round(zoomLevel * 100)}%
            </Typography>
            <Button
              type="button"
              variant="outlined"
              color="secondary"
              disabled={zoomLevel >= MAX_ZOOM}
              sx={{ minHeight: 44, minWidth: 44 }}
              onClick={handleZoomIn}
            >
              Zoom in
            </Button>
            {zoomLevel !== 1 && (
              <Button
                type="button"
                variant="text"
                color="secondary"
                sx={{ minHeight: 44 }}
                onClick={handleZoomReset}
              >
                Reset
              </Button>
            )}
          </Stack>
          <Button
            type="button"
            variant="contained"
            sx={{ minHeight: 44 }}
            onClick={() => setZoomDialogOpen(false)}
          >
            Done
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  )
}
