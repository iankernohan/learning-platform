// @vitest-environment jsdom
import { ThemeProvider } from '@mui/material/styles'
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { SourceMarkdownPreview } from './SourceMarkdownPreview'
import { getMarkdownPreviewExcerpt } from './sourceFormat'
import { createAppTheme } from './theme'

afterEach(() => {
  cleanup()
})

describe('getMarkdownPreviewExcerpt', () => {
  it('normalizes CRLF line endings and keeps short text intact', () => {
    expect(getMarkdownPreviewExcerpt('# Title\r\nLine two\rLine three')).toBe('# Title\nLine two\nLine three')
  })

  it('stops after 8 non-empty lines while keeping blank lines between them', () => {
    const lines = [
      '# Heading',
      '',
      '- One',
      '- Two',
      '- Three',
      '- Four',
      '- Five',
      '- Six',
      '- Seven',
      '- Eight',
      '- Nine',
    ]
    const excerpt = getMarkdownPreviewExcerpt(lines.join('\n'))
    expect(excerpt).toContain('- Seven')
    expect(excerpt).not.toContain('- Eight')
  })

  it('caps a single oversized line at 2000 characters', () => {
    const longLine = 'a'.repeat(5000)
    expect(getMarkdownPreviewExcerpt(longLine)).toHaveLength(2000)
  })

  it('bounds and normalizes oversized CRLF notes cleanly', () => {
    const hugeCrlfNote = `${'line\r\n'.repeat(1000)}tail`
    const excerpt = getMarkdownPreviewExcerpt(hugeCrlfNote)
    expect(excerpt).not.toContain('\r')
    expect(excerpt.split('\n')).toHaveLength(8)
  })
})

describe('SourceMarkdownPreview', () => {
  it('renders headings, nested lists, numbered lists, callouts, and inline syntax without raw markers', () => {
    const markdown = [
      '# Cell Respiration',
      '',
      '- **Glycolysis** in *cytosol*',
      '  - Yields `2 ATP`',
      '3. **Krebs cycle**',
      '> Note: [illegible] enzyme',
    ].join('\n')

    const { container } = render(
      <ThemeProvider theme={createAppTheme('light')}>
        <SourceMarkdownPreview markdown={markdown} component="h3" variant="body1" fontWeight={500} />
      </ThemeProvider>,
    )

    expect(container.querySelector('h1')).toBeNull()
    expect(container.querySelector('ul')).toBeNull()
    expect(container.querySelector('ol')).toBeNull()
    expect(container.querySelector('li')).toBeNull()
    expect(container.querySelector('blockquote')).toBeNull()

    expect(container.querySelector('[data-md-heading]')?.textContent).toBe('Cell Respiration')
    expect(container.querySelectorAll('[data-md-list="ul"]')).toHaveLength(2)
    const orderedList = container.querySelector('[data-md-list="ol"]')
    expect(orderedList).toBeTruthy()
    expect(window.getComputedStyle(orderedList as Element).counterReset).toBe('md-ol 2')
    expect(container.querySelector('[data-md-blockquote]')?.textContent?.trim()).toBe('Note: [illegible] enzyme')
    expect(container.querySelector('strong')?.textContent).toBe('Glycolysis')
    expect(container.querySelector('em')?.textContent).toBe('cytosol')
    expect(container.querySelector('code')?.textContent).toBe('2 ATP')
    expect(container.textContent).not.toContain('# ')
    expect(container.textContent).not.toContain('**')
    expect(container.textContent).not.toContain('`')
  })

  it('keeps the first paragraph inline and subsequent paragraphs block in loose list items', () => {
    const markdown = [
      '- First paragraph',
      '',
      '  Second paragraph',
      '',
      '- Next item',
    ].join('\n')

    const { container } = render(
      <ThemeProvider theme={createAppTheme('light')}>
        <SourceMarkdownPreview markdown={markdown} component="div" variant="body2" />
      </ThemeProvider>,
    )

    const items = container.querySelectorAll('[data-md-li]')
    expect(items).toHaveLength(2)

    const firstItemParagraphs = items[0].querySelectorAll('[data-md-p]')
    expect(firstItemParagraphs).toHaveLength(2)
    expect(window.getComputedStyle(firstItemParagraphs[0]).display).toBe('inline')
    expect(window.getComputedStyle(firstItemParagraphs[1]).display).toBe('block')

    const secondItemParagraphs = items[1].querySelectorAll('[data-md-p]')
    expect(secondItemParagraphs).toHaveLength(1)
    expect(window.getComputedStyle(secondItemParagraphs[0]).display).toBe('inline')
  })

  it('preserves single line breaks in plain-text notes', () => {
    const { container } = render(
      <ThemeProvider theme={createAppTheme('dark')}>
        <SourceMarkdownPreview
          markdown={'Line one\nLine two\nLine three'}
          component="div"
          variant="body2"
          color="text.secondary"
        />
      </ThemeProvider>,
    )

    expect(container.querySelectorAll('br')).toHaveLength(2)
    expect(screen.getByText(/Line one/)).toBeTruthy()
  })

  it('renders fenced code blocks without wrapping syntax', () => {
    const { container } = render(
      <SourceMarkdownPreview
        markdown={'```ts\nconst x = 1\n```'}
        component="div"
        variant="body2"
      />,
    )

    expect(container.querySelector('[data-md-pre] code')?.textContent).toContain('const x = 1')
    expect(container.textContent).not.toContain('```')
  })

  it('renders links as non-interactive text and images as alt text without creating a or img tags', () => {
    const { container } = render(
      <SourceMarkdownPreview
        markdown={'See [MDN docs](https://developer.mozilla.org) and ![diagram](https://evil.example/track.png)'}
        component="div"
        variant="body2"
      />,
    )

    expect(container.querySelector('a')).toBeNull()
    expect(container.querySelector('img')).toBeNull()
    expect(container.querySelector('[data-md-link]')?.textContent).toBe('MDN docs')
    expect(container.textContent).toContain('diagram')
  })

  it('treats raw HTML and script payloads as inert literal text', () => {
    const { container } = render(
      <SourceMarkdownPreview
        markdown={'<script>window.__mdXss = true</script><img src=x onerror="window.__mdXss=true">'}
        component="div"
        variant="body2"
      />,
    )

    expect(container.querySelector('script')).toBeNull()
    expect(container.querySelector('img')).toBeNull()
    expect((window as unknown as { __mdXss?: boolean }).__mdXss).toBeUndefined()
    expect(container.textContent).toContain('<script>window.__mdXss = true</script>')
  })

  it('ignores horizontal rules in compact previews', () => {
    const { container } = render(
      <SourceMarkdownPreview
        markdown={'---\nActual content'}
        component="div"
        variant="body2"
      />,
    )

    expect(container.querySelector('hr')).toBeNull()
    expect(container.textContent).toContain('Actual content')
  })
})
