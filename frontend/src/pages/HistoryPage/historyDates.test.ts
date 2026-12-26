import { afterEach, describe, expect, it, vi } from 'vitest'
import { sessionDate } from './historyDates'

const formatter = { format: () => 'Thu, Dec 24' } as unknown as Intl.DateTimeFormat
const started = '2026-12-24T18:00:00Z'

describe('sessionDate', () => {
  it.each([
    [45, 'Thu, Dec 24 · 45 sec'],
    [54 * 60, 'Thu, Dec 24 · 54 min'],
    [150 * 60, 'Thu, Dec 24 · 2 h 30 min'],
    [null, 'Thu, Dec 24'],
  ])('prints %s seconds as %s', (seconds, expected) => {
    expect(sessionDate(started, seconds, formatter)).toBe(expected)
  })
})

describe('date language', () => {
  afterEach(() => {
    vi.restoreAllMocks()
    vi.resetModules()
  })

  it('never leaves the language to the browser', async () => {
    const spy = vi.spyOn(Intl, 'DateTimeFormat')
    vi.resetModules()
    await import('./historyDates')
    await import('./HistoryCalendar')

    expect(spy).toHaveBeenCalled()
    expect(spy.mock.calls.every(([locale]) => locale === 'en-US')).toBe(true)
  }, 30_000)
})
