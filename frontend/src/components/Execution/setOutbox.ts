import type { ActiveSession, ServedTarget, SessionSet, SessionSetEntry } from '../../api/sessions'

const PREFIX = 'gymrat_sets:'
const MAX_SENT = 5

export type OutboxState = 'waiting' | 'refused' | 'conflict'

export interface OutboxEntry {
  owner: string | null
  sessionId: string
  exerciseId: string
  workoutName: string
  exerciseName: string
  sets: SessionSetEntry[]
  target: ServedTarget | null
  base: SessionSetEntry[]
  sent: SessionSetEntry[][]
  change: number
  state: OutboxState
  message: string | null
  theirs?: SessionSetEntry[]
  finished?: boolean
  gone?: boolean
  workoutId?: string
  startedAt?: string
}

export interface OutboxWrite {
  owner: string | null
  sessionId: string
  exerciseId: string
  workoutName: string
  exerciseName: string
  sets: SessionSetEntry[]
  target: ServedTarget | null
  workoutId?: string
  startedAt?: string
}

export interface OutboxSummary {
  waiting: number
  refused: number
  conflict: number
  memoryOnly: boolean
  trouble: boolean
}

const memory = new Map<string, OutboxEntry>()
const confirmed = new Map<string, SessionSetEntry[]>()
const listeners = new Set<() => void>()
let trouble = false
let storageListening = false

function keyOf(sessionId: string, exerciseId: string): string {
  return `${PREFIX}${sessionId}:${exerciseId}`
}

function notify(): void {
  for (const listener of [...listeners]) {
    listener()
  }
}

function isEntry(value: unknown): value is OutboxEntry {
  if (typeof value !== 'object' || value === null) {
    return false
  }
  const entry = value as Partial<OutboxEntry>
  return (
    typeof entry.sessionId === 'string' &&
    typeof entry.exerciseId === 'string' &&
    Array.isArray(entry.sets) &&
    Array.isArray(entry.base) &&
    Array.isArray(entry.sent) &&
    typeof entry.change === 'number'
  )
}

function readStored(key: string): OutboxEntry | null {
  try {
    const raw = localStorage.getItem(key)
    if (raw === null) {
      return null
    }
    const parsed: unknown = JSON.parse(raw)
    return isEntry(parsed) ? parsed : null
  } catch {
    return null
  }
}

function storedKeys(): string[] {
  try {
    const keys: string[] = []
    for (let index = 0; index < localStorage.length; index += 1) {
      const key = localStorage.key(index)
      if (key?.startsWith(PREFIX)) {
        keys.push(key)
      }
    }
    return keys
  } catch {
    return []
  }
}

function load(key: string): OutboxEntry | null {
  return memory.get(key) ?? readStored(key)
}

function save(key: string, entry: OutboxEntry): void {
  try {
    localStorage.setItem(key, JSON.stringify(entry))
    memory.delete(key)
  } catch {
    memory.set(key, entry)
  }
}

function drop(key: string): void {
  memory.delete(key)
  try {
    localStorage.removeItem(key)
  } catch {
    return
  }
}

function sameSets(left: SessionSetEntry[], right: SessionSetEntry[]): boolean {
  return (
    left.length === right.length &&
    left.every(
      (set, position) =>
        set.reps === right[position].reps &&
        set.weightKg === right[position].weightKg &&
        (set.repsInReserve ?? null) === (right[position].repsInReserve ?? null),
    )
  )
}

export function setsMatch(left: SessionSetEntry[], right: SessionSetEntry[]): boolean {
  return sameSets(left, right)
}

export function entriesFromServer(sets: SessionSet[] | undefined): SessionSetEntry[] {
  return [...(sets ?? [])]
    .sort((a, b) => a.setNumber - b.setNumber)
    .map((set) => ({
      reps: set.reps,
      weightKg: set.weightKg,
      ...(set.repsInReserve == null ? {} : { repsInReserve: set.repsInReserve }),
    }))
}

