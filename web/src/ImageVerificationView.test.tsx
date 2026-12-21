// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import * as preprocessor from './imagePreprocessor'
import { ImageVerificationView } from './ImageVerificationView'
import type { VerificationPage } from './ImageVerificationView'

afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

function makePages(): VerificationPage[] {
  return [
    {
      id: 'page-1',
      fileName: 'page-1.jpg',
      previewUrl: 'blob:page-1',
      rotationDegrees: 0,
      extractedMarkdown: '# Heading 1\n\nClear notes on photosynthesis.',
      warnings: [],
      hasIllegibleText: false,
      failed: false,
      retrying: false,
      reviewed: false,
    },
    {
      id: 'page-2',
      fileName: 'page-2.jpg',
      previewUrl: 'blob:page-2',
      rotationDegrees: 90,
      extractedMarkdown: '- Chlorophyll absorbs [illegible] light.',
      warnings: ['Smudged corner near bottom right'],
      hasIllegibleText: true,
      failed: false,
      retrying: false,
      reviewed: false,
    },
    {
      id: 'page-3',
      fileName: 'page-3.jpg',
      previewUrl: 'blob:page-3',
      rotationDegrees: 0,
      extractedMarkdown: '',
      warnings: [],
      hasIllegibleText: false,
      failed: true,
      retrying: false,
      reviewed: false,
      error: 'Provider timed out for page 3.',
    },
  ]
}

