import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { handlePreloadError } from './preloadReload'

describe('handlePreloadError', () => {
  beforeEach(() => {
    sessionStorage.clear()
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-30T10:00:00Z'))
  })

  afterEach(() => {
    vi.useRealTimers()
    vi.restoreAllMocks()
  })

  it('reloads on the first error and keeps the browser from throwing it', () => {
    const reload = vi.fn()
    const event = new Event('vite:preloadError', { cancelable: true })

    handlePreloadError(event, reload)

    expect(reload).toHaveBeenCalledTimes(1)
    expect(event.defaultPrevented).toBe(true)
  })

  it('does not reload again within a minute and lets the error show', () => {
    const reload = vi.fn()
    handlePreloadError(new Event('vite:preloadError', { cancelable: true }), reload)
    vi.advanceTimersByTime(30_000)
    const second = new Event('vite:preloadError', { cancelable: true })

    handlePreloadError(second, reload)

    expect(reload).toHaveBeenCalledTimes(1)
    expect(second.defaultPrevented).toBe(false)
  })

  it('reloads again after a minute', () => {
    const reload = vi.fn()
    handlePreloadError(new Event('vite:preloadError', { cancelable: true }), reload)
    vi.advanceTimersByTime(61_000)

    handlePreloadError(new Event('vite:preloadError', { cancelable: true }), reload)

    expect(reload).toHaveBeenCalledTimes(2)
  })

  it('does not throw when the storage is blocked', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('blocked')
    })
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('blocked')
    })
    const reload = vi.fn()

    expect(() => handlePreloadError(new Event('vite:preloadError', { cancelable: true }), reload)).not.toThrow()
    expect(reload).toHaveBeenCalledTimes(1)
  })
})