export function setsToSession(sets: SessionSetEntry[]): SessionSet[] {
  return sets.map((set, position) => ({ setNumber: position + 1, ...set }))
}

export function readEntry(sessionId: string, exerciseId: string): OutboxEntry | null {
  return load(keyOf(sessionId, exerciseId))
}

export function listEntries(): OutboxEntry[] {
  const keys = new Set([...storedKeys(), ...memory.keys()])
  const entries: OutboxEntry[] = []
  for (const key of [...keys].sort()) {
    const entry = load(key)
    if (entry) {
      entries.push(entry)
    }
  }
  return entries
}

export function rememberConfirmed(sessionId: string, exerciseId: string, sets: SessionSetEntry[]): void {
  confirmed.set(keyOf(sessionId, exerciseId), sets)
}

export function writeSets(write: OutboxWrite): OutboxEntry {
  const key = keyOf(write.sessionId, write.exerciseId)
  const existing = load(key)
  const entry: OutboxEntry = {
    ...write,
    base: existing?.base ?? confirmed.get(key) ?? [],
    sent: existing?.sent ?? [],
    change: (existing?.change ?? 0) + 1,
    state: 'waiting',
    message: null,
    ...(existing?.finished ? { finished: true } : {}),
  }
  save(key, entry)
  notify()
  return entry
}

export function recordSent(sessionId: string, exerciseId: string, change: number): void {
  const key = keyOf(sessionId, exerciseId)
  const entry = load(key)
  if (!entry || entry.change !== change) {
    return
  }
  save(key, { ...entry, sent: [...entry.sent, entry.sets].slice(-MAX_SENT) })
}

export function removeEntry(sessionId: string, exerciseId: string, change: number): boolean {
  const key = keyOf(sessionId, exerciseId)
  const entry = load(key)
  if (!entry || entry.change !== change) {
    return false
  }
  confirmed.set(key, entry.sets)
  drop(key)
  notify()
  return true
}

export function setBase(sessionId: string, exerciseId: string, sets: SessionSetEntry[]): void {
  const key = keyOf(sessionId, exerciseId)
  const entry = load(key)
  if (entry) {
    save(key, { ...entry, base: sets })
  }
}

export function patchEntry(sessionId: string, exerciseId: string, change: number, patch: Partial<OutboxEntry>): void {
  const key = keyOf(sessionId, exerciseId)
  const entry = load(key)
  if (!entry || entry.change !== change) {
    return
  }
  save(key, { ...entry, ...patch })
  notify()
}

export function keepMine(sessionId: string, exerciseId: string): void {
  const key = keyOf(sessionId, exerciseId)
  const entry = load(key)
  if (entry?.state === 'conflict' && entry.theirs) {
    const { theirs, ...rest } = entry
    save(key, { ...rest, base: theirs, state: 'waiting', message: null })
    notify()
  }
}

export function adoptTheirs(sessionId: string, exerciseId: string): SessionSetEntry[] | null {
  const key = keyOf(sessionId, exerciseId)
  const entry = load(key)
  if (entry?.state !== 'conflict' || !entry.theirs) {
    return null
  }
  confirmed.set(key, entry.theirs)
  drop(key)
  notify()
  return entry.theirs
}

export function discardEntry(sessionId: string, exerciseId: string): void {
  drop(keyOf(sessionId, exerciseId))
  notify()
}

export function markEntry(
  sessionId: string,
  exerciseId: string,
  change: number,
  state: OutboxState,
  message: string | null,
  patch: Partial<OutboxEntry> = {},
): void {
  const key = keyOf(sessionId, exerciseId)
  const entry = load(key)
  if (!entry || entry.change !== change) {
    return
  }
  save(key, { ...entry, ...patch, state, message })
  notify()
}

export function adoptOwner(sessionId: string, exerciseId: string, owner: string): void {
  const key = keyOf(sessionId, exerciseId)
  const entry = load(key)
  if (entry && entry.owner === null) {
    save(key, { ...entry, owner })
    notify()
  }
}

