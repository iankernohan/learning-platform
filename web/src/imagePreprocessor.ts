export const DEFAULT_MAX_LONG_EDGE_PX = 2048
export const DEFAULT_IMAGE_QUALITY = 0.85
export const DEFAULT_MAX_IMAGE_BYTES = 4 * 1024 * 1024

export type RotationDegrees = 0 | 90 | 180 | 270
export type OutputImageMimeType = 'image/jpeg' | 'image/webp'

export interface PreprocessImageOptions {
  rotationDegrees?: number
  maxLongEdgePx?: number
  maxImageBytes?: number
  quality?: number
  preferredMimeType?: OutputImageMimeType
  allowedMimeTypes?: readonly string[]
}

export interface PreprocessedImage {
  blob: Blob
  fileName: string
  mimeType: string
  width: number
  height: number
  originalWidth: number
  originalHeight: number
}

export type ImagePreprocessingErrorCode =
  | 'unsupported_file'
  | 'invalid_image'
  | 'file_too_large'
  | 'encoding_failed'

export class ImagePreprocessingError extends Error {
  readonly code: ImagePreprocessingErrorCode

  constructor(code: ImagePreprocessingErrorCode, message: string) {
    super(message)
    this.name = 'ImagePreprocessingError'
    this.code = code
  }
}

export function normalizeRotationDegrees(degrees = 0): RotationDegrees {
  const normalized = ((Math.round(degrees / 90) * 90) % 360 + 360) % 360
  if (normalized === 90 || normalized === 180 || normalized === 270) {
    return normalized
  }
  return 0
}

export function calculatePreprocessedDimensions(
  sourceWidth: number,
  sourceHeight: number,
  maxLongEdgePx = DEFAULT_MAX_LONG_EDGE_PX,
  rotationDegrees = 0,
): {
  drawWidth: number
  drawHeight: number
  outputWidth: number
  outputHeight: number
  rotation: RotationDegrees
} {
  if (!Number.isFinite(sourceWidth) || !Number.isFinite(sourceHeight) || sourceWidth <= 0 || sourceHeight <= 0) {
    throw new ImagePreprocessingError('invalid_image', 'The selected image has invalid dimensions.')
  }
  if (!Number.isFinite(maxLongEdgePx) || maxLongEdgePx < 1) {
    throw new ImagePreprocessingError('invalid_image', 'Maximum image dimension must be positive.')
  }

  const longestEdge = Math.max(sourceWidth, sourceHeight)
  const scale = longestEdge > maxLongEdgePx ? maxLongEdgePx / longestEdge : 1
  const drawWidth = Math.max(1, Math.round(sourceWidth * scale))
  const drawHeight = Math.max(1, Math.round(sourceHeight * scale))
  const rotation = normalizeRotationDegrees(rotationDegrees)
  const swapsAxes = rotation === 90 || rotation === 270

  return {
    drawWidth,
    drawHeight,
    outputWidth: swapsAxes ? drawHeight : drawWidth,
    outputHeight: swapsAxes ? drawWidth : drawHeight,
    rotation,
  }
}

const KNOWN_IMAGE_EXTENSIONS = /\.(jpe?g|png|webp|gif|bmp|heic|heif|avif)$/i

export function isSupportedImageFile(file: Pick<File, 'name' | 'type' | 'size'>): boolean {
  if (file.size <= 0) return false
  if (file.type) {
    return file.type.toLowerCase().startsWith('image/')
  }
  return KNOWN_IMAGE_EXTENSIONS.test(file.name)
}

interface DecodedImage {
  source: CanvasImageSource
  width: number
  height: number
  release: () => void
}

