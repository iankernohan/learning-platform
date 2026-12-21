// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  calculatePreprocessedDimensions,
  DEFAULT_MAX_LONG_EDGE_PX,
  ImagePreprocessingError,
  isSupportedImageFile,
  normalizeRotationDegrees,
  preprocessImageFile,
  renderRotatedPreviewBlobUrl,
} from './imagePreprocessor'

afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('calculatePreprocessedDimensions', () => {
  it('downscales oversized landscape and portrait images while preserving aspect ratio', () => {
    const landscape = calculatePreprocessedDimensions(4096, 3072, 2048, 0)
    expect(landscape).toEqual({
      drawWidth: 2048,
      drawHeight: 1536,
      outputWidth: 2048,
      outputHeight: 1536,
      rotation: 0,
    })

    const portrait = calculatePreprocessedDimensions(3000, 4000, DEFAULT_MAX_LONG_EDGE_PX, 0)
    expect(portrait).toEqual({
      drawWidth: 1536,
      drawHeight: 2048,
      outputWidth: 1536,
      outputHeight: 2048,
      rotation: 0,
    })
  })

  it('never upscales images smaller than maxLongEdgePx', () => {
    const small = calculatePreprocessedDimensions(800, 600, 2048, 0)
    expect(small).toEqual({
      drawWidth: 800,
      drawHeight: 600,
      outputWidth: 800,
      outputHeight: 600,
      rotation: 0,
    })
  })

  it('swaps output dimensions for 90 and 270 degree rotations', () => {
    const rotated90 = calculatePreprocessedDimensions(4000, 2000, 2048, 90)
    expect(rotated90).toEqual({
      drawWidth: 2048,
      drawHeight: 1024,
      outputWidth: 1024,
      outputHeight: 2048,
      rotation: 90,
    })

    const rotated270 = calculatePreprocessedDimensions(4000, 2000, 2048, 270)
    expect(rotated270.outputWidth).toBe(1024)
    expect(rotated270.outputHeight).toBe(2048)

    const rotated180 = calculatePreprocessedDimensions(4000, 2000, 2048, 180)
    expect(rotated180.outputWidth).toBe(2048)
    expect(rotated180.outputHeight).toBe(1024)
  })

  it('normalizes negative and >360 rotation angles', () => {
    expect(normalizeRotationDegrees(-90)).toBe(270)
    expect(normalizeRotationDegrees(450)).toBe(90)
    expect(normalizeRotationDegrees(360)).toBe(0)
  })
})

describe('isSupportedImageFile', () => {
  it('accepts image MIME types and rejects empty or non-image files', () => {
    expect(isSupportedImageFile(new File(['abc'], 'note.jpg', { type: 'image/jpeg' }))).toBe(true)
    expect(isSupportedImageFile(new File(['abc'], 'note.heic', { type: '' }))).toBe(true)
    expect(isSupportedImageFile(new File([], 'empty.jpg', { type: 'image/jpeg' }))).toBe(false)
    expect(isSupportedImageFile(new File(['abc'], 'notes.pdf', { type: 'application/pdf' }))).toBe(false)
  })
})

