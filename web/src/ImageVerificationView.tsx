import { useState } from 'react'
import type { KeyboardEvent } from 'react'
import {
  Alert,
  Box,
  Button,
  ButtonBase,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material'
import type { RotationDegrees } from './imagePreprocessor'
import { SourceMarkdownPreview } from './SourceMarkdownPreview'

export type MergeNotesMode = 'insert' | 'append' | 'replace'

export type VerificationPageStatus = 'reviewed' | 'unreviewed' | 'warnings' | 'failed' | 'retrying'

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
  reviewed?: boolean
  error?: string
}

export interface ImageVerificationViewProps {
  pages: VerificationPage[]
  currentIndex: number
  onSelectPage: (index: number) => void
  onChangeMarkdown: (pageId: string, markdown: string) => void
  onToggleReviewed?: (pageId: string) => void
  onRetryHigherAccuracy: (pageId: string) => void
  onRemovePage: (pageId: string) => void
  onMerge: (mode: MergeNotesMode) => void
  onBackToStaging?: () => void
  onCancel: () => void
  onGrantConsent?: () => void
  hasExistingNotes: boolean
  busy?: boolean
  inDialog?: boolean
  summaryMessage?: string
  batchError?: string
  consentRequiredError?: boolean
  discardConfirmation?: {
    message: string
    onConfirm: () => void
    onCancel: () => void
  }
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
  if (page.reviewed) return 'reviewed'
  return 'unreviewed'
}

function statusChipProps(status: VerificationPageStatus): {
  label: string
  color: 'success' | 'warning' | 'error' | 'info' | 'default'
} {
  switch (status) {
    case 'retrying':
      return { label: 'Retrying…', color: 'info' }
    case 'failed':
      return { label: 'Failed', color: 'error' }
    case 'warnings':
      return { label: 'Needs review', color: 'warning' }
    case 'reviewed':
      return { label: 'Reviewed', color: 'success' }
    case 'unreviewed':
      return { label: 'Unreviewed', color: 'default' }
  }
}

function StatusGlyph({ status }: { status: VerificationPageStatus }) {
  switch (status) {
    case 'reviewed':
      return (
        <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="M20 6 9 17l-5-5" />
        </svg>
      )
    case 'warnings':
      return (
        <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="m21.73 18-8-14a2 2 0 0 0-3.48 0l-8 14A2 2 0 0 0 4 21h16a2 2 0 0 0 1.73-3Z" />
          <path d="M12 9v4" />
          <path d="M12 17h.01" />
        </svg>
      )
    case 'failed':
      return (
        <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <circle cx="12" cy="12" r="10" />
          <path d="m15 9-6 6" />
          <path d="m9 9 6 6" />
        </svg>
      )
    case 'retrying':
      return (
        <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="M21 12a9 9 0 1 1-2.64-6.36" />
          <path d="M21 3v6h-6" />
        </svg>
      )
    case 'unreviewed':
      return (
        <svg width="10" height="10" viewBox="0 0 10 10" fill="currentColor" aria-hidden="true">
          <circle cx="5" cy="5" r="3" />
        </svg>
      )
  }
}