async function decodeImage(file: Blob): Promise<DecodedImage> {
  if (typeof createImageBitmap === 'function') {
    try {
      const bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' })
      return {
        source: bitmap,
        width: bitmap.width,
        height: bitmap.height,
        release: () => bitmap.close(),
      }
    } catch {
      // Fall back to createImageBitmap without options or HTMLImageElement below.
    }

    try {
      const bitmap = await createImageBitmap(file)
      return {
        source: bitmap,
        width: bitmap.width,
        height: bitmap.height,
        release: () => bitmap.close(),
      }
    } catch {
      // Fall back to HTMLImageElement below.
    }
  }

  if (typeof Image === 'undefined' || typeof URL.createObjectURL !== 'function') {
    throw new ImagePreprocessingError('invalid_image', 'This browser cannot decode the selected image.')
  }

  const objectUrl = URL.createObjectURL(file)
  try {
    const img = await new Promise<HTMLImageElement>((resolve, reject) => {
      const element = new Image()
      element.onload = () => resolve(element)
      element.onerror = () => reject(new ImagePreprocessingError('invalid_image', 'The selected file is corrupt or not a supported image.'))
      element.src = objectUrl
    })

    return {
      source: img,
      width: img.naturalWidth || img.width,
      height: img.naturalHeight || img.height,
      release: () => URL.revokeObjectURL(objectUrl),
    }
  } catch (error) {
    URL.revokeObjectURL(objectUrl)
    if (error instanceof ImagePreprocessingError) throw error
    throw new ImagePreprocessingError('invalid_image', 'The selected file is corrupt or not a supported image.')
  }
}

function canvasToBlob(
  canvas: HTMLCanvasElement,
  mimeType: string,
  quality: number,
): Promise<Blob | null> {
  return new Promise((resolve) => {
    canvas.toBlob((blob) => resolve(blob), mimeType, quality)
  })
}

function replaceFileExtension(fileName: string, mimeType: string): string {
  const ext = mimeType === 'image/webp' ? '.webp' : '.jpg'
  const stripped = fileName.replace(/\.[^.]+$/, '')
  return `${stripped || 'page'}${ext}`
}

export async function preprocessImageFile(
  file: File,
  options: PreprocessImageOptions = {},
): Promise<PreprocessedImage> {
  if (!isSupportedImageFile(file)) {
    throw new ImagePreprocessingError(
      'unsupported_file',
      `Unsupported or empty image file "${file.name}". Select a JPEG, PNG, or WebP photo.`,
    )
  }

  const maxLongEdgePx = options.maxLongEdgePx ?? DEFAULT_MAX_LONG_EDGE_PX
  const maxImageBytes = options.maxImageBytes ?? DEFAULT_MAX_IMAGE_BYTES
  const quality = options.quality ?? DEFAULT_IMAGE_QUALITY
  const allowedMimeTypes = options.allowedMimeTypes ?? ['image/jpeg', 'image/png', 'image/webp']
  const preferredMimeType: OutputImageMimeType =
    options.preferredMimeType === 'image/webp' && allowedMimeTypes.includes('image/webp')
      ? 'image/webp'
      : 'image/jpeg'

  const decoded = await decodeImage(file)
  try {
    const { drawWidth, drawHeight, outputWidth, outputHeight, rotation } =
      calculatePreprocessedDimensions(
        decoded.width,
        decoded.height,
        maxLongEdgePx,
        options.rotationDegrees ?? 0,
      )

    const canvas = document.createElement('canvas')
    canvas.width = outputWidth
    canvas.height = outputHeight
    const context = canvas.getContext('2d')
    if (!context) {
      throw new ImagePreprocessingError('encoding_failed', 'Browser 2D canvas is unavailable for image preprocessing.')
    }

    const drawToCanvas = (fillWhiteBackground: boolean) => {
      if (fillWhiteBackground) {
        context.fillStyle = '#FFFFFF'
        context.fillRect(0, 0, outputWidth, outputHeight)
      }

      context.save()
      context.translate(outputWidth / 2, outputHeight / 2)
      if (rotation !== 0) {
        context.rotate((rotation * Math.PI) / 180)
      }
      context.drawImage(decoded.source, -drawWidth / 2, -drawHeight / 2, drawWidth, drawHeight)
      context.restore()
    }

    drawToCanvas(preferredMimeType === 'image/jpeg')

    let outputMime: string = preferredMimeType
    let blob = await canvasToBlob(canvas, outputMime, quality)
    if (!blob || (outputMime === 'image/webp' && blob.type !== 'image/webp')) {
      if (preferredMimeType !== 'image/jpeg') {
        drawToCanvas(true)
      }
      outputMime = 'image/jpeg'
      blob = await canvasToBlob(canvas, outputMime, quality)
    }

    if (!blob || blob.size <= 0) {
      throw new ImagePreprocessingError('encoding_failed', `Could not encode "${file.name}" for upload.`)
    }

    if (!allowedMimeTypes.includes(blob.type || outputMime)) {
      throw new ImagePreprocessingError(
        'unsupported_file',
        `Encoded format "${blob.type || outputMime}" is not accepted by the server.`,
      )
    }

    if (blob.size > maxImageBytes) {
      const lowerQualityBlob = await canvasToBlob(canvas, outputMime, Math.min(quality, 0.7))
      if (lowerQualityBlob && lowerQualityBlob.size > 0 && lowerQualityBlob.size <= maxImageBytes) {
        blob = lowerQualityBlob
      } else {
        throw new ImagePreprocessingError(
          'file_too_large',
          `"${file.name}" is still too large after compression (${Math.ceil(blob.size / 1024)} KB; limit ${Math.floor(maxImageBytes / 1024)} KB).`,
        )
      }
    }

    return {
      blob,
      fileName: replaceFileExtension(file.name, outputMime),
      mimeType: blob.type || outputMime,
      width: outputWidth,
      height: outputHeight,
      originalWidth: decoded.width,
      originalHeight: decoded.height,
    }
  } finally {
    decoded.release()
  }
}

