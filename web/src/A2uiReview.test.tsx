// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { A2uiReview } from './A2uiReview'
import { validateA2uiReview } from './a2uiReviewProtocol'
import type { A2uiReviewSurface } from './a2uiReviewProtocol'

const catalogId = 'https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json'

function message() {
  return [{
    version: '1.0',
    createSurface: {
      surfaceId: 'review-session-1',
      catalogId,
      components: [
        { id: 'root', component: 'Card', child: 'layout' },
        { id: 'layout', component: 'Column', children: ['question', 'untrustedText', 'answer', 'submit', 'rating', 'ratingPicker', 'confirm'] },
        { id: 'question', component: 'Text', text: 'What does a neural network learn?' },
        { id: 'untrustedText', component: 'Text', text: '<img src=x onerror=alert(1)>' },
        { id: 'answer', component: 'TextField', label: 'Your answer', value: { '@path': '/answer' }, variant: 'longText' },
        { id: 'submitLabel', component: 'Text', text: 'Submit answer' },
        { id: 'submit', component: 'Button', child: 'submitLabel', variant: 'primary', action: { event: { name: 'submitAnswer' } } },
        { id: 'rating', component: 'Text', text: 'Confirm or change your recall rating' },
        {
          id: 'ratingPicker',
          component: 'ChoicePicker',
          label: 'Final rating',
          variant: 'mutuallyExclusive',
          options: ['Again', 'Hard', 'Good', 'Easy'].map((value) => ({ label: value, value })),
          value: { '@path': '/rating' },
        },
        { id: 'confirmLabel', component: 'Text', text: 'Confirm rating' },
        { id: 'confirm', component: 'Button', child: 'confirmLabel', variant: 'primary', action: { event: { name: 'confirmRating' } } },
      ],
      dataModel: { answer: '', rating: ['Good'] },
    },
  }]
}

function mutableMessage() {
  return structuredClone(message()) as unknown as {
    version: string
    createSurface: { components: Record<string, unknown>[] }
  }[]
}

afterEach(cleanup)

describe('A2UI review catalog', () => {
  it('renders only allowlisted MUI components and maps actions to review callbacks', () => {
    const surface = validateA2uiReview(message())
    const submit = vi.fn()
    const confirm = vi.fn()
    expect(surface).not.toBeNull()
    render(
      <A2uiReview
        surface={surface as A2uiReviewSurface}
        disabled={false}
        onSubmitAnswer={submit}
        onConfirmRating={confirm}
      />,
    )

    expect(screen.getByText('What does a neural network learn?')).toBeTruthy()
    expect(screen.getByText('<img src=x onerror=alert(1)>')).toBeTruthy()
    expect(document.querySelector('img')).toBeNull()
    fireEvent.change(screen.getByLabelText('Your answer'), { target: { value: 'A saved answer' } })
    fireEvent.click(screen.getByRole('button', { name: 'Submit answer' }))
    fireEvent.click(screen.getByLabelText('Hard'))
    fireEvent.click(screen.getByRole('button', { name: 'Confirm rating' }))

    expect(submit).toHaveBeenCalledWith('A saved answer')
    expect(confirm).toHaveBeenCalledWith('Hard')
  })

  it('rejects unsupported protocol versions, component properties, components, and actions', () => {
    const unsupportedVersion = mutableMessage()
    unsupportedVersion[0].version = '2.0'
    expect(validateA2uiReview(unsupportedVersion)).toBeNull()

    const unsupportedProperty = mutableMessage()
    unsupportedProperty[0].createSurface.components[2].style = 'display:none'
    expect(validateA2uiReview(unsupportedProperty)).toBeNull()

    const unsupportedComponent = mutableMessage()
    unsupportedComponent[0].createSurface.components[2].component = 'Script'
    expect(validateA2uiReview(unsupportedComponent)).toBeNull()

    const unsupportedAction = mutableMessage()
    unsupportedAction[0].createSurface.components[6].action = {
      event: { name: 'submitAnswer', context: { command: 'arbitrary' } },
    }
    expect(validateA2uiReview(unsupportedAction)).toBeNull()
  })
})
