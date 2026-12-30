import { describe, expect, it } from 'vitest'
import css from './WorkoutExecutionPage.css?raw'

const selectors = [
  '.execution__sound',
  '.execution__back',
  '.sets-card__effort-option',
  '.sets-card__effort-summary',
  '.sets-card__action',
  '.target-banner__restore',
  '.target-banner__use',
  '.rest-pill button',
]

function rule(selector: string): string {
  const escaped = selector.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
  const match = new RegExp(`(?:^|\\n)${escaped}\\s*\\{([^}]*)\\}`).exec(css)
  if (!match) throw new Error(`no rule for ${selector}`)
  return match[1]
}

describe('workout screen tap targets', () => {
  it.each(selectors)('%s is at least 44 px high', (selector) => {
    const block = rule(selector)
    const height = /(?:min-)?height:\s*2\.75rem/.exec(block)
    expect(height).not.toBeNull()
  })

  it.each(['.execution__sound', '.execution__back'])('%s is at least 44 px wide', (selector) => {
    expect(rule(selector)).toMatch(/width:\s*2\.75rem/)
  })
})
