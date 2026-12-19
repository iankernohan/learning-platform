import type { LearningSource } from './sources'

export function formatSourceDate(value: string): string {
  const parsed = new Date(value)
  if (Number.isNaN(parsed.getTime())) return ''
  return parsed.toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' })
}

export function getSourceTitle(source: LearningSource): string {
  const topic = source.topic?.trim()
  if (topic) return topic
  const subject = source.subject?.trim()
  if (subject) return subject

  const firstLine = source.originalText
    .split(/\r?\n/)
    .map((line) => line.replace(/^#{1,6}\s+/, '').trim())
    .find((line) => line.length > 0)

  if (!firstLine) {
    const date = formatSourceDate(source.createdAt)
    return date ? `Note from ${date}` : 'Untitled note'
  }

  return firstLine.length > 72 ? `${firstLine.slice(0, 71).trimEnd()}…` : firstLine
}

const PREVIEW_MAX_NON_EMPTY_LINES = 8
const PREVIEW_MAX_CHARS = 2000

export function getMarkdownPreviewExcerpt(text: string): string {
  const boundedPrefix = text.length > PREVIEW_MAX_CHARS * 2 ? text.slice(0, PREVIEW_MAX_CHARS * 2) : text
  const normalized = boundedPrefix.replace(/\r\n?/g, '\n')
  if (normalized.length <= PREVIEW_MAX_CHARS && normalized.split('\n').length <= PREVIEW_MAX_NON_EMPTY_LINES) {
    return normalized
  }

  let nonEmptyLines = 0
  let index = 0
  while (index < normalized.length) {
    const nextNewline = normalized.indexOf('\n', index)
    const lineEnd = nextNewline === -1 ? normalized.length : nextNewline
    if (lineEnd >= PREVIEW_MAX_CHARS) {
      return normalized.slice(0, PREVIEW_MAX_CHARS)
    }
    if (normalized.slice(index, lineEnd).trim().length > 0) {
      nonEmptyLines += 1
      if (nonEmptyLines >= PREVIEW_MAX_NON_EMPTY_LINES) {
        return normalized.slice(0, lineEnd)
      }
    }
    if (nextNewline === -1) break
    index = nextNewline + 1
  }

  return normalized.slice(0, PREVIEW_MAX_CHARS)
}

export function formatSourceMetadataSummary(source: LearningSource): string {
  const parts = [source.subject?.trim(), source.topic?.trim(), source.source?.trim()]
    .filter((value): value is string => Boolean(value))
  const date = formatSourceDate(source.createdAt)
  if (parts.length > 0) {
    return date ? `${parts.join(' · ')} · ${date}` : parts.join(' · ')
  }
  return date ? `Captured ${date}` : 'Saved note'
}

export function formatCascadeImpact(sources: LearningSource[]): string | null {
  const hasCounts = sources.some(
    (item) =>
      item.conceptCount !== undefined ||
      item.activeRetrievalItemCount !== undefined ||
      item.reviewCount !== undefined,
  )
  if (!hasCounts) return null

  const concepts = sources.reduce((sum, item) => sum + (item.conceptCount ?? 0), 0)
  const recallItems = sources.reduce((sum, item) => sum + (item.activeRetrievalItemCount ?? 0), 0)
  const reviews = sources.reduce((sum, item) => sum + (item.reviewCount ?? 0), 0)

  if (concepts === 0 && recallItems === 0 && reviews === 0) {
    return sources.length === 1
      ? 'This source has no extracted concepts, recall items, or reviews yet.'
      : 'These sources have no extracted concepts, recall items, or reviews yet.'
  }

  const parts: string[] = []
  if (concepts > 0) parts.push(`${concepts} ${concepts === 1 ? 'concept' : 'concepts'}`)
  if (recallItems > 0) parts.push(`${recallItems} ${recallItems === 1 ? 'recall item' : 'recall items'}`)
  if (reviews > 0) parts.push(`${reviews} ${reviews === 1 ? 'completed review' : 'completed reviews'}`)
  return `This will permanently remove ${parts.join(', ')}.`
}

export function formatEnumLabel(value: string): string {
  const known: Record<string, string> = {
    NeedsReview: 'Needs review',
    ClarificationRequested: 'Clarification requested',
    Accepted: 'Accepted',
    Rejected: 'Rejected',
    Uses: 'Uses',
    DependsOn: 'Depends on',
    ExampleOf: 'Example of',
    ContrastsWith: 'Contrasts with',
    PartOf: 'Part of',
    RelatedTo: 'Related to',
    AutoAccept: 'Auto-accepted',
    Accept: 'Accepted',
    Reject: 'Rejected',
    Correct: 'Corrected',
    Clarify: 'Clarification requested',
    LowConfidence: 'Low confidence',
    UnsupportedClaim: 'Unsupported claim',
    InsufficientSourceMaterial: 'Insufficient source material',
  }
  if (known[value]) return known[value]
  return value.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/^./, (ch) => ch.toUpperCase())
}

export function formatConfidencePercent(confidence: number): string {
  if (!Number.isFinite(confidence)) return '0% confidence'
  return `${Math.round(confidence * 100)}% confidence`
}