describe('preprocessImageFile', () => {
  it('rejects unsupported or empty files before decoding', async () => {
    const pdf = new File(['%PDF'], 'doc.pdf', { type: 'application/pdf' })
    await expect(preprocessImageFile(pdf)).rejects.toMatchObject({
      code: 'unsupported_file',
    })

    const empty = new File([], 'empty.jpg', { type: 'image/jpeg' })
    await expect(preprocessImageFile(empty)).rejects.toMatchObject({
      code: 'unsupported_file',
    })
  })

  it('re-encodes via canvas, applies rotation, strips EXIF via toBlob, and releases bitmap', async () => {
    const closeSpy = vi.fn()
    vi.stubGlobal('createImageBitmap', vi.fn().mockResolvedValue({
      width: 4000,
      height: 2000,
      close: closeSpy,
    }))

    const translateSpy = vi.fn()
    const rotateSpy = vi.fn()
    const drawImageSpy = vi.fn()
    const fillRectSpy = vi.fn()
    const saveSpy = vi.fn()
    const restoreSpy = vi.fn()

    const mockCanvas = {
      width: 0,
      height: 0,
      getContext: vi.fn().mockReturnValue({
        fillStyle: '',
        fillRect: fillRectSpy,
        save: saveSpy,
        translate: translateSpy,
        rotate: rotateSpy,
        drawImage: drawImageSpy,
        restore: restoreSpy,
      }),
      toBlob: vi.fn((callback: BlobCallback, type?: string) => {
        callback(new Blob([new Uint8Array(512)], { type: type ?? 'image/jpeg' }))
      }),
    }

    const originalCreateElement = document.createElement.bind(document)
    vi.spyOn(document, 'createElement').mockImplementation((tagName: string) => {
      if (tagName === 'canvas') return mockCanvas as unknown as HTMLCanvasElement
      return originalCreateElement(tagName)
    })

    const input = new File([new Uint8Array([1, 2, 3])], 'IMG_001.HEIC', { type: 'image/heic' })
    const result = await preprocessImageFile(input, {
      rotationDegrees: 90,
      maxLongEdgePx: 2048,
      quality: 0.85,
    })

    expect(result.fileName).toBe('IMG_001.jpg')
    expect(result.mimeType).toBe('image/jpeg')
    expect(result.width).toBe(1024)
    expect(result.height).toBe(2048)
    expect(result.originalWidth).toBe(4000)
    expect(result.originalHeight).toBe(2000)
    expect(mockCanvas.width).toBe(1024)
    expect(mockCanvas.height).toBe(2048)
    expect(translateSpy).toHaveBeenCalledWith(512, 1024)
    expect(rotateSpy).toHaveBeenCalledWith(Math.PI / 2)
    expect(drawImageSpy).toHaveBeenCalled()
    expect(closeSpy).toHaveBeenCalledTimes(1)
  })

  it('rejects images that remain larger than maxImageBytes after compression', async () => {
    const closeSpy = vi.fn()
    vi.stubGlobal('createImageBitmap', vi.fn().mockResolvedValue({
      width: 2048,
      height: 1536,
      close: closeSpy,
    }))

    const mockCanvas = {
      width: 0,
      height: 0,
      getContext: vi.fn().mockReturnValue({
        fillStyle: '',
        fillRect: vi.fn(),
        save: vi.fn(),
        translate: vi.fn(),
        rotate: vi.fn(),
        drawImage: vi.fn(),
        restore: vi.fn(),
      }),
      toBlob: vi.fn((callback: BlobCallback) => {
        callback(new Blob([new Uint8Array(5000)], { type: 'image/jpeg' }))
      }),
    }

    const originalCreateElement = document.createElement.bind(document)
    vi.spyOn(document, 'createElement').mockImplementation((tagName: string) => {
      if (tagName === 'canvas') return mockCanvas as unknown as HTMLCanvasElement
      return originalCreateElement(tagName)
    })

    const input = new File([new Uint8Array([1, 2, 3])], 'huge.jpg', { type: 'image/jpeg' })
    let caught: unknown
    try {
      await preprocessImageFile(input, { maxImageBytes: 1024 })
    } catch (error) {
      caught = error
    }

    expect(caught).toBeInstanceOf(ImagePreprocessingError)
    expect((caught as ImagePreprocessingError).code).toBe('file_too_large')
    expect(closeSpy).toHaveBeenCalledTimes(1)
  })

  it('rejects corrupt/undecodable files and revokes fallback object URLs', async () => {
    vi.stubGlobal('createImageBitmap', vi.fn().mockRejectedValue(new Error('Invalid image')))
    const createObjectUrlSpy = vi.fn().mockReturnValue('blob:mock-url')
    const revokeObjectUrlSpy = vi.fn()
    vi.stubGlobal('URL', {
      createObjectURL: createObjectUrlSpy,
      revokeObjectURL: revokeObjectUrlSpy,
    })

    class FailingImage {
      onload: (() => void) | null = null
      onerror: (() => void) | null = null
      set src(_value: string) {
        queueMicrotask(() => this.onerror?.())
      }
    }
    vi.stubGlobal('Image', FailingImage)

    const corrupt = new File([new Uint8Array([0, 0, 0])], 'corrupt.jpg', { type: 'image/jpeg' })
    await expect(preprocessImageFile(corrupt)).rejects.toMatchObject({
      code: 'invalid_image',
    })
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:mock-url')
  })

  it('fills white background and redraws when WebP encoding falls back to JPEG', async () => {
    const closeSpy = vi.fn()
    vi.stubGlobal('createImageBitmap', vi.fn().mockResolvedValue({
      width: 1000,
      height: 800,
      close: closeSpy,
    }))

    const fillRectSpy = vi.fn()
    const drawImageSpy = vi.fn()
    const mockContext = {
      fillStyle: '',
      fillRect: fillRectSpy,
      save: vi.fn(),
      translate: vi.fn(),
      rotate: vi.fn(),
      drawImage: drawImageSpy,
      restore: vi.fn(),
    }

    const mockCanvas = {
      width: 0,
      height: 0,
      getContext: vi.fn().mockReturnValue(mockContext),
      toBlob: vi.fn((callback: BlobCallback, type?: string) => {
        if (type === 'image/webp') {
          // Simulate browser without WebP encoding support falling back to image/png
          callback(new Blob([new Uint8Array(256)], { type: 'image/png' }))
          return
        }
        callback(new Blob([new Uint8Array(256)], { type: 'image/jpeg' }))
      }),
    }

    const originalCreateElement = document.createElement.bind(document)
    vi.spyOn(document, 'createElement').mockImplementation((tagName: string) => {
      if (tagName === 'canvas') return mockCanvas as unknown as HTMLCanvasElement
      return originalCreateElement(tagName)
    })

    const input = new File([new Uint8Array([1, 2, 3])], 'transparent.png', { type: 'image/png' })
    const result = await preprocessImageFile(input, {
      preferredMimeType: 'image/webp',
    })

    expect(result.mimeType).toBe('image/jpeg')
    expect(result.fileName).toBe('transparent.jpg')
    expect(mockContext.fillStyle).toBe('#FFFFFF')
    expect(fillRectSpy).toHaveBeenCalledTimes(1)
    expect(fillRectSpy).toHaveBeenCalledWith(0, 0, 1000, 800)
    expect(drawImageSpy).toHaveBeenCalledTimes(2)
    expect(closeSpy).toHaveBeenCalledTimes(1)
  })
})

