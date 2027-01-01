import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { handlePreloadError, resetPreloadReloadForTests } from './preloadReload'

const NOW = new Date('2026-12-30T10:00:00Z').getTime()

function failure() {
  return new Event('vite:preloadError', { cancelable: true })
}

function deps(overrides: Partial<Parameters<typeof handlePreloadError>[1]> = {}) {
  return {
    reload: vi.fn(),
    isOnline: () => true,
    canReach: async () => true,
    now: () => NOW,
    showFailure: vi.fn(),
    ...overrides,
  }
}

describe('handlePreloadError', () => {
  beforeEach(() => {
    sessionStorage.clear()
    window.history.replaceState(null, '')
    resetPreloadReloadForTests()
  })

  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('reloads on the first error and keeps the browser from throwing it', async () => {
    const options = deps()
    const event = failure()

    await handlePreloadError(event, options)

    expect(options.reload).toHaveBeenCalledTimes(1)
    expect(event.defaultPrevented).toBe(true)
  })

  it('does not reload again within a minute and lets the error show', async () => {
    await handlePreloadError(failure(), deps())
    resetPreloadReloadForTests()
    const options = deps({ now: () => NOW + 30_000 })
    const second = failure()

    await handlePreloadError(second, options)

    expect(options.reload).not.toHaveBeenCalled()
    expect(second.defaultPrevented).toBe(false)
  })

  it('reloads again after a minute', async () => {
    await handlePreloadError(failure(), deps())
    resetPreloadReloadForTests()
    const options = deps({ now: () => NOW + 61_000 })

    await handlePreloadError(failure(), options)

    expect(options.reload).toHaveBeenCalledTimes(1)
  })

  it('does not throw and does not loop on the next page load when the storage is blocked', async () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('blocked')
    })
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('blocked')
    })
    const first = deps()
    await expect(handlePreloadError(failure(), first)).resolves.toBeUndefined()
    expect(first.reload).toHaveBeenCalledTimes(1)

    resetPreloadReloadForTests()
    const afterReload = deps({ now: () => NOW + 2_000 })
    await handlePreloadError(failure(), afterReload)

    expect(afterReload.reload).not.toHaveBeenCalled()
  })

  it('keeps the page when the device is offline', async () => {
    const options = deps({ isOnline: () => false })
    const event = failure()

    await handlePreloadError(event, options)

    expect(options.reload).not.toHaveBeenCalled()
    expect(event.defaultPrevented).toBe(false)
  })

  it('keeps the page when the app address does not answer', async () => {
    const options = deps({ canReach: async () => false })

    await handlePreloadError(failure(), options)
    expect(options.showFailure).toHaveBeenCalledTimes(1)
    resetPreloadReloadForTests()
    const retry = deps({ now: () => NOW + 1_000 })
    await handlePreloadError(failure(), retry)

    expect(options.reload).not.toHaveBeenCalled()
    expect(retry.reload).toHaveBeenCalledTimes(1)
  })

  it('treats a failing reachability check as unreachable and does not stay stuck', async () => {
    const options = deps({
      canReach: async () => {
        throw new Error('network')
      },
    })

    await handlePreloadError(failure(), options)
    resetPreloadReloadForTests()
    const retry = deps({ now: () => NOW + 1_000 })
    await handlePreloadError(failure(), retry)

    expect(options.reload).not.toHaveBeenCalled()
    expect(options.showFailure).toHaveBeenCalledTimes(1)
    expect(retry.reload).toHaveBeenCalledTimes(1)
  })

  it('holds back the errors that arrive while the first reload is under way', async () => {
    let answer: (reachable: boolean) => void = () => undefined
    const options = deps({ canReach: () => new Promise<boolean>((resolve) => (answer = resolve)) })
    const first = handlePreloadError(failure(), options)
    const later = failure()

    await handlePreloadError(later, options)
    answer(true)
    await first

    expect(later.defaultPrevented).toBe(true)
    expect(options.reload).toHaveBeenCalledTimes(1)
  })
})
