import { useMemo } from 'react'
import { Box, Typography } from '@mui/material'
import { alpha } from '@mui/material/styles'
import ReactMarkdown from 'react-markdown'
import type { Components } from 'react-markdown'
import remarkBreaks from 'remark-breaks'
import { getMarkdownPreviewExcerpt } from './sourceFormat'

const REMARK_PLUGINS = [remarkBreaks]
const MONOSPACE_FONT = 'ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace'

const PreviewHeading: Components['h1'] = ({ children }) => (
  <Box component="span" data-md-heading="" sx={{ display: 'block' }}>
    {children}
  </Box>
)

// Render Markdown with phrasing-content spans so previews remain valid inside h3,
// avoid nested document headings/anchors, and clamp reliably with -webkit-line-clamp.
const MARKDOWN_COMPONENTS: Components = {
  h1: PreviewHeading,
  h2: PreviewHeading,
  h3: PreviewHeading,
  h4: PreviewHeading,
  h5: PreviewHeading,
  h6: PreviewHeading,
  p: ({ children }) => (
    <Box component="span" data-md-p="" sx={{ display: 'block' }}>
      {children}
    </Box>
  ),
  ul: ({ children }) => (
    <Box component="span" data-md-list="ul" sx={{ display: 'block' }}>
      {children}
    </Box>
  ),
  ol: ({ children, start }) => {
    const startNumber = typeof start === 'number' && Number.isInteger(start) && start >= 0 ? start : 1
    return (
      <Box
        component="span"
        data-md-list="ol"
        sx={{ display: 'block', counterReset: `md-ol ${startNumber - 1}` }}
      >
        {children}
      </Box>
    )
  },
  li: ({ children }) => (
    <Box component="span" data-md-li="" sx={{ display: 'block' }}>
      {children}
    </Box>
  ),
  blockquote: ({ children }) => (
    <Box component="span" data-md-blockquote="" sx={{ display: 'block' }}>
      {children}
    </Box>
  ),
  pre: ({ children }) => (
    <Box component="span" data-md-pre="" sx={{ display: 'block' }}>
      {children}
    </Box>
  ),
  code: ({ children }) => <code data-md-code="">{children}</code>,
  strong: ({ children }) => <strong>{children}</strong>,
  em: ({ children }) => <em>{children}</em>,
  a: ({ children }) => <span data-md-link="">{children}</span>,
  // Avoid triggering outbound image requests from untrusted note text in list previews.
  img: ({ alt }) => (alt ? <span>{alt}</span> : null),
  hr: () => null,
}

export function SourceMarkdownPreview({
  markdown,
  component,
  variant,
  color,
  fontWeight,
  maxWidth,
  clampLines = 3,
}: {
  markdown: string
  component: 'h3' | 'div'
  variant: 'body1' | 'body2'
  color?: 'text.primary' | 'text.secondary'
  fontWeight?: number
  maxWidth?: string | number
  clampLines?: number | false
}) {
  const isClamped = clampLines !== false
  const content = useMemo(
    () => (isClamped ? getMarkdownPreviewExcerpt(markdown) : markdown),
    [isClamped, markdown],
  )
  const isPrimaryVariant = variant === 'body1'

  return (
    <Typography
      component={component}
      variant={variant}
      color={color}
      sx={{
        fontWeight,
        maxWidth,
        overflowWrap: 'anywhere',
        ...(isClamped
          ? {
              display: '-webkit-box',
              WebkitLineClamp: clampLines,
              WebkitBoxOrient: 'vertical',
              overflow: 'hidden',
            }
          : {
              '& [data-md-p] + [data-md-p]': { mt: 1 },
              '& [data-md-heading]': { mt: 1.25, mb: 0.5 },
              '& [data-md-heading]:first-of-type': { mt: 0 },
              '& [data-md-list]': { my: 0.75 },
              '& [data-md-pre]': { my: 0.75, p: 1 },
            }),
        '& [data-md-heading]': {
          fontWeight: isPrimaryVariant ? 650 : 600,
        },
        '& strong': {
          fontWeight: isPrimaryVariant ? 700 : 600,
        },
        '& [data-md-list] [data-md-list]': {
          pl: 2,
        },
        '& [data-md-list="ul"] > [data-md-li]::before': {
          content: '"•\\00a0"',
          color: 'text.secondary',
        },
        '& [data-md-list="ul"] [data-md-list="ul"] > [data-md-li]::before': {
          content: '"◦\\00a0"',
        },
        '& [data-md-list="ol"] > [data-md-li]': {
          counterIncrement: 'md-ol',
        },
        '& [data-md-list="ol"] > [data-md-li]::before': {
          content: 'counter(md-ol) ".\\00a0"',
          color: 'text.secondary',
          fontVariantNumeric: 'tabular-nums',
        },
        '& [data-md-li] > [data-md-p]': {
          display: 'inline',
        },
        '& [data-md-li] > * ~ [data-md-p]': {
          display: 'block',
        },
        '& [data-md-blockquote]': {
          borderLeft: 2,
          borderColor: 'divider',
          pl: 1.25,
          color: 'text.secondary',
          fontStyle: 'italic',
        },
        '& [data-md-code]': {
          fontFamily: MONOSPACE_FONT,
          fontSize: '0.88em',
          px: 0.5,
          py: '1px',
          borderRadius: 0.75,
          bgcolor: (theme) => alpha(theme.palette.text.primary, theme.palette.mode === 'dark' ? 0.1 : 0.06),
        },
        '& [data-md-pre]': {
          fontFamily: MONOSPACE_FONT,
          fontSize: '0.88em',
          whiteSpace: 'pre-wrap',
          px: 0.75,
          py: 0.25,
          borderRadius: 0.75,
          bgcolor: (theme) => alpha(theme.palette.text.primary, theme.palette.mode === 'dark' ? 0.1 : 0.06),
        },
        '& [data-md-pre] [data-md-code]': {
          bgcolor: 'transparent',
          p: 0,
          fontSize: 'inherit',
        },
        '& [data-md-link]': {
          textDecoration: 'underline',
          textDecorationColor: (theme) => alpha(theme.palette.text.secondary, 0.5),
          textUnderlineOffset: '2px',
        },
      }}
    >
      <ReactMarkdown remarkPlugins={REMARK_PLUGINS} components={MARKDOWN_COMPONENTS}>
        {content}
      </ReactMarkdown>
    </Typography>
  )
}
