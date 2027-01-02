import { renderHook } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { useScreenWakeLock } from './wakeLock'

type Sentinel = EventTarget & { release: ReturnType<typeof vi.fn> }

function makeSentinel(): Sentinel {
  const target = new EventTarget() as Sentinel
  target.release = vi.fn(() => {
    target.dispatchEvent(new Event('release'))
    return Promise.resolve()
  })
  return target
}

function setVisibility(state: 'visible' | 'hidden') {
  Object.defineProperty(document, 'visibilityState', { value: state, configurable: true })
  document.dispatchEvent(new Event('visibilitychange'))
}

describe('useScreenWakeLock', () => {
  const request = vi.fn()

  beforeEach(() => {
    request.mockReset()
    Object.defineProperty(navigator, 'wakeLock', { value: { request }, configurable: true })
    Object.defineProperty(document, 'visibilityState', { value: 'visible', configurable: true })
  })

  afterEach(() => {
    Reflect.deleteProperty(navigator, 'wakeLock')
  })

  it('asks for a screen lock on mount', async () => {
    request.mockResolvedValue(makeSentinel())
    const { unmount } = renderHook(() => useScreenWakeLock())
    await vi.waitFor(() => expect(request).toHaveBeenCalledWith('screen'))
    unmount()
  })

  it('tries again on a click after the first request was refused', async () => {
    const sentinel = makeSentinel()
    request.mockRejectedValueOnce(new Error('not allowed')).mockResolvedValue(sentinel)
    const { unmount } = renderHook(() => useScreenWakeLock())
    await vi.waitFor(() => expect(request).toHaveBeenCalledTimes(1))
    await Promise.resolve()

    document.dispatchEvent(new Event('click'))
    await vi.waitFor(() => expect(request).toHaveBeenCalledTimes(2))
    await Promise.resolve()

    document.dispatchEvent(new Event('click'))
    expect(request).toHaveBeenCalledTimes(2)
    unmount()
  })

  it('asks for a new lock when the page becomes visible again', async () => {
    const first = makeSentinel()
    request.mockResolvedValueOnce(first).mockResolvedValue(makeSentinel())
    const { unmount } = renderHook(() => useScreenWakeLock())
    await vi.waitFor(() => expect(request).toHaveBeenCalledTimes(1))
    await Promise.resolve()

    setVisibility('hidden')
    first.dispatchEvent(new Event('release'))
    setVisibility('visible')

    await vi.waitFor(() => expect(request).toHaveBeenCalledTimes(2))
    unmount()
  })

  it('asks again when the page becomes visible while a request is still open', async () => {
    let refuse: (reason: Error) => void = () => undefined
    request
      .mockReturnValueOnce(
        new Promise((_, reject) => {
          refuse = reject
        }),
      )
      .mockResolvedValue(makeSentinel())
    const { unmount } = renderHook(() => useScreenWakeLock())
    expect(request).toHaveBeenCalledTimes(1)

    setVisibility('hidden')
    setVisibility('visible')
    refuse(new Error('page was hidden'))

    await vi.waitFor(() => expect(request).toHaveBeenCalledTimes(2))
    unmount()
  })

  it('releases the lock on unmount', async () => {
    const sentinel = makeSentinel()
    request.mockResolvedValue(sentinel)
    const { unmount } = renderHook(() => useScreenWakeLock())
    await vi.waitFor(() => expect(request).toHaveBeenCalledTimes(1))
    await Promise.resolve()

    unmount()

    expect(sentinel.release).toHaveBeenCalledTimes(1)
  })

  it('releases a lock that arrives after unmount', async () => {
    const sentinel = makeSentinel()
    let grant: (lock: Sentinel) => void = () => undefined
    request.mockReturnValue(
      new Promise<Sentinel>((resolve) => {
        grant = resolve
      }),
    )
    const { unmount } = renderHook(() => useScreenWakeLock())
    unmount()

    grant(sentinel)
    await vi.waitFor(() => expect(sentinel.release).toHaveBeenCalledTimes(1))
  })

  it('does nothing and shows no error without support', () => {
    Reflect.deleteProperty(navigator, 'wakeLock')
    expect(() => renderHook(() => useScreenWakeLock()).unmount()).not.toThrow()
  })
})