export function ImageVerificationView({
  pages,
  currentIndex,
  onSelectPage,
  onChangeMarkdown,
  onToggleReviewed,
  onRetryHigherAccuracy,
  onRemovePage,
  onMerge,
  onBackToStaging,
  onCancel,
  onGrantConsent,
  hasExistingNotes,
  busy = false,
  inDialog = false,
  summaryMessage,
  batchError,
  consentRequiredError = false,
  discardConfirmation,
}: ImageVerificationViewProps) {
  const [zoomDialogOpen, setZoomDialogOpen] = useState(false)
  const [zoomLevel, setZoomLevel] = useState(1)
  const [editorMode, setEditorMode] = useState<'write' | 'preview'>('write')
  const [confirmingReplace, setConfirmingReplace] = useState(false)

  if (pages.length === 0) {
    return null
  }

  const safeIndex = Math.max(0, Math.min(currentIndex, pages.length - 1))
  const currentPage = pages[safeIndex]
  const pageStatus = getVerificationPageStatus(currentPage)
  const chipProps = statusChipProps(pageStatus)
  const hasIllegible =
    currentPage.hasIllegibleText || /\[illegible\]/i.test(currentPage.extractedMarkdown)

  const pageStatuses = pages.map((page) => getVerificationPageStatus(page))
  const attentionCount = pageStatuses.filter(
    (status) => status === 'warnings' || status === 'failed',
  ).length

  const anyRetrying = pages.some((page) => page.retrying)
  const hasMergeableContent = pages.some(
    (page) => page.extractedMarkdown.trim().length > 0,
  )
  const canMerge = hasMergeableContent && !anyRetrying && !busy

  function handleSelectPage(nextIndex: number) {
    setZoomLevel(1)
    setConfirmingReplace(false)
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

  function handleKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (zoomDialogOpen) return
    if (event.altKey && event.key === 'ArrowLeft' && safeIndex > 0 && !busy) {
      event.preventDefault()
      handleSelectPage(safeIndex - 1)
    } else if (event.altKey && event.key === 'ArrowRight' && safeIndex < pages.length - 1 && !busy) {
      event.preventDefault()
      handleSelectPage(safeIndex + 1)
    }
  }

  const isRotatedQuarter = currentPage.rotationDegrees === 90 || currentPage.rotationDegrees === 270
  const imageZoomWidth = zoomLevel === 1 ? 'auto' : `${Math.round(zoomLevel * 100)}%`

  return (
    <Box
      role="region"
      aria-label="Verify extracted notes"
      onKeyDown={handleKeyDown}
      sx={
        inDialog
          ? { p: 0 }
          : {
              p: { xs: 2, sm: 2.5 },
              border: 1,
              borderColor: 'divider',
              borderRadius: 2,
              bgcolor: 'surface.subtle',
            }
      }
    >
      <Stack spacing={2}>
        <Stack
          direction="row"
          spacing={1.5}
          sx={{ justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 1 }}
        >
          <Box>
            <Typography id={inDialog ? 'image-extraction-dialog-title' : undefined} component="h3" variant="h6">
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

        {discardConfirmation && (
          <Alert
            severity="warning"
            action={(
              <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                <Button size="small" color="inherit" sx={{ minHeight: 44 }} onClick={discardConfirmation.onCancel}>
                  Keep editing
                </Button>
                <Button size="small" variant="contained" color="warning" sx={{ minHeight: 44 }} onClick={discardConfirmation.onConfirm}>
                  Discard
                </Button>
              </Stack>
            )}
          >
            {discardConfirmation.message}
          </Alert>
        )}

        {summaryMessage && <Alert severity="success">{summaryMessage}</Alert>}
        {batchError && (
          <Alert
            severity={consentRequiredError ? 'warning' : 'error'}
            action={
              consentRequiredError && onGrantConsent ? (
                <Button size="small" color="inherit" sx={{ minHeight: 44 }} onClick={onGrantConsent}>
                  Review &amp; grant consent
                </Button>
              ) : undefined
            }
          >
            {batchError}
          </Alert>
        )}

        <Stack
          spacing={1.25}
          sx={{
            p: 1.25,
            border: 1,
            borderColor: 'divider',
            borderRadius: 2,
            bgcolor: 'background.paper',
          }}
        >
          <Stack
            direction="row"
            spacing={1}
            sx={{
              alignItems: 'center',
              justifyContent: 'space-between',
              flexWrap: 'wrap',
              gap: 1,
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
              <Typography variant="body2" sx={{ fontWeight: 600, fontVariantNumeric: 'tabular-nums' }}>
                Page {safeIndex + 1} of {pages.length}
              </Typography>
              <Chip
                size="small"
                variant="outlined"
                color={chipProps.color}
                label={chipProps.label}
              />
              {onToggleReviewed && (pageStatus === 'unreviewed' || pageStatus === 'reviewed') && (
                <Button
                  type="button"
                  size="small"
                  variant={pageStatus === 'reviewed' ? 'text' : 'outlined'}
                  color={pageStatus === 'reviewed' ? 'secondary' : 'primary'}
                  sx={{ minHeight: 44 }}
                  onClick={() => onToggleReviewed(currentPage.id)}
                >
                  {pageStatus === 'reviewed' ? 'Mark unreviewed' : 'Mark reviewed'}
                </Button>
              )}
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

          {pages.length > 1 && (
            <Stack
              direction="row"
              spacing={1}
              sx={{
                alignItems: 'center',
                justifyContent: 'space-between',
                flexWrap: 'wrap',
                gap: 1,
                pt: 0.75,
                borderTop: 1,
                borderColor: 'divider',
              }}
            >
              <Stack
                direction="row"
                spacing={0.75}
                role="navigation"
                aria-label="Extracted pages"
                sx={{ flexWrap: 'wrap', gap: 0.75 }}
              >
                {pages.map((page, index) => {
                  const status = pageStatuses[index]
                  const statusLabel = statusChipProps(status).label
                  const isActive = index === safeIndex
                  const colorTone =
                    status === 'failed'
                      ? 'error.main'
                      : status === 'warnings'
                        ? 'warning.main'
                        : status === 'reviewed'
                          ? 'success.main'
                          : 'text.secondary'
                  return (
                    <Button
                      key={page.id}
                      type="button"
                      size="small"
                      variant={isActive ? 'contained' : 'outlined'}
                      color={isActive ? 'primary' : 'inherit'}
                      aria-current={isActive ? 'step' : undefined}
                      aria-label={`Page ${index + 1}: ${statusLabel}`}
                      disabled={busy}
                      onClick={() => handleSelectPage(index)}
                      sx={{
                        minHeight: 44,
                        minWidth: 44,
                        px: 1.25,
                        gap: 0.5,
                        fontVariantNumeric: 'tabular-nums',
                        borderColor: isActive ? 'primary.main' : 'interactiveBorder.main',
                        color: isActive ? 'primary.contrastText' : 'text.primary',
                        '&:hover': isActive
                          ? undefined
                          : {
                              borderColor: 'interactiveBorder.hover',
                            },
                      }}
                    >
                      <span>{index + 1}</span>
                      <Box
                        component="span"
                        sx={{
                          display: 'inline-flex',
                          alignItems: 'center',
                          color: isActive ? 'inherit' : colorTone,
                        }}
                      >
                        <StatusGlyph status={status} />
                      </Box>
                    </Button>
                  )
                })}
              </Stack>
              {attentionCount > 0 && (
                <Typography variant="caption" color="warning.main" sx={{ fontWeight: 500, fontVariantNumeric: 'tabular-nums' }}>
                  {attentionCount} of {pages.length} {pages.length === 1 ? 'page needs' : 'pages need'} attention
                </Typography>
              )}
            </Stack>
          )}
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
              data-testid="inline-photo-scroll-container"
              sx={{
                position: 'relative',
                height: { xs: 168, md: 360 },
                overflow: 'auto',
                display: 'grid',
                placeItems: zoomLevel > 1 ? 'start' : 'center',
                bgcolor: 'surface.subtle',
                p: 1,
              }}
            >
              {currentPage.previewUrl ? (
                <ButtonBase
                  type="button"
                  aria-label={`Expand Page ${safeIndex + 1} photo`}
                  onClick={() => setZoomDialogOpen(true)}
                  sx={{
                    display: 'inline-flex',
                    alignItems: 'center',
                    justifyContent: 'center',
                    width: imageZoomWidth,
                    maxWidth: zoomLevel === 1 ? '100%' : 'none',
                    maxHeight: zoomLevel === 1 ? '100%' : 'none',
                    margin: 'auto',
                    borderRadius: 1,
                    cursor: 'zoom-in',
                    '&:focus-visible': {
                      outline: (theme) => `2px solid ${theme.palette.primary.main}`,
                      outlineOffset: 2,
                    },
                  }}
                >
                  <Box
                    component="img"
                    src={currentPage.previewUrl}
                    alt={`Page ${safeIndex + 1}: ${currentPage.fileName}`}
                    sx={{
                      display: 'block',
                      width: zoomLevel === 1 ? 'auto' : '100%',
                      maxWidth: zoomLevel === 1 ? '100%' : 'none',
                      maxHeight: zoomLevel === 1 ? (isRotatedQuarter ? 280 : 340) : 'none',
                      height: 'auto',
                      objectFit: 'contain',
                      transform: currentPage.rotationDegrees !== 0 ? `rotate(${currentPage.rotationDegrees}deg)` : 'none',
                      transformOrigin: 'center center',
                      transition: 'transform 150ms ease',
                    }}
                  />
                </ButtonBase>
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
                    −
                  </Button>
                  <Typography
                    variant="caption"
                    color="text.secondary"
                    sx={{ minWidth: 38, textAlign: 'center', fontVariantNumeric: 'tabular-nums' }}
                  >
                    {Math.round(zoomLevel * 100)}%
                  </Typography>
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
            {currentPage.error && (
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

            <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 1 }}>
              <ToggleButtonGroup
                exclusive
                size="small"
                value={editorMode}
                aria-label="Markdown editor mode"
                onChange={(_event, nextMode: 'write' | 'preview' | null) => {
                  if (nextMode) setEditorMode(nextMode)
                }}
              >
                <ToggleButton value="write" sx={{ minHeight: 44, px: 1.5 }}>
                  Edit Markdown
                </ToggleButton>
                <ToggleButton value="preview" sx={{ minHeight: 44, px: 1.5 }}>
                  Preview
                </ToggleButton>
              </ToggleButtonGroup>
            </Stack>

            {editorMode === 'write' ? (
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
            ) : (
              <Box
                role="region"
                aria-label={`Page ${safeIndex + 1} Markdown preview`}
                sx={{
                  minHeight: 204,
                  maxHeight: 420,
                  overflow: 'auto',
                  p: 2,
                  border: 1,
                  borderColor: 'divider',
                  borderRadius: 2,
                  bgcolor: 'background.paper',
                }}
              >
                {currentPage.extractedMarkdown.trim() ? (
                  <SourceMarkdownPreview
                    markdown={currentPage.extractedMarkdown}
                    component="div"
                    variant="body1"
                    clampLines={false}
                  />
                ) : (
                  <Typography variant="body2" color="text.secondary">
                    Nothing extracted for this page yet.
                  </Typography>
                )}
              </Box>
            )}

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

        {confirmingReplace && (
          <Alert
            severity="warning"
            action={(
              <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
                <Button size="small" color="inherit" sx={{ minHeight: 44 }} onClick={() => setConfirmingReplace(false)}>
                  Keep existing
                </Button>
                <Button
                  size="small"
                  variant="contained"
                  color="warning"
                  sx={{ minHeight: 44 }}
                  onClick={() => {
                    setConfirmingReplace(false)
                    onMerge('replace')
                  }}
                >
                  Confirm replace
                </Button>
              </Stack>
            )}
          >
            This will overwrite the notes currently in your capture form. You can still undo immediately afterward.
          </Alert>
        )}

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
                  onClick={() => setConfirmingReplace(true)}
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
            data-testid="expanded-photo-scroll-container"
            sx={{
              minHeight: 280,
              maxHeight: '70vh',
              overflow: 'auto',
              display: 'grid',
              placeItems: zoomLevel > 1 ? 'start' : 'center',
              bgcolor: 'surface.subtle',
              p: 1,
            }}
          >
            {currentPage.previewUrl && (
              <Box
                component="img"
                src={currentPage.previewUrl}
                alt={`Expanded Page ${safeIndex + 1}: ${currentPage.fileName}`}
                sx={{
                  display: 'block',
                  width: imageZoomWidth,
                  maxWidth: zoomLevel === 1 ? '100%' : 'none',
                  maxHeight: zoomLevel === 1 ? '65vh' : 'none',
                  height: 'auto',
                  margin: 'auto',
                  objectFit: 'contain',
                  transform: currentPage.rotationDegrees !== 0 ? `rotate(${currentPage.rotationDegrees}deg)` : 'none',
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
            <Typography variant="body2" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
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
