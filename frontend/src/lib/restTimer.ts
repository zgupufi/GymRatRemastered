import { restOverHaptic } from './haptics'
import { prepareRestSignal, readSoundEnabled, signalRestOver, writeSoundEnabled } from './restSignal'
import { endRestNowPlaying, hideRestNowPlaying, showRestNowPlaying, updateRestNowPlaying } from './restNowPlaying'

const STORAGE_KEY = 'gymrat.restTimer'
const EXTEND_SECONDS = 30
const REDUCE_SECONDS = 10
const TICK_MS = 250

export interface RestSnapshot {
  remaining: number | null
  finishedAt: number | null
  soundEnabled: boolean
  sessionId: string | null
  userId: string | null
  subtitle: string
}

interface RestState {
  endAt: number | null
  totalSeconds: number
  subtitle: string
  sessionId: string | null
  userId: string | null
  finishedAt: number | null
  soundEnabled: boolean
}

interface StoredRest {
  sessionId: string | null
  userId: string | null
  endAt: number
  totalSeconds: number
  subtitle: string
}

const listeners = new Set<() => void>()
let state: RestState | null = null
let snapshot: RestSnapshot | null = null
let ticker: number | undefined
let tapRestore = false

function secondsLeft(endAt: number, now: number): number {
  return Math.max(0, Math.ceil((endAt - now) / 1000))
}

function readStored(): StoredRest | null {
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    if (!raw) {
      return null
    }
    const value: unknown = JSON.parse(raw)
    if (typeof value !== 'object' || value === null) {
      return null
    }
    const { sessionId, userId = null, endAt, totalSeconds, subtitle } = value as Partial<StoredRest>
    if (
      (typeof sessionId === 'string' || sessionId === null) &&
      (typeof userId === 'string' || userId === null) &&
      typeof endAt === 'number' &&
      typeof totalSeconds === 'number' &&
      typeof subtitle === 'string'
    ) {
      return { sessionId, userId, endAt, totalSeconds, subtitle }
    }
  } catch {
    return null
  }
  return null
}

function writeStored(current: RestState): void {
  try {
    if (current.endAt !== null) {
      const stored: StoredRest = {
        sessionId: current.sessionId,
        userId: current.userId,
        endAt: current.endAt,
        totalSeconds: current.totalSeconds,
        subtitle: current.subtitle,
      }
      localStorage.setItem(STORAGE_KEY, JSON.stringify(stored))
    } else {
      localStorage.removeItem(STORAGE_KEY)
    }
  } catch {
    return
  }
}

function ensure(): RestState {
  if (state) {
    return state
  }
  state = {
    endAt: null,
    totalSeconds: 0,
    subtitle: '',
    sessionId: null,
    userId: null,
    finishedAt: null,
    soundEnabled: readSoundEnabled(),
  }
  const stored = readStored()
  if (stored && stored.endAt > Date.now()) {
    state.endAt = stored.endAt
    state.totalSeconds = stored.totalSeconds
    state.subtitle = stored.subtitle
    state.sessionId = stored.sessionId
    state.userId = stored.userId
    startTicker()
    tapRestore = true
    document.addEventListener('click', restoreOnTap)
  } else if (stored) {
    writeStored(state)
  }
  return state
}

function build(current: RestState): RestSnapshot {
  return {
    remaining: current.endAt === null ? null : secondsLeft(current.endAt, Date.now()),
    finishedAt: current.finishedAt,
    soundEnabled: current.soundEnabled,
    sessionId: current.sessionId,
    userId: current.userId,
    subtitle: current.subtitle,
  }
}

function same(a: RestSnapshot, b: RestSnapshot): boolean {
  return (
    a.remaining === b.remaining &&
    a.finishedAt === b.finishedAt &&
    a.soundEnabled === b.soundEnabled &&
    a.sessionId === b.sessionId &&
    a.userId === b.userId &&
    a.subtitle === b.subtitle
  )
}

function publish(): void {
  const next = build(ensure())
  if (snapshot && same(snapshot, next)) {
    return
  }
  snapshot = next
  listeners.forEach((listener) => listener())
}

function nowPlaying(current: RestState) {
  return {
    endAt: current.endAt ?? Date.now(),
    totalSeconds: current.totalSeconds,
    subtitle: current.subtitle,
    onSkip: skipRest,
  }
}