/**
 * Renders a rotated preview onto an already-oriented in-memory canvas and returns
 * an ephemeral object URL so zoomed rotated photos pan without CSS transform clipping.
 * Callers must revoke the returned object URL via URL.revokeObjectURL when done.
 */
export async function renderRotatedPreviewBlobUrl(
  sourceUrl: string,
  rotationDegrees: RotationDegrees,
  maxLongEdgePx = DEFAULT_MAX_LONG_EDGE_PX,
): Promise<string | null> {
  const rotation = normalizeRotationDegrees(rotationDegrees)
  if (!sourceUrl || rotation === 0) return null
  if (
    typeof document === 'undefined' ||
    typeof Image === 'undefined' ||
    typeof URL.createObjectURL !== 'function'
  ) {
    return null
  }

  try {
    const img = await new Promise<HTMLImageElement>((resolve, reject) => {
      const element = new Image()
      element.onload = () => resolve(element)
      element.onerror = () => reject(new Error('Failed to load preview image.'))
      element.src = sourceUrl
    })

    const sourceWidth = img.naturalWidth || img.width
    const sourceHeight = img.naturalHeight || img.height
    if (!Number.isFinite(sourceWidth) || !Number.isFinite(sourceHeight) || sourceWidth <= 0 || sourceHeight <= 0) {
      return null
    }

    const { drawWidth, drawHeight, outputWidth, outputHeight } = calculatePreprocessedDimensions(
      sourceWidth,
      sourceHeight,
      maxLongEdgePx,
      rotation,
    )

    const canvas = document.createElement('canvas')
    canvas.width = outputWidth
    canvas.height = outputHeight
    const context = canvas.getContext('2d')
    if (!context) return null

    context.fillStyle = '#FFFFFF'
    context.fillRect(0, 0, outputWidth, outputHeight)
    context.save()
    context.translate(outputWidth / 2, outputHeight / 2)
    context.rotate((rotation * Math.PI) / 180)
    context.drawImage(img, -drawWidth / 2, -drawHeight / 2, drawWidth, drawHeight)
    context.restore()

    const blob = await canvasToBlob(canvas, 'image/jpeg', 0.9)
    if (!blob || blob.size <= 0) return null
    return URL.createObjectURL(blob)
  } catch {
    return null
  }
}

