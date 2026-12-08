const NOW_PLAYING_KEY = 'gymrat.restNowPlaying'
const SAMPLE_RATE = 8000
const CLIP_SECONDS = 10
const ARTWORK_SIZE = 512
const SILENCE = 128

let audio: HTMLAudioElement | null = null
let artworkUrl: string | null = null
let current: RestNowPlaying | null = null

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
  const samples = SAMPLE_RATE * seconds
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
    view.setUint8(44 + index, SILENCE)
  }
  return new Blob([view.buffer], { type: 'audio/wav' })
}

function getAudio(): HTMLAudioElement {
  if (!audio) {
    audio = new Audio(URL.createObjectURL(silentWav(CLIP_SECONDS)))
    audio.loop = true
    audio.setAttribute('playsinline', '')
  }
  return audio
}

function token(name: string): string {
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim()
}

function getArtwork(): MediaImage[] {
  if (artworkUrl === null) {
    const canvas = document.createElement('canvas')
    canvas.width = ARTWORK_SIZE
    canvas.height = ARTWORK_SIZE
    const context = canvas.getContext('2d')
    if (!context) {
      return []
    }
    context.fillStyle = token('--bg-elevated')
    context.fillRect(0, 0, ARTWORK_SIZE, ARTWORK_SIZE)
    context.fillStyle = token('--emerald')
    context.beginPath()
    context.arc(ARTWORK_SIZE / 2, ARTWORK_SIZE / 2, ARTWORK_SIZE / 5, 0, Math.PI * 2)
    context.fill()
    artworkUrl = canvas.toDataURL('image/png')
  }
  return artworkUrl ? [{ src: artworkUrl, sizes: `${ARTWORK_SIZE}x${ARTWORK_SIZE}`, type: 'image/png' }] : []
}

function clockTime(at: number): string {
  return new Date(at).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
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
  session.metadata = new MediaMetadata({
    title: `Rest · ends ${clockTime(rest.endAt)}`,
    artist: rest.subtitle ? `GymRat · ${rest.subtitle}` : 'GymRat',
    album: 'GymRat',
    artwork: getArtwork(),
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

export function showRestNowPlaying(rest: RestNowPlaying): void {
  if (!supported() || !readNowPlayingEnabled()) {
    return
  }
  current = rest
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
  setHandler('pause', () => hideRestNowPlaying())
  setHandler('play', () => undefined)
  setHandler('nexttrack', () => {
    hideRestNowPlaying()
    rest.onSkip()
  })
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
  current = null
  audio.pause()
  audio.currentTime = 0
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