describe('renderRotatedPreviewBlobUrl', () => {
  it('returns null when rotation is 0 or sourceUrl is empty', async () => {
    expect(await renderRotatedPreviewBlobUrl('blob:source', 0)).toBeNull()
    expect(await renderRotatedPreviewBlobUrl('', 90)).toBeNull()
  })

  it('draws a 90-degree rotated image onto a canvas with swapped output dimensions and returns an object URL', async () => {
    const rotateSpy = vi.fn()
    const drawImageSpy = vi.fn()
    const mockContext = {
      fillStyle: '',
      fillRect: vi.fn(),
      save: vi.fn(),
      translate: vi.fn(),
      rotate: rotateSpy,
      drawImage: drawImageSpy,
      restore: vi.fn(),
    }

    const mockCanvas = {
      width: 0,
      height: 0,
      getContext: vi.fn().mockReturnValue(mockContext),
      toBlob: vi.fn((callback: BlobCallback) => {
        callback(new Blob([new Uint8Array(128)], { type: 'image/jpeg' }))
      }),
    }

    const originalCreateElement = document.createElement.bind(document)
    vi.spyOn(document, 'createElement').mockImplementation((tagName: string) => {
      if (tagName === 'canvas') return mockCanvas as unknown as HTMLCanvasElement
      return originalCreateElement(tagName)
    })

    class MockImage {
      naturalWidth = 1200
      naturalHeight = 800
      width = 1200
      height = 800
      onload: (() => void) | null = null
      onerror: (() => void) | null = null
      set src(_value: string) {
        queueMicrotask(() => this.onload?.())
      }
    }

    vi.stubGlobal('Image', MockImage)
    const createUrlSpy = vi.fn(() => 'blob:oriented-preview')
    vi.stubGlobal('URL', {
      createObjectURL: createUrlSpy,
      revokeObjectURL: vi.fn(),
    })

    const url = await renderRotatedPreviewBlobUrl('blob:source', 90)
    expect(url).toBe('blob:oriented-preview')
    expect(mockCanvas.width).toBe(800)
    expect(mockCanvas.height).toBe(1200)
    expect(rotateSpy).toHaveBeenCalledWith(Math.PI / 2)
    expect(drawImageSpy).toHaveBeenCalledTimes(1)
    expect(createUrlSpy).toHaveBeenCalledTimes(1)
  })
})

