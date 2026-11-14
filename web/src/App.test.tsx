import { renderToStaticMarkup } from 'react-dom/server'
import { describe, expect, it } from 'vitest'
import App from './App'

describe('App', () => {
  it('renders the platform heading', () => {
    const markup = renderToStaticMarkup(<App />)

    expect(markup).toMatch(/<h1[^>]*>Personal Learning &amp; Retention Platform<\/h1>/)
  })
})
