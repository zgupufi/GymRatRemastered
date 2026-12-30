import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

const contexts: { state: string; resume: ReturnType<typeof vi.fn>; tones: number }[] = []
class FakeAudioContext {
  state = 'running'
  currentTime = 0
  destination = {}
  tones = 0
  resume = vi.fn(() => {
    this.state = 'running'
    return Promise.resolve()
  })
  suspend = vi.fn(() => {
    this.state = 'suspended'
    return Promise.resolve()
  })
  constructor() {
    contexts.push(this)
  }
  createOscillator() {
    this.tones += 1
    return { frequency: { value: 0 }, connect: vi.fn(), start: vi.fn(), stop: vi.fn() }
  }
  createGain() {
    return { gain: { setValueAtTime: vi.fn(), exponentialRampToValueAtTime: vi.fn() }, connect: vi.fn() }
  }
}

describe('rest end on a phone', () => {
  beforeEach(() => {
    vi.resetModules()
    contexts.length = 0
    localStorage.clear()
    vi.useFakeTimers()
    vi.stubGlobal('AudioContext', FakeAudioContext)
  })
  afterEach(() => {
    vi.useRealTimers()
    vi.unstubAllGlobals()
  })

  it('wakes an interrupted audio context when the next rest starts', async () => {
    const { prepareRestSignal } = await import('./restSignal')
    prepareRestSignal()
    contexts[0].state = 'interrupted'
    prepareRestSignal()
    expect(contexts[0].resume).toHaveBeenCalledTimes(1)
  })

  it('does not plan a tone on a paused audio context', async () => {
    const { signalRestOver } = await import('./restSignal')
    signalRestOver(true)
    contexts[0].state = 'interrupted'
    contexts[0].resume.mockImplementation(() => new Promise(() => undefined))
    signalRestOver(true)
    expect(contexts[0].tones).toBe(2)
  })

  it('does not beep when the rest ended ten minutes ago', async () => {
    const { useRestTimer } = await import('../hooks/useRestTimer')
    const { result, unmount } = renderHook(() => useRestTimer())
    act(() => result.current.start(90))
    vi.setSystemTime(Date.now() + 690_000)
    act(() => {
      document.dispatchEvent(new Event('visibilitychange'))
    })
    expect(result.current.finished).toBe(true)
    expect(contexts[0].tones).toBe(0)
    unmount()
  })

  it('keeps the rest running after the workout screen is left', async () => {
    const { useRestTimer } = await import('../hooks/useRestTimer')
    const first = renderHook(() => useRestTimer())
    act(() => first.result.current.start(90))
    act(() => {
      vi.advanceTimersByTime(30_000)
    })
    first.unmount()
    const second = renderHook(() => useRestTimer())
    expect(second.result.current.remaining).toBe(60)
    second.unmount()
    act(() => {
      vi.advanceTimersByTime(60_000)
    })
    expect(contexts[0].tones).toBe(2)
  })

  it('draws at most once a second', async () => {
    const { useRestTimer } = await import('../hooks/useRestTimer')
    let draws = 0
    const { result, unmount } = renderHook(() => {
      draws += 1
      return useRestTimer()
    })
    act(() => result.current.start(90))
    draws = 0
    for (let step = 0; step < 40; step += 1) {
      act(() => {
        vi.advanceTimersByTime(250)
      })
    }
    unmount()
    expect(draws).toBeLessThanOrEqual(11)
  })

  it('continues the rest of the same workout after a reload and not that of another', async () => {
    const first = await import('./restTimer')
    first.startRest(90, 'Bench press', 's1')
    vi.advanceTimersByTime(20_000)
    vi.resetModules()
    const second = await import('./restTimer')
    expect(second.getRestSnapshot()).toMatchObject({ remaining: 70, sessionId: 's1', subtitle: 'Bench press' })
    second.stopRestUnlessSession('s2', null)
    expect(second.getRestSnapshot().remaining).toBeNull()
    expect(localStorage.getItem('gymrat.restTimer')).toBeNull()
  })

  it('does not continue a rest that ended while the page was closed', async () => {
    const first = await import('./restTimer')
    first.startRest(30, '', 's1')
    vi.advanceTimersByTime(40_000)
    vi.resetModules()
    const second = await import('./restTimer')
    expect(second.getRestSnapshot().remaining).toBeNull()
    expect(second.getRestSnapshot().finishedAt).toBeNull()
  })

  it('drops the rest of another account', async () => {
    const first = await import('./restTimer')
    first.startRest(90, '', 's1', 'u1')
    vi.resetModules()
    const second = await import('./restTimer')
    expect(second.getRestSnapshot().remaining).toBe(90)
    second.stopRestUnlessSession('s1', 'u2')
    expect(second.getRestSnapshot().remaining).toBeNull()
  })

  it('beeps in only one tab when two tabs show the same rest', async () => {
    const first = await import('./restTimer')
    first.startRest(10, '', 's1', 'u1')
    const stored = localStorage.getItem('gymrat.restTimer') ?? ''
    vi.resetModules()
    localStorage.setItem('gymrat.restTimer', stored)
    const second = await import('./restTimer')
    expect(second.getRestSnapshot().remaining).toBe(10)
    act(() => {
      vi.advanceTimersByTime(10_000)
    })
    const tones = contexts.reduce((sum, context) => sum + context.tones, 0)
    expect(tones).toBe(2)
  })

  it('brings the lock screen entry back on the next tap after a reload', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const first = await import('./restTimer')
    first.startRest(60, 'Bench press', 's1', 'u1')
    vi.resetModules()
    const nowPlaying = await import('./restNowPlaying')
    const show = vi.spyOn(nowPlaying, 'showRestNowPlaying').mockImplementation(() => undefined)
    const second = await import('./restTimer')
    expect(second.getRestSnapshot().remaining).toBe(60)
    expect(show).not.toHaveBeenCalled()

    document.dispatchEvent(new Event('click'))

    expect(show).toHaveBeenCalledWith(expect.objectContaining({ subtitle: 'Bench press', totalSeconds: 60 }))
  })
})
