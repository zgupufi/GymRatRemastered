import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

type Handler = (() => void) | null

class FakeAudio {
  static instances: FakeAudio[] = []
  loop = false
  paused = true
  currentTime = 0
  play = vi.fn(() => {
    this.paused = false
    return Promise.resolve()
  })
  pause = vi.fn(() => {
    this.paused = true
  })
  setAttribute = vi.fn()

  src: string
  onended: (() => void) | null = null

  constructor(src: string) {
    this.src = src
    FakeAudio.instances.push(this)
  }
}

class FakeMetadata {
  init: MediaMetadataInit

  constructor(init: MediaMetadataInit) {
    this.init = init
  }
}

function fakeSession() {
  const handlers = new Map<string, Handler>()
  return {
    metadata: null as FakeMetadata | null,
    playbackState: 'none',
    handlers,
    setActionHandler: vi.fn((action: string, handler: Handler) => handlers.set(action, handler)),
    setPositionState: vi.fn(),
  }
}

async function load() {
  return import('./restNowPlaying')
}

describe('restNowPlaying', () => {
  let session: ReturnType<typeof fakeSession>
  let getContext: ReturnType<typeof vi.spyOn>

  beforeEach(() => {
    vi.resetModules()
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-01-01T10:00:00Z'))
    localStorage.clear()
    FakeAudio.instances = []
    session = fakeSession()
    Object.defineProperty(navigator, 'mediaSession', { value: session, configurable: true })
    vi.stubGlobal('Audio', FakeAudio)
    vi.stubGlobal('MediaMetadata', FakeMetadata)
    vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:silence')
    getContext = vi.spyOn(HTMLCanvasElement.prototype, 'getContext').mockReturnValue(null)
  })

  afterEach(() => {
    vi.useRealTimers()
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
    Reflect.deleteProperty(navigator, 'mediaSession')
  })

  const rest = (onSkip = vi.fn()) => ({ endAt: Date.now() + 90_000, totalSeconds: 90, subtitle: 'Bench press', onSkip })

  it('is off by default and stores the choice', async () => {
    const lib = await load()
    expect(lib.readNowPlayingEnabled()).toBe(false)

    lib.writeNowPlayingEnabled(true)
    expect(lib.readNowPlayingEnabled()).toBe(true)

    lib.writeNowPlayingEnabled(false)
    expect(localStorage.getItem('gymrat.restNowPlaying')).toBeNull()
  })

  it('does nothing while the setting is off', async () => {
    const lib = await load()

    lib.showRestNowPlaying(rest())

    expect(FakeAudio.instances).toHaveLength(0)
    expect(session.metadata).toBeNull()
  })

  it('plays silence and describes the rest when the setting is on', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const lib = await load()

    lib.showRestNowPlaying(rest())

    const audio = FakeAudio.instances[0]
    expect(audio.src).toBe('blob:silence')
    expect(audio.loop).toBe(true)
    expect(audio.play).toHaveBeenCalledTimes(1)
    expect(session.metadata?.init.title).toBe('1:30 rest left')
    expect(session.metadata?.init.artist).toBe('GymRat · Bench press')
    expect(session.playbackState).toBe('playing')
    expect(session.setPositionState).toHaveBeenCalledWith({ duration: 90, position: 0, playbackRate: 1 })
  })

  it('updates the position after time passed and the rest was extended', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const lib = await load()
    const started = rest()
    lib.showRestNowPlaying(started)
    await Promise.resolve()

    vi.setSystemTime(Date.now() + 30_000)
    lib.updateRestNowPlaying({ ...started, endAt: started.endAt + 30_000, totalSeconds: 120 })

    expect(session.setPositionState).toHaveBeenLastCalledWith({ duration: 120, position: 30, playbackRate: 1 })
  })

  it('skips the rest from the next button and hides on pause', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const lib = await load()
    const onSkip = vi.fn()
    lib.showRestNowPlaying(rest(onSkip))

    session.handlers.get('nexttrack')?.()

    expect(onSkip).toHaveBeenCalledTimes(1)
    expect(FakeAudio.instances[0].pause).toHaveBeenCalled()
    expect(session.metadata).toBeNull()
    expect(session.playbackState).toBe('none')
    expect(session.handlers.get('nexttrack')).toBeNull()
    expect(session.handlers.get('play')).toBeTypeOf('function')
  })

  it('stops playing when hidden and ignores updates afterwards', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const lib = await load()
    lib.showRestNowPlaying(rest())
    await Promise.resolve()

    session.handlers.get('pause')?.()
    const calls = session.setPositionState.mock.calls.length
    lib.updateRestNowPlaying(rest())

    expect(FakeAudio.instances[0].paused).toBe(true)
    expect(session.setPositionState.mock.calls.length).toBe(calls)
  })

  it('holds the playback audio session only while the rest is shown', async () => {
    const audioSession = { type: 'auto' }
    Object.defineProperty(navigator, 'audioSession', { value: audioSession, configurable: true })
    const { showRestNowPlaying, hideRestNowPlaying, writeNowPlayingEnabled } = await import('./restNowPlaying')
    writeNowPlayingEnabled(true)

    showRestNowPlaying({ endAt: Date.now() + 60_000, totalSeconds: 60, subtitle: '', onSkip: vi.fn() })
    expect(audioSession.type).toBe('playback')

    hideRestNowPlaying()
    expect(audioSession.type).toBe('ambient')
    Object.defineProperty(navigator, 'audioSession', { value: undefined, configurable: true })
  })

  it('names only the app when there is no exercise', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const lib = await load()

    lib.showRestNowPlaying({ ...rest(), subtitle: '' })

    expect(session.metadata?.init.artist).toBe('GymRat')
  })

  it('keeps the silence stopped when play is pressed after a pause', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const lib = await load()
    lib.showRestNowPlaying(rest())
    await Promise.resolve()
    session.handlers.get('pause')?.()

    const play = session.handlers.get('play')
    expect(play).toBeTypeOf('function')
    play?.()

    expect(FakeAudio.instances[0].play).toHaveBeenCalledTimes(1)
    expect(FakeAudio.instances[0].paused).toBe(true)
    expect(session.metadata).toBeNull()
  })

  it('clears the lock screen when playback is refused', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const lib = await load()
    lib.showRestNowPlaying(rest())
    await Promise.resolve()
    lib.hideRestNowPlaying()
    FakeAudio.instances[0].play.mockReturnValueOnce(Promise.reject(new Error('NotAllowedError')))

    lib.showRestNowPlaying(rest())
    await vi.waitFor(() => expect(session.metadata).toBeNull())

    expect(session.playbackState).toBe('none')
  })

  it('describes the latest rest once playback starts', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const lib = await load()
    const started = rest()

    lib.showRestNowPlaying(started)
    lib.updateRestNowPlaying({ ...started, endAt: started.endAt + 30_000, totalSeconds: 120 })
    await Promise.resolve()
    await Promise.resolve()

    expect(session.setPositionState).toHaveBeenLastCalledWith({ duration: 120, position: 0, playbackRate: 1 })
  })

  it('does nothing where media session is missing', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    Reflect.deleteProperty(navigator, 'mediaSession')
    const lib = await load()

    lib.showRestNowPlaying(rest())
    lib.hideRestNowPlaying()

    expect(FakeAudio.instances).toHaveLength(0)
  })

  function fakeCanvas() {
    const fills: string[] = []
    const texts: [string, number, number][] = []
    const fonts: string[] = []
    const context = {
      set fillStyle(value: string) {
        fills.push(value)
      },
      set font(value: string) {
        fonts.push(value)
      },
      textAlign: '',
      textBaseline: '',
      fillRect: vi.fn(),
      fillText: vi.fn((text: string, x: number, y: number) => texts.push([text, x, y])),
    }
    getContext.mockReturnValue(context)
    let image = 0
    const toDataURL = vi.spyOn(HTMLCanvasElement.prototype, 'toDataURL').mockImplementation(() => {
      image += 1
      return `data:image/png;base64,${image}`
    })
    return { fills, texts, fonts, toDataURL }
  }

  it('draws the remaining time with the design tokens on fixed digit positions', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    document.documentElement.style.setProperty('--bg', 'rgb(1, 2, 3)')
    document.documentElement.style.setProperty('--emerald', 'rgb(4, 5, 6)')
    const canvas = fakeCanvas()
    const lib = await load()

    lib.showRestNowPlaying(rest())

    expect(canvas.fills).toEqual(['rgb(1, 2, 3)', 'rgb(4, 5, 6)'])
    expect(canvas.texts).toEqual([
      ['1', 96, 270],
      [':', 196, 256],
      ['3', 300, 270],
      ['0', 410, 270],
    ])
    expect(session.metadata?.init.artwork).toEqual([
      { src: 'data:image/png;base64,1', sizes: '512x512', type: 'image/png' },
    ])
    document.documentElement.removeAttribute('style')
  })

  it('counts down once per second and reuses drawn seconds', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const canvas = fakeCanvas()
    const lib = await load()
    lib.showRestNowPlaying(rest())

    vi.advanceTimersByTime(600)
    expect(session.metadata?.init.title).toBe('1:30 rest left')
    vi.advanceTimersByTime(400)
    expect(session.metadata?.init.title).toBe('1:29 rest left')
    vi.advanceTimersByTime(1000)
    expect(session.metadata?.init.title).toBe('1:28 rest left')
    expect(canvas.toDataURL).toHaveBeenCalledTimes(3)

    lib.updateRestNowPlaying({ ...rest(), endAt: Date.now() + 90_000 })
    expect(session.metadata?.init.title).toBe('1:30 rest left')
    expect(canvas.toDataURL).toHaveBeenCalledTimes(3)
  })

  it('stops counting once hidden', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const lib = await load()
    lib.showRestNowPlaying(rest())

    lib.hideRestNowPlaying()
    vi.advanceTimersByTime(5000)

    expect(session.metadata).toBeNull()
    expect(vi.getTimerCount()).toBe(0)
  })

  it('keeps one countdown when a new rest starts during a running one', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const canvas = fakeCanvas()
    const lib = await load()

    lib.showRestNowPlaying(rest())
    const timers = vi.getTimerCount()
    lib.showRestNowPlaying(rest())

    expect(vi.getTimerCount()).toBe(timers)
    expect(canvas.toDataURL).toHaveBeenCalledTimes(2)
  })

  it('stops counting when playback is refused', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const lib = await load()
    lib.showRestNowPlaying(rest())
    await Promise.resolve()
    lib.hideRestNowPlaying()
    FakeAudio.instances[0].play.mockReturnValueOnce(Promise.reject(new Error('NotAllowedError')))

    lib.showRestNowPlaying(rest())
    await vi.waitFor(() => expect(session.metadata).toBeNull())

    expect(vi.getTimerCount()).toBe(0)
  })

  it('keeps at most one minute of drawn seconds', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const canvas = fakeCanvas()
    const lib = await load()
    const started = rest()
    lib.showRestNowPlaying(started)

    vi.advanceTimersByTime(61_000)
    lib.updateRestNowPlaying({ ...started, endAt: Date.now() + 90_000 })

    expect(canvas.toDataURL).toHaveBeenCalledTimes(63)
  })

  it('draws rests of ten minutes or more with smaller digits', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const canvas = fakeCanvas()
    const lib = await load()

    lib.showRestNowPlaying({ ...rest(), endAt: Date.now() + 605_000 })

    expect(canvas.fonts).toEqual([expect.stringMatching(/^700 150px /)])
    expect(canvas.texts.map(([, x]) => x)).toEqual([60, 152, 236, 320, 420])
  })

  it('draws labels of other lengths centred', async () => {
    localStorage.setItem('gymrat.restNowPlaying', 'on')
    const canvas = fakeCanvas()
    const lib = await load()

    lib.showRestNowPlaying({ ...rest(), endAt: Date.now() + 6_000_000 })

    expect(canvas.texts).toEqual([['100:00', 256, 270]])
    expect(canvas.fonts).toEqual([expect.stringMatching(/^700 130px /)])
  })

  it('labels the remaining time in minutes and seconds', async () => {
    const lib = await load()

    expect(lib.remainingLabel(10_000, 0)).toBe('0:10')
    expect(lib.remainingLabel(9_001, 0)).toBe('0:10')
    expect(lib.remainingLabel(605_000, 0)).toBe('10:05')
    expect(lib.remainingLabel(0, 5_000)).toBe('0:00')
  })

  it('writes a silent wave file', async () => {
    const lib = await load()
    const bytes = new Uint8Array(await lib.silentWav(1).arrayBuffer())

    expect(bytes).toHaveLength(44 + 8000)
    expect(String.fromCharCode(...bytes.slice(0, 4))).toBe('RIFF')
    expect(bytes.slice(44).every((value) => value === 128)).toBe(true)
  })

  it('writes a wave file with two tones', async () => {
    const lib = await load()
    const bytes = new Uint8Array(await lib.toneWav().arrayBuffer())

    expect(bytes).toHaveLength(44 + 5600)
    expect(bytes.slice(44, 44 + 2000).some((value) => value !== 128)).toBe(true)
    expect(bytes.slice(44 + 2000, 44 + 2800).every((value) => value === 128)).toBe(true)
    expect(bytes.slice(44 + 2800, 44 + 4800).some((value) => value !== 128)).toBe(true)
  })

  describe('end of the rest', () => {
    const shown = async (enabled = true) => {
      localStorage.setItem('gymrat.restNowPlaying', enabled ? 'on' : 'off')
      vi.spyOn(URL, 'createObjectURL').mockReset().mockReturnValueOnce('blob:silence').mockReturnValue('blob:tone')
      const lib = await load()
      lib.showRestNowPlaying(rest())
      await Promise.resolve()
      return { lib, audio: FakeAudio.instances[0] }
    }

    it('plays the tone on the same audio and hides the entry when the tone has ended', async () => {
      const { lib, audio } = await shown()

      expect(lib.endRestNowPlaying(true, Date.now(), vi.fn())).toBe(true)

      expect(audio.loop).toBe(false)
      expect(audio.src).not.toBe('blob:silence')
      expect(audio.paused).toBe(false)
      expect(session.metadata).not.toBeNull()
      audio.onended?.()
      expect(audio.paused).toBe(true)
      expect(session.metadata).toBeNull()
      expect(audio.loop).toBe(true)
    })

    it('hides the entry after a safety timeout when the tone never ends', async () => {
      const { lib, audio } = await shown()
      lib.endRestNowPlaying(true, Date.now(), vi.fn())

      vi.advanceTimersByTime(1499)
      expect(session.metadata).not.toBeNull()
      vi.advanceTimersByTime(2)

      expect(session.metadata).toBeNull()
      expect(audio.paused).toBe(true)
    })

    it('plays no tone when muted or late and hides at once', async () => {
      const first = await shown()
      expect(first.lib.endRestNowPlaying(false, Date.now(), vi.fn())).toBe(false)
      expect(session.metadata).toBeNull()

      const second = await shown()
      expect(second.lib.endRestNowPlaying(true, Date.now() - 20_000, vi.fn())).toBe(false)
      expect(session.metadata).toBeNull()
    })

    it('hides at once on skip while the tone plays', async () => {
      const { lib, audio } = await shown()
      lib.endRestNowPlaying(true, Date.now(), vi.fn())

      lib.hideRestNowPlaying()

      expect(audio.paused).toBe(true)
      expect(audio.loop).toBe(true)
      expect(session.metadata).toBeNull()
    })

    it('keeps a rest that starts during the tone', async () => {
      const { lib, audio } = await shown()
      lib.endRestNowPlaying(true, Date.now(), vi.fn())

      lib.showRestNowPlaying(rest())
      vi.advanceTimersByTime(2000)
      audio.onended?.()

      expect(session.metadata).not.toBeNull()
      expect(audio.loop).toBe(true)
      expect(audio.paused).toBe(false)
    })

    it('asks for the normal beep when the tone is refused', async () => {
      const { lib, audio } = await shown()
      const onSilent = vi.fn()
      audio.play.mockImplementationOnce(() => Promise.reject(new Error('blocked')))

      lib.endRestNowPlaying(true, Date.now(), onSilent)
      await Promise.resolve()

      expect(onSilent).toHaveBeenCalledTimes(1)
      expect(session.metadata).toBeNull()
    })

    it('asks for the normal beep when the tone never starts', async () => {
      const { lib, audio } = await shown()
      const onSilent = vi.fn()
      audio.play.mockImplementationOnce(() => new Promise(() => undefined))

      lib.endRestNowPlaying(true, Date.now(), onSilent)
      vi.advanceTimersByTime(1500)

      expect(onSilent).toHaveBeenCalledTimes(1)
    })

    it('asks for no beep when the tone is cut off by a skip', async () => {
      const { lib, audio } = await shown()
      const onSilent = vi.fn()
      let refuse: (reason: Error) => void = () => undefined
      audio.play.mockImplementationOnce(
        () =>
          new Promise((_, reject) => {
            refuse = reject
          }),
      )

      lib.endRestNowPlaying(true, Date.now(), onSilent)
      lib.hideRestNowPlaying()
      refuse(new Error('aborted'))
      await Promise.resolve()
      vi.advanceTimersByTime(2000)

      expect(onSilent).not.toHaveBeenCalled()
    })

    it('reports nothing shown when the lock screen timer is off', async () => {
      const lib = await load()

      expect(lib.endRestNowPlaying(true, Date.now(), vi.fn())).toBe(false)
    })
  })
})