export function retryRefused(): void {
  let changed = false
  for (const entry of listEntries()) {
    if (entry.state === 'refused' && !entry.gone) {
      save(keyOf(entry.sessionId, entry.exerciseId), { ...entry, state: 'waiting', message: null })
      changed = true
    }
  }
  if (changed) {
    notify()
  }
}

export function setTrouble(value: boolean): void {
  if (trouble !== value) {
    trouble = value
    notify()
  }
}

export function belongsTo(entry: OutboxEntry, userId: string | null): boolean {
  return entry.owner !== null && entry.owner === userId
}

export function entriesForSession(sessionId: string, userId: string | null): OutboxEntry[] {
  return listEntries().filter(
    (entry) => entry.sessionId === sessionId && (entry.owner === null || belongsTo(entry, userId)),
  )
}

export function waitingCount(sessionId: string, userId: string | null): number {
  return entriesForSession(sessionId, userId).filter((entry) => entry.state === 'waiting').length
}

export function pendingCount(sessionId: string, userId: string | null): number {
  return entriesForSession(sessionId, userId).length
}

function unsentCount(entry: OutboxEntry): number {
  return Math.max(1, entry.sets.length - entry.base.length)
}

export function summarize(sessionId: string, userId: string | null): OutboxSummary {
  const summary: OutboxSummary = {
    waiting: 0,
    refused: 0,
    conflict: 0,
    memoryOnly: false,
    trouble,
  }
  for (const entry of entriesForSession(sessionId, userId)) {
    summary[entry.state] += unsentCount(entry)
    if (memory.has(keyOf(entry.sessionId, entry.exerciseId))) {
      summary.memoryOnly = true
    }
  }
  return summary
}

export function summaryKey(sessionId: string, userId: string | null): string {
  const summary = summarize(sessionId, userId)
  return [summary.waiting, summary.refused, summary.conflict, summary.memoryOnly ? 1 : 0, summary.trouble ? 1 : 0].join(
    ',',
  )
}

export function parseSummaryKey(key: string): OutboxSummary {
  const [waiting, refused, conflict, memoryOnly, troubled] = key.split(',').map(Number)
  return { waiting, refused, conflict, memoryOnly: memoryOnly === 1, trouble: troubled === 1 }
}

function onStorage(event: StorageEvent): void {
  if (event.key === null || event.key.startsWith(PREFIX)) {
    notify()
  }
}

export function subscribeOutbox(listener: () => void): () => void {
  listeners.add(listener)
  if (!storageListening) {
    window.addEventListener('storage', onStorage)
    storageListening = true
  }
  return () => {
    listeners.delete(listener)
    if (listeners.size === 0 && storageListening) {
      window.removeEventListener('storage', onStorage)
      storageListening = false
    }
  }
}

const resetHooks = new Set<() => void>()

export function onOutboxReset(hook: () => void): void {
  resetHooks.add(hook)
}

export function resetOutbox(): void {
  for (const hook of resetHooks) {
    hook()
  }
  memory.clear()
  confirmed.clear()
  trouble = false
  notify()
}

export function mergeWaitingSets(
  exercises: ActiveSession['exercises'],
  sessionId: string,
  userId: string | null,
): ActiveSession['exercises'] {
  const waiting = entriesForSession(sessionId, userId)
  if (waiting.length === 0) {
    return exercises
  }
  const merged = exercises.map((item) => {
    const entry = waiting.find((candidate) => candidate.exerciseId === item.exerciseId)
    return entry ? { ...item, sets: setsToSession(entry.sets) } : item
  })
  const added = waiting
    .filter((entry) => !exercises.some((item) => item.exerciseId === entry.exerciseId))
    .map((entry) => ({ exerciseId: entry.exerciseId, sets: setsToSession(entry.sets) }))
  return [...merged, ...added]
}
