import { describe, expect, it } from 'vitest'
import tokensCss from './tokens.css?raw'

const stylesheets = import.meta.glob<string>('../**/*.css', { query: '?raw', import: 'default', eager: true })

const textTokens = ['--text', '--text-2', '--text-3', '--text-4']
const surfaceTokens = ['--bg', '--bg-elevated', '--surface', '--surface-2', '--surface-3']

function declarations(block: string) {
  return Object.fromEntries(
    [...block.matchAll(/(--[\w-]+):\s*(#[0-9a-f]{6})\s*;/gi)].map((match) => [match[1], match[2]]),
  )
}

function rootBlock(opening: RegExp) {
  const match = opening.exec(tokensCss)
  if (!match) throw new Error(`tokens.css has no block matching ${opening}`)
  const start = match.index + match[0].length
  return tokensCss.slice(start, tokensCss.indexOf('}', start))
}

function targetsOnlyDisabled(selector: string) {
  return selector
    .replace(/:not\([^()]*\)/g, '')
    .split(',')
    .every((part) => part.includes(':disabled'))
}

function luminance(hex: string) {
  const [red, green, blue] = [1, 3, 5].map((index) => {
    const channel = parseInt(hex.slice(index, index + 2), 16) / 255
    return channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4
  })
  return 0.2126 * red + 0.7152 * green + 0.0722 * blue
}

function contrast(first: string, second: string) {
  const [darker, lighter] = [luminance(first), luminance(second)].sort((a, b) => a - b)
  return (lighter + 0.05) / (darker + 0.05)
}

const base = declarations(rootBlock(/:root\s*\{/))
const moreContrast = { ...base, ...declarations(rootBlock(/\(prefers-contrast: more\)\s*\{\s*:root\s*\{/)) }
const pairs = textTokens.flatMap((text) => surfaceTokens.map((surface) => ({ text, surface })))

describe.each([
  ['default', base],
  ['more contrast', moreContrast],
])('%s text colors', (_, colors) => {
  it.each(pairs)('$text on $surface meets WCAG AA', ({ text, surface }) => {
    expect(contrast(colors[text], colors[surface])).toBeGreaterThanOrEqual(4.5)
  })
})

describe('destructive button', () => {
  it('meets WCAG AA for its label', () => {
    expect(contrast(base['--on-danger'], base['--danger-solid'])).toBeGreaterThanOrEqual(4.5)
  })
})

describe('text color usage', () => {
  it.each(textTokens)('does not dim %s when more contrast is requested', (text) => {
    expect(contrast(moreContrast[text], moreContrast['--surface-3'])).toBeGreaterThanOrEqual(
      contrast(base[text], base['--surface-3']),
    )
  })

  it('keeps --text-4 for disabled controls only', () => {
    const rules = Object.values(stylesheets).flatMap((css) => [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)])
    const selectors = rules
      .filter(([, , body]) => body.includes('var(--text-4)'))
      .map(([, selector]) => selector.trim())

    expect(selectors.length).toBeGreaterThan(0)
    expect(selectors.filter((selector) => !targetsOnlyDisabled(selector))).toEqual([])
  })
})

function mix(first: string, second: string, share: number) {
  const channels = [1, 3, 5].map((index) => {
    const one = parseInt(first.slice(index, index + 2), 16)
    const two = parseInt(second.slice(index, index + 2), 16)
    return Math.round(one * share + two * (1 - share))
  })
  return `#${channels.map((channel) => channel.toString(16).padStart(2, '0')).join('')}`
}

describe('target banner labels', () => {
  it.each(['--emerald', '--orange', '--blue', '--text-3'])('the label tinted by %s meets WCAG AA', (tone) => {
    for (const surface of ['--bg', '--surface', '--surface-2']) {
      const banner = mix(base[tone], base[surface], 0.14)
      const chip = mix(base[tone], banner, 0.2)
      const text = mix(base[tone], base['--text'], 0.5)
      expect(contrast(text, chip)).toBeGreaterThanOrEqual(4.5)
    }
  })
})