describe('ImageVerificationView', () => {
  it('consolidates pagination bar, uses Write | Preview labels, removes optional Mark reviewed, and preserves edits across pages', () => {
    function Harness() {
      const [pages, setPages] = useState<VerificationPage[]>(makePages)
      const [index, setIndex] = useState(0)
      return (
        <ImageVerificationView
          pages={pages}
          currentIndex={index}
          onSelectPage={setIndex}
          onChangeMarkdown={(id, markdown) =>
            setPages((cur) => cur.map((p) => (p.id === id ? { ...p, extractedMarkdown: markdown, reviewed: true } : p)))
          }
          onRetryHigherAccuracy={vi.fn()}
          onRemovePage={vi.fn()}
          onMerge={vi.fn()}
          onCancel={vi.fn()}
          hasExistingNotes={false}
        />
      )
    }

    render(<Harness />)

    expect(screen.getByText('Page 1 of 3')).toBeTruthy()
    expect(screen.getByText('Unreviewed')).toBeTruthy()
    expect(screen.getByText('2 of 3 pages need attention')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Mark reviewed' })).toBeNull()
    expect((screen.getByRole('button', { name: 'Previous' }) as HTMLButtonElement).disabled).toBe(true)
    expect((screen.getByRole('button', { name: 'Next' }) as HTMLButtonElement).disabled).toBe(false)
    expect((screen.getByLabelText('Page 1 extracted Markdown') as HTMLTextAreaElement).value).toContain(
      'Clear notes on photosynthesis.',
    )

    // Preview mode renders formatted Markdown safely using standardized Write | Preview labels
    fireEvent.click(screen.getByRole('button', { name: 'Preview' }))
    expect(screen.getByRole('region', { name: 'Page 1 Markdown preview' }).textContent).toContain(
      'Clear notes on photosynthesis.',
    )
    fireEvent.click(screen.getByRole('button', { name: 'Write' }))

    // Edit page 1 -> marks Reviewed, jump directly to page 3 via consolidated pagination bar, then step to page 2 and back
    fireEvent.change(screen.getByLabelText('Page 1 extracted Markdown'), {
      target: { value: '# Heading 1\n\nEdited page 1 notes.' },
    })
    expect(screen.getByText('Reviewed')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Page 3: Failed' }))
    expect(screen.getByText('Page 3 of 3')).toBeTruthy()
    expect(screen.getByText('Failed')).toBeTruthy()
    expect(screen.getByText('Provider timed out for page 3.')).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Next' }) as HTMLButtonElement).disabled).toBe(true)

    fireEvent.click(screen.getByRole('button', { name: 'Previous' }))
    expect(screen.getByText('Page 2 of 3')).toBeTruthy()
    expect(screen.getByText('Needs review')).toBeTruthy()
    expect(screen.getByText('Contains [illegible] text')).toBeTruthy()
    expect(screen.getByText('Smudged corner near bottom right')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Previous' }))
    expect((screen.getByLabelText('Page 1 extracted Markdown') as HTMLTextAreaElement).value).toBe(
      '# Heading 1\n\nEdited page 1 notes.',
    )
  })

  it('provides inline Photo | Split | Text mobile layout toggle and inline zoom controls without a nested modal', () => {
    vi.stubGlobal('matchMedia', (query: string) => ({
      matches: query.includes('max-width'),
      media: query,
      onchange: null,
      addListener: vi.fn(),
      removeListener: vi.fn(),
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
      dispatchEvent: vi.fn(),
    }))

    render(
      <ImageVerificationView
        pages={makePages()}
        currentIndex={0}
        onSelectPage={vi.fn()}
        onChangeMarkdown={vi.fn()}
        onRetryHigherAccuracy={vi.fn()}
        onRemovePage={vi.fn()}
        onMerge={vi.fn()}
        onCancel={vi.fn()}
        hasExistingNotes={false}
      />,
    )

    // No nested Expand photo dialog button
    expect(screen.queryByRole('button', { name: 'Expand photo' })).toBeNull()
    expect(screen.queryByRole('dialog')).toBeNull()

    // Mobile layout toggle (Photo | Split | Text)
    const photoToggle = screen.getByRole('button', { name: 'Photo' })
    const splitToggle = screen.getByRole('button', { name: 'Split' })
    const textToggle = screen.getByRole('button', { name: 'Text' })
    expect(splitToggle.getAttribute('aria-pressed')).toBe('true')
    expect(screen.getByTestId('photo-preview-pane')).toBeTruthy()
    expect(screen.getByTestId('markdown-editor-pane')).toBeTruthy()

    fireEvent.click(photoToggle)
    expect(photoToggle.getAttribute('aria-pressed')).toBe('true')
    expect(screen.getByTestId('photo-preview-pane')).toBeTruthy()
    expect(screen.queryByTestId('markdown-editor-pane')).toBeNull()

    fireEvent.click(textToggle)
    expect(textToggle.getAttribute('aria-pressed')).toBe('true')
    expect(screen.queryByTestId('photo-preview-pane')).toBeNull()
    expect(screen.getByTestId('markdown-editor-pane')).toBeTruthy()

    fireEvent.click(splitToggle)
    expect(screen.getByTestId('photo-preview-pane')).toBeTruthy()
    expect(screen.getByTestId('markdown-editor-pane')).toBeTruthy()

    // Inline zoom controls work directly without opening a dialog
    expect(screen.getByRole('button', { name: 'Zoom out' }).textContent).toBe('−')
    expect(screen.getByText('100%')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Zoom in' }))
    expect(screen.getByText('150%')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Reset' }))
    expect(screen.getByText('100%')).toBeTruthy()
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('uses canvas-oriented preview for 90°/270° rotated photos with decoding="async", revokes blob URL on switch/unmount, and never reuses a revoked URL on revisit', async () => {
    const revokeSpy = vi.fn()
    vi.stubGlobal('URL', {
      createObjectURL: vi.fn(),
      revokeObjectURL: revokeSpy,
    })
    let resolveSecondRender!: (url: string | null) => void
    const rotateSpy = vi
      .spyOn(preprocessor, 'renderRotatedPreviewBlobUrl')
      .mockResolvedValueOnce('blob:oriented-page-2-first')
      .mockImplementationOnce(
        () =>
          new Promise((resolve) => {
            resolveSecondRender = resolve
          }),
      )

    function Harness() {
      const [index, setIndex] = useState(1)
      return (
        <ImageVerificationView
          pages={makePages()}
          currentIndex={index}
          onSelectPage={setIndex}
          onChangeMarkdown={vi.fn()}
          onRetryHigherAccuracy={vi.fn()}
          onRemovePage={vi.fn()}
          onMerge={vi.fn()}
          onCancel={vi.fn()}
          hasExistingNotes={false}
        />
      )
    }

    const { unmount } = render(<Harness />)

    expect(rotateSpy).toHaveBeenCalledWith('blob:page-2', 90)
    await waitFor(() => {
      const img = screen.getByAltText('Page 2: page-2.jpg') as HTMLImageElement
      expect(img.getAttribute('src')).toBe('blob:oriented-page-2-first')
      expect(img.getAttribute('decoding')).toBe('async')
      expect(img.getAttribute('data-oriented')).toBe('canvas')
    })

    // Navigate to unrotated Page 1 -> revokes first oriented blob URL and clears state
    fireEvent.click(screen.getByRole('button', { name: 'Previous' }))
    expect(revokeSpy).toHaveBeenCalledWith('blob:oriented-page-2-first')
    expect((screen.getByAltText('Page 1: page-1.jpg') as HTMLImageElement).getAttribute('src')).toBe('blob:page-1')

    // Revisit rotated Page 2 -> must never reuse the revoked blob URL while re-rendering
    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    const revisitedImg = screen.getByAltText('Page 2: page-2.jpg') as HTMLImageElement
    expect(revisitedImg.getAttribute('src')).toBe('blob:page-2')
    expect(revisitedImg.getAttribute('src')).not.toBe('blob:oriented-page-2-first')

    // When second render resolves with a fresh URL, it renders and revokes cleanly on unmount
    resolveSecondRender('blob:oriented-page-2-second')
    await waitFor(() => {
      expect((screen.getByAltText('Page 2: page-2.jpg') as HTMLImageElement).getAttribute('src')).toBe(
        'blob:oriented-page-2-second',
      )
    })

    unmount()
    expect(revokeSpy).toHaveBeenCalledWith('blob:oriented-page-2-second')
  })

  it('renders Remove page and Retry confirmations inline inside markdown-editor-pane and prevents them from stacking', () => {
    const onRetry = vi.fn()
    const onCancelRetry = vi.fn()
    const { rerender } = render(
      <ImageVerificationView
        pages={makePages()}
        currentIndex={0}
        onSelectPage={vi.fn()}
        onChangeMarkdown={vi.fn()}
        onRetryHigherAccuracy={onRetry}
        onRemovePage={vi.fn()}
        onMerge={vi.fn()}
        onCancel={vi.fn()}
        hasExistingNotes={false}
      />,
    )

    const editorPane = screen.getByTestId('markdown-editor-pane')
    fireEvent.click(screen.getByRole('button', { name: 'Remove page' }))
    expect(editorPane.textContent).toContain('Remove Page 1? Its extracted text will be discarded.')

    // Clicking Retry clears Remove confirmation so alerts never stack
    fireEvent.click(screen.getByRole('button', { name: 'Retry (higher accuracy)' }))
    expect(onRetry).toHaveBeenCalledWith('page-1')
    expect(editorPane.textContent).not.toContain('Remove Page 1? Its extracted text will be discarded.')

    rerender(
      <ImageVerificationView
        pages={makePages()}
        currentIndex={0}
        onSelectPage={vi.fn()}
        onChangeMarkdown={vi.fn()}
        onRetryHigherAccuracy={onRetry}
        onRemovePage={vi.fn()}
        onMerge={vi.fn()}
        onCancel={vi.fn()}
        hasExistingNotes={false}
        retryConfirmation={{
          message: 'Retrying with higher accuracy will overwrite your manual edits on this page.',
          onConfirm: vi.fn(),
          onCancel: onCancelRetry,
        }}
      />,
    )
    expect(editorPane.textContent).toContain('Retrying with higher accuracy will overwrite your manual edits on this page.')

    // Clicking Remove page cancels active retryConfirmation so alerts never stack
    fireEvent.click(screen.getByRole('button', { name: 'Remove page' }))
    expect(onCancelRetry).toHaveBeenCalledTimes(1)
  })

  it('computes summary Alert severity dynamically (warning when any page failed or has warnings, success when clean)', () => {
    const { rerender } = render(
      <ImageVerificationView
        pages={makePages()}
        currentIndex={0}
        onSelectPage={vi.fn()}
        onChangeMarkdown={vi.fn()}
        onRetryHigherAccuracy={vi.fn()}
        onRemovePage={vi.fn()}
        onMerge={vi.fn()}
        onCancel={vi.fn()}
        hasExistingNotes={false}
        summaryMessage="Extracted text from 2 of 3 pages (1 page failed)."
      />,
    )

    const warningAlert = screen.getByText('Extracted text from 2 of 3 pages (1 page failed).').closest('.MuiAlert-root')
    expect(warningAlert?.className).toContain('Warning')

    rerender(
      <ImageVerificationView
        pages={[makePages()[0]]}
        currentIndex={0}
        onSelectPage={vi.fn()}
        onChangeMarkdown={vi.fn()}
        onRetryHigherAccuracy={vi.fn()}
        onRemovePage={vi.fn()}
        onMerge={vi.fn()}
        onCancel={vi.fn()}
        hasExistingNotes={false}
        summaryMessage="Extracted text from 1 of 1 page."
      />,
    )

    const successAlert = screen.getByText('Extracted text from 1 of 1 page.').closest('.MuiAlert-root')
    expect(successAlert?.className).toContain('Success')
  })

  it('confirms before Remove page on a page with text, removes empty failed pages immediately, and shows Retrying… state', () => {
    const onRetry = vi.fn()
    const onRemove = vi.fn()
    const pages = makePages()
    pages[1] = { ...pages[1], retrying: true }

    const { rerender } = render(
      <ImageVerificationView
        pages={pages}
        currentIndex={0}
        onSelectPage={vi.fn()}
        onChangeMarkdown={vi.fn()}
        onRetryHigherAccuracy={onRetry}
        onRemovePage={onRemove}
        onMerge={vi.fn()}
        onCancel={vi.fn()}
        hasExistingNotes={false}
      />,
    )

    fireEvent.click(screen.getByRole('button', { name: 'Retry (higher accuracy)' }))
    expect(onRetry).toHaveBeenCalledWith('page-1')

    // Removing a page with extracted text asks for confirmation first
    fireEvent.click(screen.getByRole('button', { name: 'Remove page' }))
    expect(onRemove).not.toHaveBeenCalled()
    expect(screen.getByText(/Remove Page 1\? Its extracted text will be discarded\./)).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Keep page' }))
    expect(screen.queryByText(/Remove Page 1\?/)).toBeNull()

    fireEvent.click(screen.getByRole('button', { name: 'Remove page' }))
    fireEvent.click(screen.getByRole('button', { name: 'Confirm remove' }))
    expect(onRemove).toHaveBeenCalledWith('page-1')

    // Removing a failed page with empty text proceeds immediately
    rerender(
      <ImageVerificationView
        pages={pages}
        currentIndex={2}
        onSelectPage={vi.fn()}
        onChangeMarkdown={vi.fn()}
        onRetryHigherAccuracy={onRetry}
        onRemovePage={onRemove}
        onMerge={vi.fn()}
        onCancel={vi.fn()}
        hasExistingNotes={false}
      />,
    )
    fireEvent.click(screen.getByRole('button', { name: 'Remove page' }))
    expect(onRemove).toHaveBeenCalledWith('page-3')

    // Retrying state disables Insert into notes
    rerender(
      <ImageVerificationView
        pages={pages}
        currentIndex={1}
        onSelectPage={vi.fn()}
        onChangeMarkdown={vi.fn()}
        onRetryHigherAccuracy={onRetry}
        onRemovePage={onRemove}
        onMerge={vi.fn()}
        onCancel={vi.fn()}
        hasExistingNotes={false}
      />,
    )

    expect(screen.getByText('Retrying…', { selector: '.MuiChip-label' })).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Insert into notes' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it('never executes or renders extracted HTML/script tags as raw HTML', () => {
    const pages: VerificationPage[] = [
      {
        id: 'xss-page',
        fileName: 'xss.png',
        previewUrl: 'blob:xss',
        rotationDegrees: 0,
        extractedMarkdown: '<script>window.__xss = true</script><img src=x onerror="window.__xss=true">',
        warnings: [],
        hasIllegibleText: false,
        failed: false,
        retrying: false,
      },
    ]

    const { container } = render(
      <ImageVerificationView
        pages={pages}
        currentIndex={0}
        onSelectPage={vi.fn()}
        onChangeMarkdown={vi.fn()}
        onRetryHigherAccuracy={vi.fn()}
        onRemovePage={vi.fn()}
        onMerge={vi.fn()}
        onCancel={vi.fn()}
        hasExistingNotes={false}
      />,
    )

    expect(container.querySelector('script')).toBeNull()
    expect(container.querySelectorAll('img')).toHaveLength(1) // only the preview image
    expect((screen.getByLabelText('Page 1 extracted Markdown') as HTMLTextAreaElement).value).toContain(
      '<script>window.__xss = true</script>',
    )
  })

  it('renders Insert into notes when empty, Append directly, and confirms before Replace when existing notes exist', () => {
    const onMerge = vi.fn()
    const { rerender } = render(
      <ImageVerificationView
        pages={[makePages()[0]]}
        currentIndex={0}
        onSelectPage={vi.fn()}
        onChangeMarkdown={vi.fn()}
        onRetryHigherAccuracy={vi.fn()}
        onRemovePage={vi.fn()}
        onMerge={onMerge}
        onCancel={vi.fn()}
        hasExistingNotes={false}
      />,
    )

    fireEvent.click(screen.getByRole('button', { name: 'Insert into notes' }))
    expect(onMerge).toHaveBeenCalledWith('insert')

    rerender(
      <ImageVerificationView
        pages={[makePages()[0]]}
        currentIndex={0}
        onSelectPage={vi.fn()}
        onChangeMarkdown={vi.fn()}
        onRetryHigherAccuracy={vi.fn()}
        onRemovePage={vi.fn()}
        onMerge={onMerge}
        onCancel={vi.fn()}
        hasExistingNotes={true}
      />,
    )

    fireEvent.click(screen.getByRole('button', { name: 'Append' }))
    expect(onMerge).toHaveBeenCalledWith('append')

    // Replace requires confirmation before overwriting existing notes
    fireEvent.click(screen.getByRole('button', { name: 'Replace' }))
    expect(onMerge).not.toHaveBeenCalledWith('replace')
    fireEvent.click(screen.getByRole('button', { name: 'Confirm replace' }))
    expect(onMerge).toHaveBeenCalledWith('replace')
  })
})
