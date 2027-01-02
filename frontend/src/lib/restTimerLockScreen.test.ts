import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import * as restNowPlaying from './restNowPlaying'
import * as restSignal from './restSignal'
import { startRest } from './restTimer'

describe('the end of a rest with the lock screen timer', () => {
  beforeEach(() => {
    vi.useFakeTimers()
  })

  afterEach(() => {
    vi.useRealTimers()
    vi.restoreAllMocks()
  })

  function endRest(throughLockScreen: boolean) {
    const signal = vi.spyOn(restSignal, 'signalRestOver').mockImplementation(() => undefined)
    const end = vi.spyOn(restNowPlaying, 'endRestNowPlaying').mockReturnValue(throughLockScreen)
    const hide = vi.spyOn(restNowPlaying, 'hideRestNowPlaying').mockImplementation(() => undefined)
    startRest(5, 'Bench press', 's1')
    vi.advanceTimersByTime(5_000)
    return { signal, end, hide }
  }

  it('leaves the beep to the lock screen audio and does not also play the normal one', () => {
    const { signal, end, hide } = endRest(true)

    expect(end).toHaveBeenCalledWith(true, expect.any(Number), expect.any(Function))
    expect(signal).toHaveBeenCalledExactlyOnceWith(false, expect.any(Number))
    expect(hide).not.toHaveBeenCalled()
  })

  it('plays the normal beep and hides the entry when the lock screen tone is not used', () => {
    const { signal, hide } = endRest(false)

    expect(signal).toHaveBeenCalledExactlyOnceWith(true, expect.any(Number))
    expect(hide).toHaveBeenCalled()
  })

  it('falls back to the normal beep when the lock screen tone stays silent', () => {
    const { signal, end } = endRest(true)

    end.mock.calls[0][2]()

    expect(signal).toHaveBeenLastCalledWith(true, expect.any(Number), false)
  })
})
