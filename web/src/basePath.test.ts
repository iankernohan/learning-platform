import { describe, expect, it } from 'vitest'
import { resolveBasePath } from './basePath'

describe('resolveBasePath', () => {
  it('defaults to / when unset, blank, or root', () => {
    expect(resolveBasePath(undefined)).toBe('/')
    expect(resolveBasePath('')).toBe('/')
    expect(resolveBasePath('   ')).toBe('/')
    expect(resolveBasePath('/')).toBe('/')
    expect(resolveBasePath('  /  ')).toBe('/')
  })

  it('normalizes subpath values to have single leading and trailing slashes', () => {
    expect(resolveBasePath('/learning-platform/')).toBe('/learning-platform/')
    expect(resolveBasePath('/learning-platform')).toBe('/learning-platform/')
    expect(resolveBasePath('learning-platform')).toBe('/learning-platform/')
    expect(resolveBasePath('learning-platform/')).toBe('/learning-platform/')
    expect(resolveBasePath('  /org/learning-platform  ')).toBe('/org/learning-platform/')
  })

  it.each([
    '//',
    '///',
    '//evil.example.test/learning-platform/',
    'https://iankernohan.github.io/learning-platform/',
    'http://localhost:5173/',
    'javascript:alert(1)',
    '/learning-platform/?foo=bar',
    '/learning-platform/#section',
    '/learning-platform//nested/',
    '/learning-platform/../other/',
    './',
    '../learning-platform/',
    '/learning platform/',
    '/learning\\platform/',
  ])('rejects invalid base path %s', (invalidPath) => {
    expect(() => resolveBasePath(invalidPath)).toThrow(/VITE_BASE_PATH/)
  })
})