function claimedElsewhere(endAt: number | null): boolean {
  try {
    return readStored()?.endAt !== endAt
  } catch {
    return false
  }
}

function restoreOnTap(): void {
  tapRestore = false
  const current = ensure()
  if (current.endAt !== null) {
    showRestNowPlaying(nowPlaying(current))
  }
}

function finish(endedAt: number): void {
  const current = ensure()
  const taken = claimedElsewhere(current.endAt)
  current.endAt = null
  current.finishedAt = endedAt
  stopTicker()
  writeStored(current)
  if (taken) {
    restOverHaptic()
    hideRestNowPlaying()
  } else {
    const sound = current.soundEnabled
    const throughLockScreen = endRestNowPlaying(sound, endedAt, () => signalRestOver(sound, endedAt, false))
    signalRestOver(sound && !throughLockScreen, endedAt)
    if (!throughLockScreen) {
      hideRestNowPlaying()
    }
  }
  publish()
}

function check(): void {
  const current = ensure()
  if (current.endAt === null) {
    return
  }
  if (Date.now() >= current.endAt) {
    finish(current.endAt)
  } else {
    publish()
  }
}

function startTicker(): void {
  if (ticker !== undefined) {
    return
  }
  ticker = window.setInterval(check, TICK_MS)
  document.addEventListener('visibilitychange', check)
}

function stopTicker(): void {
  if (ticker !== undefined) {
    window.clearInterval(ticker)
    ticker = undefined
  }
  document.removeEventListener('visibilitychange', check)
}

export function subscribeRest(listener: () => void): () => void {
  listeners.add(listener)
  return () => {
    listeners.delete(listener)
  }
}

export function getRestSnapshot(): RestSnapshot {
  if (!snapshot) {
    snapshot = build(ensure())
  }
  return snapshot
}

export function startRest(
  seconds: number,
  subtitle = '',
  sessionId: string | null = null,
  userId: string | null = null,
): void {
  const current = ensure()
  current.finishedAt = null
  if (seconds > 0) {
    prepareRestSignal()
    current.endAt = Date.now() + seconds * 1000
    current.totalSeconds = seconds
    current.subtitle = subtitle
    current.sessionId = sessionId
    current.userId = userId
    writeStored(current)
    startTicker()
    showRestNowPlaying(nowPlaying(current))
  } else {
    hideRestNowPlaying()
    current.endAt = null
    stopTicker()
    writeStored(current)
  }
  publish()
}

export function extendRest(): void {
  const current = ensure()
  if (current.endAt !== null) {
    current.endAt += EXTEND_SECONDS * 1000
    current.totalSeconds += EXTEND_SECONDS
    writeStored(current)
    updateRestNowPlaying(nowPlaying(current))
    publish()
  }
}

export function reduceRest(): void {
  const current = ensure()
  if (current.endAt === null) {
    return
  }
  const next = current.endAt - REDUCE_SECONDS * 1000
  if (next - Date.now() <= 0) {
    finish(Date.now())
  } else {
    current.endAt = next
    current.totalSeconds = Math.max(1, current.totalSeconds - REDUCE_SECONDS)
    writeStored(current)
    updateRestNowPlaying(nowPlaying(current))
    publish()
  }
}

export function skipRest(): void {
  const current = ensure()
  hideRestNowPlaying()
  current.endAt = null
  current.finishedAt = null
  stopTicker()
  writeStored(current)
  publish()
}

export function stopRestUnlessSession(sessionId: string | null, userId: string | null): void {
  const current = ensure()
  const running = current.endAt !== null || current.finishedAt !== null
  if (running && (current.sessionId !== sessionId || current.userId !== userId)) {
    skipRest()
  }
}

export function toggleRestSound(): void {
  const current = ensure()
  current.soundEnabled = !current.soundEnabled
  writeSoundEnabled(current.soundEnabled)
  if (current.soundEnabled) {
    prepareRestSignal()
  }
  publish()
}

export function resetRestTimer(): void {
  stopTicker()
  if (tapRestore) {
    document.removeEventListener('click', restoreOnTap)
    tapRestore = false
  }
  state = null
  snapshot = null
  listeners.clear()
}
