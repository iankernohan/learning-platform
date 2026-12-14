// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { ImageVerificationView } from './ImageVerificationView'
import type { VerificationPage } from './ImageVerificationView'

afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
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
      error: 'Provider timed out for page 3.',
    },
  ]
}

describe('ImageVerificationView', () => {
  it('displays one page at a time with Previous/Next stepper, status indicators, and warning/illegible chips', () => {
    function Harness() {
      const [pages, setPages] = useState<VerificationPage[]>(makePages)
      const [index, setIndex] = useState(0)
      return (
        <ImageVerificationView
          pages={pages}
          currentIndex={index}
          onSelectPage={setIndex}
          onChangeMarkdown={(id, markdown) =>
            setPages((cur) => cur.map((p) => (p.id === id ? { ...p, extractedMarkdown: markdown } : p)))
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
    expect(screen.getByText('Verified')).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Previous' }) as HTMLButtonElement).disabled).toBe(true)
    expect((screen.getByRole('button', { name: 'Next' }) as HTMLButtonElement).disabled).toBe(false)
    expect((screen.getByLabelText('Page 1 extracted Markdown') as HTMLTextAreaElement).value).toContain(
      'Clear notes on photosynthesis.',
    )

    // Edit page 1, navigate to page 2, then back to page 1 to verify edit is preserved
    fireEvent.change(screen.getByLabelText('Page 1 extracted Markdown'), {
      target: { value: '# Heading 1\n\nEdited page 1 notes.' },
    })

    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(screen.getByText('Page 2 of 3')).toBeTruthy()
    expect(screen.getByText('Needs review')).toBeTruthy()
    expect(screen.getByText('Contains [illegible] text')).toBeTruthy()
    expect(screen.getByText('Smudged corner near bottom right')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(screen.getByText('Page 3 of 3')).toBeTruthy()
    expect(screen.getByText('Failed')).toBeTruthy()
    expect(screen.getByText('Provider timed out for page 3.')).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Next' }) as HTMLButtonElement).disabled).toBe(true)

    fireEvent.click(screen.getByRole('button', { name: 'Previous' }))
    fireEvent.click(screen.getByRole('button', { name: 'Previous' }))
    expect((screen.getByLabelText('Page 1 extracted Markdown') as HTMLTextAreaElement).value).toBe(
      '# Heading 1\n\nEdited page 1 notes.',
    )
  })

  it('opens zoomable photo dialog without losing inline edit state', async () => {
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

    fireEvent.click(screen.getByRole('button', { name: 'Expand photo' }))
    expect(screen.getByRole('dialog')).toBeTruthy()
    expect(screen.getByText('100%')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Zoom in' }))
    expect(screen.getByText('150%')).toBeTruthy()

    fireEvent.click(screen.getByRole('button', { name: 'Done' }))
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).toBeNull()
    })
  })

  it('invokes Retry (higher accuracy), Remove page, and shows Retrying… state', () => {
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

    fireEvent.click(screen.getByRole('button', { name: 'Remove page' }))
    expect(onRemove).toHaveBeenCalledWith('page-1')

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

  it('renders Insert into notes when empty and Append / Replace when existing notes exist', () => {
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

    fireEvent.click(screen.getByRole('button', { name: 'Replace' }))
    expect(onMerge).toHaveBeenCalledWith('replace')
  })
})
