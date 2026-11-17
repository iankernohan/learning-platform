import type { ReviewRating } from './reviewSessions'

const catalogId = 'https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json'
const ratings: ReviewRating[] = ['Again', 'Hard', 'Good', 'Easy']
const componentProperties: Record<string, string[]> = {
  Card: ['id', 'component', 'child'],
  Column: ['id', 'component', 'children'],
  Text: ['id', 'component', 'text', 'variant'],
  TextField: ['id', 'component', 'label', 'value', 'variant'],
  ChoicePicker: ['id', 'component', 'label', 'variant', 'options', 'value'],
  Button: ['id', 'component', 'child', 'variant', 'action'],
}

type JsonObject = Record<string, unknown>
type Component = JsonObject & { id: string; component: string }

export interface A2uiReviewSurface {
  version: '1.0'
  createSurface: {
    surfaceId: string
    catalogId: typeof catalogId
    components: Component[]
    dataModel: { answer: string; rating: ReviewRating[] }
  }
}

function isObject(value: unknown): value is JsonObject {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function hasOnlyKeys(value: JsonObject, allowed: string[]) {
  return Object.keys(value).every((key) => allowed.includes(key))
}

function isRating(value: unknown): value is ReviewRating {
  return typeof value === 'string' && ratings.includes(value as ReviewRating)
}

function validComponent(value: unknown): value is Component {
  if (!isObject(value) ||
      typeof value.id !== 'string' ||
      !value.id ||
      value.id.length > 64 ||
      typeof value.component !== 'string' ||
      !componentProperties[value.component] ||
      !hasOnlyKeys(value, componentProperties[value.component])) return false

  switch (value.component) {
    case 'Card':
      return typeof value.child === 'string'
    case 'Column':
      return Array.isArray(value.children) &&
        value.children.length > 0 &&
        value.children.every((child) => typeof child === 'string')
    case 'Text':
      return typeof value.text === 'string' &&
        value.text.length <= 50_000 &&
        (value.variant === undefined || value.variant === 'body' || value.variant === 'caption')
    case 'TextField':
      return typeof value.label === 'string' &&
        value.variant === 'longText' &&
        isObject(value.value) &&
        hasOnlyKeys(value.value, ['@path']) &&
        value.value['@path'] === '/answer'
    case 'ChoicePicker':
      return typeof value.label === 'string' &&
        value.variant === 'mutuallyExclusive' &&
        isObject(value.value) &&
        hasOnlyKeys(value.value, ['@path']) &&
        value.value['@path'] === '/rating' &&
        Array.isArray(value.options) &&
        value.options.length === ratings.length &&
        value.options.every((option, index) =>
          isObject(option) &&
          hasOnlyKeys(option, ['label', 'value']) &&
          option.label === ratings[index] &&
          option.value === ratings[index])
    case 'Button':
      return typeof value.child === 'string' &&
        value.variant === 'primary' &&
        isObject(value.action) &&
        hasOnlyKeys(value.action, ['event']) &&
        isObject(value.action.event) &&
        hasOnlyKeys(value.action.event, ['name']) &&
        (value.action.event.name === 'submitAnswer' ||
          value.action.event.name === 'confirmRating')
    default:
      return false
  }
}

export function validateA2uiReview(value: unknown): A2uiReviewSurface | null {
  if (!Array.isArray(value) || value.length !== 1) return null
  const message = value[0]
  if (!isObject(message) ||
      !hasOnlyKeys(message, ['version', 'createSurface']) ||
      Object.keys(message).length !== 2 ||
      message.version !== '1.0' ||
      !isObject(message.createSurface)) return null

  const surface = message.createSurface
  if (!hasOnlyKeys(surface, ['surfaceId', 'catalogId', 'components', 'dataModel']) ||
      Object.keys(surface).length !== 4 ||
      typeof surface.surfaceId !== 'string' ||
      !surface.surfaceId ||
      surface.catalogId !== catalogId ||
      !Array.isArray(surface.components) ||
      surface.components.length < 1 ||
      surface.components.length > 64 ||
      !isObject(surface.dataModel) ||
      !hasOnlyKeys(surface.dataModel, ['answer', 'rating']) ||
      Object.keys(surface.dataModel).length !== 2 ||
      typeof surface.dataModel.answer !== 'string' ||
      surface.dataModel.answer.length > 10_000 ||
      !Array.isArray(surface.dataModel.rating) ||
      surface.dataModel.rating.length !== 1 ||
      !isRating(surface.dataModel.rating[0])) return null

  const components: Component[] = []
  const nodes = new Map<string, Component>()
  for (const candidate of surface.components) {
    if (!validComponent(candidate) || nodes.has(candidate.id)) return null
    components.push(candidate)
    nodes.set(candidate.id, candidate)
  }
  if (nodes.get('root')?.component !== 'Card') return null

  const childCounts = new Map(components.map((component) => [component.id, 0]))
  const childrenOf = (component: Component): string[] => {
    if (component.component === 'Card' || component.component === 'Button') {
      return [component.child as string]
    }
    return component.component === 'Column' ? component.children as string[] : []
  }
  for (const component of components) {
    for (const child of childrenOf(component)) {
      if (!childCounts.has(child)) return null
      childCounts.set(child, (childCounts.get(child) ?? 0) + 1)
    }
  }
  if (Array.from(childCounts).some(([id, count]) => count !== (id === 'root' ? 0 : 1))) return null

  const visited = new Set<string>()
  const visit = (id: string): boolean => {
    if (visited.has(id)) return false
    visited.add(id)
    const component = nodes.get(id)
    return Boolean(component && childrenOf(component).every(visit))
  }
  if (!visit('root') || visited.size !== components.length) return null

  return value[0] as A2uiReviewSurface
}
