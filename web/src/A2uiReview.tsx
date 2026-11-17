import { useState } from 'react'
import type { ReactNode } from 'react'
import {
  Button,
  Card,
  CardContent,
  FormControl,
  FormControlLabel,
  FormLabel,
  Radio,
  RadioGroup,
  Stack,
  TextField,
  Typography,
} from '@mui/material'
import type { ReviewRating } from './reviewSessions'
import type { A2uiReviewSurface } from './a2uiReviewProtocol'

const ratings: ReviewRating[] = ['Again', 'Hard', 'Good', 'Easy']

interface ReviewModel {
  answer: string
  rating: ReviewRating[]
}

export function A2uiReview({
  surface,
  disabled,
  onSubmitAnswer,
  onConfirmRating,
}: {
  surface: A2uiReviewSurface
  disabled: boolean
  onSubmitAnswer: (answer: string) => void
  onConfirmRating: (rating: ReviewRating) => void
}) {
  const [model, setModel] = useState<ReviewModel>(surface.createSurface.dataModel)

  const components = new Map(surface.createSurface.components.map((component) => [component.id, component]))

  function renderComponent(id: string): ReactNode {
    const component = components.get(id)
    if (!component) return null

    switch (component.component) {
      case 'Card':
        return <Card variant="outlined"><CardContent>{renderComponent(component.child as string)}</CardContent></Card>
      case 'Column':
        return <Stack spacing={2}>
          {(component.children as string[]).map((child) =>
            <div key={child}>{renderComponent(child)}</div>)}
        </Stack>
      case 'Text':
        return <Typography
          variant={component.variant === 'caption' ? 'caption' : 'body1'}
          sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}
        >{component.text as string}</Typography>
      case 'TextField':
        return <TextField
          label={component.label as string}
          multiline
          minRows={3}
          disabled={disabled}
          value={model.answer}
          onChange={(event) => setModel((previous) => ({ ...previous, answer: event.target.value }))}
        />
      case 'ChoicePicker':
        return <FormControl>
          <FormLabel>{component.label as string}</FormLabel>
          <RadioGroup
            row
            aria-label={component.label as string}
            value={model.rating[0] ?? ''}
            onChange={(event) => {
              const nextRating = event.target.value
              if (ratings.includes(nextRating as ReviewRating)) {
                setModel((previous) => ({ ...previous, rating: [nextRating as ReviewRating] }))
              }
            }}
          >
            {(component.options as { label: string; value: ReviewRating }[]).map((option) => (
              <FormControlLabel
                key={option.value}
                value={option.value}
                control={<Radio disabled={disabled} />}
                label={option.label}
              />
            ))}
          </RadioGroup>
        </FormControl>
      case 'Button': {
        const action = (component.action as { event: { name: string } }).event.name
        const buttonChild = components.get(component.child as string)
        const label = buttonChild?.component === 'Text' ? buttonChild.text as string : ''
        return <Button
          variant="contained"
          disabled={disabled || (action === 'submitAnswer' && !model.answer.trim()) ||
            (action === 'confirmRating' && !model.rating[0])}
          onClick={() => {
            if (action === 'submitAnswer') onSubmitAnswer(model.answer)
            if (action === 'confirmRating' && model.rating[0]) onConfirmRating(model.rating[0])
          }}
        >{label}</Button>
      }
      default:
        return null
    }
  }

  return <>{renderComponent('root')}</>
}
