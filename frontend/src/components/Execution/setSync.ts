import { ApiError } from '../../api/client'
import { getActiveSession, saveExerciseSets } from '../../api/sessions'
import { enqueueSave } from './saveQueue'
import {
  adoptOwner,
  listEntries,
  markEntry,
  readEntry,
  recordSent,
  removeEntry,
  onOutboxReset,
  retryRefused,
  setTrouble,
  type OutboxEntry,
} from './setOutbox'

export const SESSION_OVER_CODES = [
  'BLException_SessionsService_SessionAlreadyFinished',
  'BLException_SessionsService_SessionNotFound',
]

const TOO_MANY_REQUESTS_CODE = 'BLException_AuthService_TooManyAttempts'
const RETRY_DELAYS_MS = [5_000, 15_000, 30_000, 60_000]
const LOOKUP_TIMEOUT_MS = 15_000

type Outcome = 'sent' | 'later' | 'refused' | 'over'

interface Identity {
  signedIn: boolean
  userId: string | null
}

let identity: Identity = { signedIn: false, userId: null }
let started = false
let queued: Promise<void> | null = null
let timer: ReturnType<typeof setTimeout> | null = null
let attempt = 0
const overListeners = new Set<(sessionId: string) => void>()

export function isSessionOver(error: unknown): boolean {
  return error instanceof ApiError && SESSION_OVER_CODES.includes(error.code ?? '')
}

export function onSessionOver(listener: (sessionId: string) => void): () => void {
  overListeners.add(listener)
  return () => {
    overListeners.delete(listener)
  }
}

function classify(error: unknown): Outcome {
  if (isSessionOver(error)) {
    return 'over'
  }
  if (error instanceof ApiError && error.code === TOO_MANY_REQUESTS_CODE) {
    return 'later'
  }
  if (
    error instanceof ApiError &&
    error.status >= 400 &&
    ![401, 408, 429].includes(error.status) &&
    error.status < 500
  ) {
    return 'refused'
  }
  return 'later'
}

function stopTimer(): void {
  if (timer !== null) {
    clearTimeout(timer)
    timer = null
  }
}

function scheduleRetry(): void {
  if (timer !== null || document.visibilityState !== 'visible') {
    return
  }
  const delay = RETRY_DELAYS_MS[Math.min(attempt, RETRY_DELAYS_MS.length - 1)]
  attempt += 1
  timer = setTimeout(() => {
    timer = null
    void flushSets()
  }, delay)
}

async function sendEntry(first: OutboxEntry): Promise<Outcome> {
  let entry: OutboxEntry | null = first
  while (entry && entry.state === 'waiting') {
    const { sessionId, exerciseId, change } = entry
    recordSent(sessionId, exerciseId, change)
    try {
      if (entry.target) {
        await saveExerciseSets(sessionId, exerciseId, entry.sets, entry.target)
      } else {
        await saveExerciseSets(sessionId, exerciseId, entry.sets)
      }
    } catch (error) {
      const outcome = classify(error)
      if (outcome === 'later') {
        return outcome
      }
      const message = outcome === 'over' ? 'This workout was already finished.' : (error as Error).message
      markEntry(sessionId, exerciseId, change, 'refused', message)
      if (outcome === 'over') {
        for (const listener of [...overListeners]) {
          listener(sessionId)
        }
      }
      return outcome
    }
    if (removeEntry(sessionId, exerciseId, change)) {
      return 'sent'
    }
    entry = readEntry(sessionId, exerciseId)
  }
  return 'sent'
}

function ownEntries(entries: OutboxEntry[]): OutboxEntry[] {
  return entries.filter((entry) => entry.owner !== null && entry.owner === identity.userId)
}

async function adoptEntries(entries: OutboxEntry[]): Promise<OutboxEntry[] | null> {
  let activeId: string | null
  try {
    activeId = (await getActiveSession(AbortSignal.timeout(LOOKUP_TIMEOUT_MS))).sessionId ?? null
  } catch {
    return null
  }
  const adopted = entries.filter((entry) => entry.sessionId === activeId)
  for (const entry of adopted) {
    if (identity.userId !== null) {
      adoptOwner(entry.sessionId, entry.exerciseId, identity.userId)
    }
  }
  return adopted
}

export async function flushSetsInQueue(): Promise<void> {
  if (!identity.signedIn) {
    return
  }
  const waiting = listEntries().filter((entry) => entry.state === 'waiting')
  const unowned = waiting.filter((entry) => entry.owner === null)
  const eligible = ownEntries(waiting)
  let later = false
  if (unowned.length > 0) {
    const adopted = await adoptEntries(unowned)
    later = adopted === null
    eligible.push(...(adopted ?? []))
  }
  for (const entry of eligible) {
    const fresh = readEntry(entry.sessionId, entry.exerciseId)
    if (!fresh || fresh.state !== 'waiting') {
      continue
    }
    if ((await sendEntry(fresh)) === 'later') {
      later = true
      break
    }
  }
  if (later) {
    setTrouble(true)
    scheduleRetry()
    return
  }
  setTrouble(false)
  attempt = 0
  stopTimer()
}

export function flushSets(): Promise<void> {
  if (queued) {
    return queued
  }
  const job = enqueueSave(async () => {
    queued = null
    await flushSetsInQueue()
  })
  queued = job
  return job
}

export function configureSetSync(signedIn: boolean, userId: string | null): void {
  const wasSignedIn = identity.signedIn
  identity = { signedIn, userId }
  if (!signedIn) {
    stopTimer()
    return
  }
  if (!started) {
    started = true
    retryRefused()
  }
  if (!wasSignedIn) {
    void flushSets()
  }
}

export function resetSetSync(): void {
  stopTimer()
  identity = { signedIn: false, userId: null }
  started = false
  queued = null
  attempt = 0
  overListeners.clear()
}

onOutboxReset(resetSetSync)
