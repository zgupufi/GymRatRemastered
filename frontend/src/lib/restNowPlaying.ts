import { setAudioSessionType } from './audioSession'

const NOW_PLAYING_KEY = 'gymrat.restNowPlaying'
const SAMPLE_RATE = 8000
const CLIP_SECONDS = 10
const ARTWORK_SIZE = 512
const SILENCE = 128
const TICK_MS = 200
const ARTWORK_CACHE_LIMIT = 60
const DIGIT_BASELINE = 270
const COLON_BASELINE = 256
const DIGIT_LAYOUTS: Record<number, { fontPx: number; cells: number[] }> = {
  4: { fontPx: 180, cells: [96, 196, 300, 410] },
  5: { fontPx: 150, cells: [60, 152, 236, 320, 420] },
}
const FALLBACK_FONT_PX = 130
const TONE_HZ = 880
const TONE_SECONDS = 0.25
const TONE_GAP_SECONDS = 0.1
const TONE_COUNT = 2
const TONE_VOLUME = 25
const TONE_END_MS = 1500
const LATE_TONE_MS = 15_000

let audio: HTMLAudioElement | null = null
let loopUrl = ''
let toneUrl = ''
let toneMode = false
let toneTimer: number | undefined
let toneRun = 0
let current: RestNowPlaying | null = null
let ticker: number | undefined
let shown = ''
const artworks = new Map<string, MediaImage[]>()

export interface RestNowPlaying {
  endAt: number
  totalSeconds: number
  subtitle: string
  onSkip: () => void
}

export function readNowPlayingEnabled(): boolean {
  try {
    return localStorage.getItem(NOW_PLAYING_KEY) === 'on'
  } catch {
    return false
  }
}

export function writeNowPlayingEnabled(enabled: boolean): void {
  try {
    if (enabled) {
      localStorage.setItem(NOW_PLAYING_KEY, 'on')
    } else {
      localStorage.removeItem(NOW_PLAYING_KEY)
    }
  } catch {
    return
  }
}

function supported(): boolean {
  return (
    typeof navigator !== 'undefined' &&
    'mediaSession' in navigator &&
    typeof window.MediaMetadata === 'function' &&
    typeof window.Audio === 'function' &&
    typeof URL.createObjectURL === 'function'
  )
}

function writeText(view: DataView, offset: number, text: string): void {
  for (let index = 0; index < text.length; index += 1) {
    view.setUint8(offset + index, text.charCodeAt(index))
  }
}

export function silentWav(seconds: number): Blob {
  return wav(seconds, () => SILENCE)
}

export function toneWav(): Blob {
  const seconds = TONE_COUNT * (TONE_SECONDS + TONE_GAP_SECONDS)
  return wav(seconds, (time) => {
    const position = time % (TONE_SECONDS + TONE_GAP_SECONDS)
    if (position >= TONE_SECONDS) {
      return SILENCE
    }
    const fade = 1 - position / TONE_SECONDS
    return Math.round(SILENCE + TONE_VOLUME * fade * Math.sin(2 * Math.PI * TONE_HZ * time))
  })
}

function wav(seconds: number, sample: (time: number) => number): Blob {
  const samples = Math.round(SAMPLE_RATE * seconds)
  const view = new DataView(new ArrayBuffer(44 + samples))
  writeText(view, 0, 'RIFF')
  view.setUint32(4, 36 + samples, true)
  writeText(view, 8, 'WAVE')
  writeText(view, 12, 'fmt ')
  view.setUint32(16, 16, true)
  view.setUint16(20, 1, true)
  view.setUint16(22, 1, true)
  view.setUint32(24, SAMPLE_RATE, true)
  view.setUint32(28, SAMPLE_RATE, true)
  view.setUint16(32, 1, true)
  view.setUint16(34, 8, true)
  writeText(view, 36, 'data')
  view.setUint32(40, samples, true)
  for (let index = 0; index < samples; index += 1) {
    view.setUint8(44 + index, sample(index / SAMPLE_RATE))
  }
  return new Blob([view.buffer], { type: 'audio/wav' })
}

function getAudio(): HTMLAudioElement {
  if (!audio) {
    loopUrl = URL.createObjectURL(silentWav(CLIP_SECONDS))
    audio = new Audio(loopUrl)
    audio.loop = true
    audio.setAttribute('playsinline', '')
  }
  return audio
}

function token(name: string): string {
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim()
}

