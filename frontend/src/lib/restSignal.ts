import { setAudioSessionType } from './audioSession'
import { restOverHaptic } from './haptics'

const SOUND_KEY = 'gymrat.restSound'
const TONE_HZ = 880
const TONE_SECONDS = 0.25
const TONE_GAP_SECONDS = 0.1
const TONE_COUNT = 2
const TONE_GAIN = 0.2
const LATE_SIGNAL_MS = 15_000

let audioContext: AudioContext | null = null
let resumeAttempted = false

function isPaused(context: AudioContext): boolean {
  return context.state !== 'running' && context.state !== 'closed'
}

function wakeOnVisible(): void {
  if (document.visibilityState === 'visible' && audioContext && readSoundEnabled() && isPaused(audioContext)) {
    resumeAttempted = true
    void audioContext.resume().catch(() => undefined)
  }
}

function getAudioContext(): AudioContext | null {
  if (audioContext) {
    return audioContext
  }
  if (typeof window === 'undefined' || typeof window.AudioContext !== 'function') {
    return null
  }
  setAudioSessionType('ambient')
  audioContext = new window.AudioContext()
  document.addEventListener('visibilitychange', wakeOnVisible)
  return audioContext
}

export function readSoundEnabled(): boolean {
  try {
    return localStorage.getItem(SOUND_KEY) !== 'off'
  } catch {
    return true
  }
}

export function writeSoundEnabled(enabled: boolean): void {
  try {
    localStorage.setItem(SOUND_KEY, enabled ? 'on' : 'off')
  } catch {
    return
  }
}

function resumeIfPaused(context: AudioContext): void {
  if (!isPaused(context)) {
    resumeAttempted = false
    return
  }
  if (resumeAttempted) {
    void context
      .suspend()
      .catch(() => undefined)
      .then(() => context.resume())
      .catch(() => undefined)
    return
  }
  resumeAttempted = true
  void context.resume().catch(() => undefined)
}

export function prepareRestSignal(): void {
  if (!readSoundEnabled()) {
    return
  }
  const context = getAudioContext()
  if (context) {
    resumeIfPaused(context)
  }
}

function playTone(context: AudioContext): void {
  for (let index = 0; index < TONE_COUNT; index += 1) {
    const start = context.currentTime + index * (TONE_SECONDS + TONE_GAP_SECONDS)
    const oscillator = context.createOscillator()
    const gain = context.createGain()
    oscillator.frequency.value = TONE_HZ
    gain.gain.setValueAtTime(TONE_GAIN, start)
    gain.gain.exponentialRampToValueAtTime(0.001, start + TONE_SECONDS)
    oscillator.connect(gain)
    gain.connect(context.destination)
    oscillator.start(start)
    oscillator.stop(start + TONE_SECONDS)
  }
}

export function signalRestOver(soundEnabled: boolean, endedAt: number = Date.now(), vibrate = true): void {
  if (Date.now() - endedAt > LATE_SIGNAL_MS) {
    return
  }
  if (vibrate) {
    restOverHaptic()
  }
  if (!soundEnabled) {
    return
  }
  const context = getAudioContext()
  if (!context || context.state === 'closed') {
    return
  }
  if (!isPaused(context)) {
    playTone(context)
    return
  }
  resumeAttempted = true
  void context
    .resume()
    .then(() => {
      if (context.state === 'running' && Date.now() - endedAt <= LATE_SIGNAL_MS) {
        playTone(context)
      }
    })
    .catch(() => undefined)
}
