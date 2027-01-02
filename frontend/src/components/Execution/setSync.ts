import { ApiError } from '../../api/client'
import {
  getActiveSession,
  recoverSession,
  saveCorrectedSets,
  saveExerciseSets,
  type RecoveredExercise,
  type SessionSetEntry,
} from '../../api/sessions'
import { getSessionDetail } from '../../api/sessionHistory'
import { enqueueSave } from './saveQueue'
import {
  adoptOwner,
  entriesFromServer,
  listEntries,
  markEntry,
  patchEntry,
  rememberConfirmed,
  setBase,
  setsMatch,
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

const SETS_CHANGED_CODE = 'BLException_SessionsService_SetsChanged'
const ALREADY_FINISHED_CODE = 'BLException_SessionsService_SessionAlreadyFinished'
const NOT_FOUND_CODE = 'BLException_SessionsService_SessionNotFound'
const NOT_FINISHED_CODE = 'BLException_SessionRatingsService_SessionNotFinished'
const TOO_MANY_REQUESTS_CODE = 'BLException_AuthService_TooManyAttempts'
const RETRY_DELAYS_MS = [5_000, 15_000, 30_000, 60_000]
const LOOKUP_TIMEOUT_MS = 15_000
const MAX_RETRIES_PER_ENTRY = 3

type Outcome = 'sent' | 'later' | 'refused' | 'over'
type Reconciled = 'resend' | 'adopt' | 'conflict'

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
const lateListeners = new Set<(workoutName: string, count: number) => void>()
const announcedOver = new Set<string>()

export function isSessionOver(error: unknown): boolean {
  return error instanceof ApiError && SESSION_OVER_CODES.includes(error.code ?? '')
}

export function onSessionOver(listener: (sessionId: string) => void): () => void {
  overListeners.add(listener)
  return () => {
    overListeners.delete(listener)
  }
}

export function onLateSets(listener: (workoutName: string, count: number) => void): () => void {
  lateListeners.add(listener)
  return () => {
    lateListeners.delete(listener)
  }
}

function startsWith(list: SessionSetEntry[], start: SessionSetEntry[]): boolean {
  return list.length >= start.length && setsMatch(list.slice(0, start.length), start)
}

export function reconcile(mine: SessionSetEntry[], server: SessionSetEntry[], sent: SessionSetEntry[][]): Reconciled {
  if (sent.some((list) => setsMatch(list, server))) {
    return 'resend'
  }
  if (mine.length === 0 || server.length === 0) {
    return setsMatch(mine, server) ? 'resend' : 'conflict'
  }
  if (startsWith(mine, server)) {
    return 'resend'
  }
  return startsWith(server, mine) ? 'adopt' : 'conflict'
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

function announceOver(sessionId: string): void {
  if (announcedOver.has(sessionId)) {
    return
  }
  announcedOver.add(sessionId)
  for (const listener of [...overListeners]) {
    listener(sessionId)
  }
}

export function announceServerSets(sessionId: string): void {
  window.dispatchEvent(new CustomEvent('gymrat:server-sets', { detail: sessionId }))
}

async function serverSetsOf(entry: OutboxEntry): Promise<SessionSetEntry[]> {
  if (!entry.finished) {
    const active = await getActiveSession(AbortSignal.timeout(LOOKUP_TIMEOUT_MS))
    if (active.sessionId === entry.sessionId) {
      return entriesFromServer(active.exercises.find((item) => item.exerciseId === entry.exerciseId)?.sets)
    }
  }
  const detail = await getSessionDetail(entry.sessionId, AbortSignal.timeout(LOOKUP_TIMEOUT_MS))
  return entriesFromServer(detail.exercises.find((item) => item.exerciseId === entry.exerciseId)?.sets)
}

function putSets(entry: OutboxEntry): Promise<void> {
  if (entry.finished) {
    return entry.target
      ? saveCorrectedSets(entry.sessionId, entry.exerciseId, entry.sets, entry.base, entry.target)
      : saveCorrectedSets(entry.sessionId, entry.exerciseId, entry.sets, entry.base)
  }
  return entry.target
    ? saveExerciseSets(entry.sessionId, entry.exerciseId, entry.sets, entry.target, entry.base)
    : saveExerciseSets(entry.sessionId, entry.exerciseId, entry.sets, undefined, entry.base)
}

function keepAsGone(entries: OutboxEntry[], message: string): void {
  for (const entry of entries) {
    markEntry(entry.sessionId, entry.exerciseId, entry.change, 'refused', message, { gone: true })
  }
}

function notifyLate(workoutName: string, count: number): void {
  if (count > 0) {
    for (const listener of [...lateListeners]) {
      listener(workoutName, count)
    }
  }
}

async function recoverOrKeep(entry: OutboxEntry): Promise<'again' | Outcome> {
  announceOver(entry.sessionId)
  if (entry.finished) {
    keepAsGone([entry], 'This workout no longer exists.')
    return 'over'
  }
  const siblings = listEntries().filter(
    (item) =>
      item.sessionId === entry.sessionId && item.owner === entry.owner && !item.finished && item.state === 'waiting',
  )
  const withSets = siblings.filter((item) => item.sets.length > 0)
  const source = withSets.find((item) => item.workoutId && item.startedAt)
  if (!source?.workoutId || !source.startedAt) {
    keepAsGone(siblings, 'This workout no longer exists.')
    return 'over'
  }
  const startedAt = source.startedAt
  const exercises: RecoveredExercise[] = withSets.map((item) => ({
    exerciseId: item.exerciseId,
    sets: item.sets,
    ...(item.target ? { target: item.target } : {}),
  }))
  try {
    await recoverSession(entry.sessionId, source.workoutId, source.workoutName, startedAt, exercises)
  } catch (error) {
    const code = error instanceof ApiError ? error.code : null
    if (code === SETS_CHANGED_CODE) {
      for (const item of siblings) {
        patchEntry(item.sessionId, item.exerciseId, item.change, { finished: true })
      }
      return 'again'
    }
    const outcome = classify(error)
    if (outcome === 'later') {
      return 'later'
    }
    keepAsGone(siblings, (error as Error).message)
    return 'over'
  }
  let count = 0
  for (const item of siblings) {
    if (removeEntry(item.sessionId, item.exerciseId, item.change)) {
      count += item.sets.length
    }
  }
  notifyLate(source.workoutName, count)
  return 'sent'
}

async function settleChanged(entry: OutboxEntry): Promise<'again' | Outcome> {
  const { sessionId, exerciseId, change } = entry
  let server: SessionSetEntry[]
  try {
    server = await serverSetsOf(entry)
  } catch (error) {
    if (error instanceof ApiError && error.code === NOT_FOUND_CODE) {
      return recoverOrKeep(entry)
    }
    const outcome = classify(error)
    if (outcome === 'later') {
      return 'later'
    }
    markEntry(sessionId, exerciseId, change, 'refused', (error as Error).message)
    return outcome
  }
  const verdict = reconcile(entry.sets, server, entry.sent)
  if (verdict === 'resend') {
    setBase(sessionId, exerciseId, server)
    return 'again'
  }
  if (verdict === 'adopt') {
    if (removeEntry(sessionId, exerciseId, change)) {
      rememberConfirmed(sessionId, exerciseId, server)
      announceServerSets(sessionId)
    }
    return 'sent'
  }
  markEntry(sessionId, exerciseId, change, 'conflict', 'Logged on two devices.', { theirs: server })
  return 'refused'
}

async function sendEntry(first: OutboxEntry): Promise<Outcome> {
  let entry: OutboxEntry | null = first
  let retries = 0
  while (entry && entry.state === 'waiting') {
    const { sessionId, exerciseId, change } = entry
    recordSent(sessionId, exerciseId, change)
    try {
      await putSets(entry)
    } catch (error) {
      const code = error instanceof ApiError ? error.code : null
      if (code === SETS_CHANGED_CODE) {
        const settled = await settleChanged(entry)
        if (settled === 'again') {
          retries += 1
          if (retries >= MAX_RETRIES_PER_ENTRY) {
            return 'later'
          }
          entry = readEntry(sessionId, exerciseId)
          continue
        }
        return settled
      }
      if (code === ALREADY_FINISHED_CODE && !entry.finished) {
        retries += 1
        patchEntry(sessionId, exerciseId, change, { finished: true })
        announceOver(sessionId)
        entry = readEntry(sessionId, exerciseId)
        continue
      }
      if (code === NOT_FINISHED_CODE && entry.finished) {
        patchEntry(sessionId, exerciseId, change, { finished: false })
        return 'later'
      }
      if (code === NOT_FOUND_CODE) {
        const recovered = await recoverOrKeep(entry)
        if (recovered === 'again') {
          entry = readEntry(sessionId, exerciseId)
          continue
        }
        return recovered
      }
      const outcome = classify(error)
      if (outcome === 'later') {
        return outcome
      }
      markEntry(sessionId, exerciseId, change, 'refused', (error as Error).message)
      return outcome
    }
    const late = entry.finished ? { name: entry.workoutName, count: entry.sets.length } : null
    if (removeEntry(sessionId, exerciseId, change)) {
      if (late && late.count > 0) {
        for (const listener of [...lateListeners]) {
          listener(late.name, late.count)
        }
      }
      return 'sent'
    }
    setBase(sessionId, exerciseId, entry.sets)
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
  lateListeners.clear()
  announcedOver.clear()
}

onOutboxReset(resetSetSync)