export function remainingLabel(endAt: number, now: number): string {
  const seconds = Math.max(0, Math.ceil((endAt - now) / 1000))
  return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`
}

function drawArtwork(label: string): MediaImage[] {
  const cached = artworks.get(label)
  if (cached) {
    return cached
  }
  const canvas = document.createElement('canvas')
  canvas.width = ARTWORK_SIZE
  canvas.height = ARTWORK_SIZE
  const context = canvas.getContext('2d')
  if (!context) {
    return []
  }
  context.fillStyle = token('--bg')
  context.fillRect(0, 0, ARTWORK_SIZE, ARTWORK_SIZE)
  context.fillStyle = token('--emerald')
  const layout = DIGIT_LAYOUTS[label.length]
  context.font = `700 ${layout ? layout.fontPx : FALLBACK_FONT_PX}px ${getComputedStyle(document.body).fontFamily}`
  context.textAlign = 'center'
  context.textBaseline = 'middle'
  if (layout) {
    Array.from(label).forEach((character, index) => {
      context.fillText(character, layout.cells[index], character === ':' ? COLON_BASELINE : DIGIT_BASELINE)
    })
  } else {
    context.fillText(label, ARTWORK_SIZE / 2, DIGIT_BASELINE)
  }
  const artwork = [{ src: canvas.toDataURL('image/png'), sizes: `${ARTWORK_SIZE}x${ARTWORK_SIZE}`, type: 'image/png' }]
  artworks.set(label, artwork)
  if (artworks.size > ARTWORK_CACHE_LIMIT) {
    const oldest = artworks.keys().next().value
    if (oldest !== undefined) {
      artworks.delete(oldest)
    }
  }
  return artwork
}

function setHandler(action: MediaSessionAction, handler: MediaSessionActionHandler | null): void {
  try {
    navigator.mediaSession.setActionHandler(action, handler)
  } catch {
    return
  }
}

function describe(rest: RestNowPlaying): void {
  const session = navigator.mediaSession
  shown = remainingLabel(rest.endAt, Date.now())
  session.metadata = new MediaMetadata({
    title: `${shown} rest left`,
    artist: rest.subtitle ? `GymRat · ${rest.subtitle}` : 'GymRat',
    album: 'GymRat',
    artwork: drawArtwork(shown),
  })
  session.playbackState = 'playing'
  const elapsed = rest.totalSeconds - Math.max(0, (rest.endAt - Date.now()) / 1000)
  try {
    session.setPositionState({
      duration: rest.totalSeconds,
      position: Math.min(rest.totalSeconds, Math.max(0, elapsed)),
      playbackRate: 1,
    })
  } catch {
    return
  }
}

function tick(): void {
  if (current && remainingLabel(current.endAt, Date.now()) !== shown) {
    describe(current)
  }
}

export function showRestNowPlaying(rest: RestNowPlaying): void {
  if (!supported() || !readNowPlayingEnabled()) {
    return
  }
  current = rest
  artworks.clear()
  setAudioSessionType('playback')
  restoreLoop()
  void getAudio()
    .play()
    .then(() => {
      if (current) {
        describe(current)
      }
    })
    .catch(() => {
      if (current === rest) {
        hideRestNowPlaying()
      }
    })
  describe(rest)
  window.clearInterval(ticker)
  ticker = window.setInterval(tick, TICK_MS)
  setHandler('pause', () => hideRestNowPlaying())
  setHandler('play', () => undefined)
  setHandler('nexttrack', () => {
    hideRestNowPlaying()
    rest.onSkip()
  })
}

function restoreLoop(): void {
  toneRun += 1
  window.clearTimeout(toneTimer)
  if (audio) {
    audio.onended = null
    if (toneMode) {
      audio.src = loopUrl
      audio.loop = true
    }
  }
  toneMode = false
}

export function endRestNowPlaying(soundEnabled: boolean, endedAt: number, onSilent: () => void): boolean {
  if (!supported() || !audio || current === null) {
    return false
  }
  if (!soundEnabled || Date.now() - endedAt > LATE_TONE_MS) {
    hideRestNowPlaying()
    return false
  }
  const player = audio
  window.clearInterval(ticker)
  current = null
  toneUrl = toneUrl || URL.createObjectURL(toneWav())
  toneMode = true
  player.loop = false
  player.src = toneUrl
  player.currentTime = 0
  const run = toneRun
  let started = false
  const silent = () => {
    if (run === toneRun) {
      hideRestNowPlaying()
      onSilent()
    }
  }
  player.onended = () => hideRestNowPlaying()
  toneTimer = window.setTimeout(() => {
    if (started) {
      hideRestNowPlaying()
    } else {
      silent()
    }
  }, TONE_END_MS)
  void player.play().then(() => {
    started = true
  }, silent)
  return true
}

export function updateRestNowPlaying(rest: RestNowPlaying): void {
  if (!supported() || !audio || current === null) {
    return
  }
  current = rest
  describe(rest)
}

export function hideRestNowPlaying(): void {
  if (!supported() || !audio) {
    return
  }
  restoreLoop()
  current = null
  window.clearInterval(ticker)
  artworks.clear()
  audio.pause()
  audio.currentTime = 0
  setAudioSessionType('ambient')
  const session = navigator.mediaSession
  session.metadata = null
  session.playbackState = 'none'
  setHandler('pause', null)
  setHandler('play', () => undefined)
  setHandler('nexttrack', null)
  try {
    session.setPositionState()
  } catch {
    return
  }
}
