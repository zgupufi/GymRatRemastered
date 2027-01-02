import { apiClient } from './client'
import type { Schema } from './schema'

export type SessionSet = Schema<'SessionSetDto'>

export type LastSessionExercise = Schema<'LastSessionExerciseDto'>

export type LastSession = Schema<'LastSessionDto'>

export type ActiveSession = Schema<'ActiveSessionDto'>

export type SessionSetEntry = Schema<'SessionSetRequest'>

export type ProgressionReason = Schema<'ProgressionReason'>

export type ExerciseTarget = Schema<'ExerciseTargetDto'>

export type ServedTarget = Schema<'ServedTargetRequest'>

export type PendingRating = Schema<'PendingRatingDto'>

const WRITE_TIMEOUT_MS = 15_000
const READINESS_TIMEOUT_MS = 4_000
const READ_TIMEOUT_MS = 15_000

async function getWithLimit<T>(path: string, signal?: AbortSignal): Promise<T> {
  const controller = new AbortController()
  const timer = setTimeout(() => controller.abort(new DOMException('Timed out', 'TimeoutError')), READ_TIMEOUT_MS)
  const cancel = () => controller.abort(signal?.reason)
  if (signal?.aborted) {
    cancel()
  }
  signal?.addEventListener('abort', cancel, { once: true })
  try {
    return await apiClient.get<T>(path, controller.signal)
  } finally {
    clearTimeout(timer)
    signal?.removeEventListener('abort', cancel)
  }
}

export function startSession(workoutId: string): Promise<Schema<'StartSessionResponse'>> {
  return apiClient.post<Schema<'StartSessionResponse'>>(
    '/api/sessions',
    { workoutId } satisfies Schema<'StartSessionRequest'>,
    AbortSignal.timeout(WRITE_TIMEOUT_MS),
  )
}

export function getActiveSession(signal?: AbortSignal): Promise<ActiveSession> {
  return getWithLimit<ActiveSession>('/api/sessions/active', signal)
}

export function saveReadiness(sessionId: string, readiness: number): Promise<void> {
  return apiClient.put(
    `/api/sessions/${sessionId}/readiness`,
    { readiness } satisfies Schema<'SaveReadinessRequest'>,
    AbortSignal.timeout(READINESS_TIMEOUT_MS),
  )
}

export function getPendingRating(skippedSessionIds: string[], signal?: AbortSignal): Promise<PendingRating> {
  const query = new URLSearchParams(skippedSessionIds.map((id) => ['skippedSessionIds', id])).toString()
  return apiClient.get<PendingRating>(`/api/sessions/pending-rating${query ? `?${query}` : ''}`, signal)
}

export function saveSessionRating(sessionId: string, sessionRpe: number, durationMinutes?: number): Promise<void> {
  return apiClient.put(
    `/api/sessions/${sessionId}/rating`,
    (durationMinutes === undefined
      ? { sessionRpe }
      : { sessionRpe, durationMinutes }) satisfies Schema<'SaveSessionRatingRequest'>,
    AbortSignal.timeout(WRITE_TIMEOUT_MS),
  )
}

export function saveJointAches(sessionId: string, exerciseIds: string[]): Promise<void> {
  return apiClient.put(
    `/api/sessions/${sessionId}/joint-aches`,
    { exerciseIds } satisfies Schema<'SaveJointAchesRequest'>,
    AbortSignal.timeout(WRITE_TIMEOUT_MS),
  )
}

export function saveExerciseSets(
  sessionId: string,
  exerciseId: string,
  sets: SessionSetEntry[],
  target?: ServedTarget,
  previousSets?: SessionSetEntry[],
): Promise<void> {
  const body: Schema<'SaveExerciseSetsRequest'> = { sets }
  if (target) {
    body.target = target
  }
  if (previousSets) {
    body.previousSets = previousSets
  }
  return apiClient.put(
    `/api/sessions/${sessionId}/exercises/${exerciseId}/sets`,
    body,
    AbortSignal.timeout(WRITE_TIMEOUT_MS),
  )
}

export function saveCorrectedSets(
  sessionId: string,
  exerciseId: string,
  sets: SessionSetEntry[],
  previousSets: SessionSetEntry[],
  target?: ServedTarget,
): Promise<void> {
  const body: Schema<'CorrectedSetsRequest'> = { sets, previousSets }
  if (target) {
    body.target = target
  }
  return apiClient.put(
    `/api/sessions/${sessionId}/exercises/${exerciseId}/corrected-sets`,
    body,
    AbortSignal.timeout(WRITE_TIMEOUT_MS),
  )
}

export interface RecoveredExercise {
  exerciseId: string
  sets: SessionSetEntry[]
  target?: ServedTarget
}

export function recoverSession(
  sessionId: string,
  workoutId: string,
  workoutName: string,
  startedAt: string,
  exercises: RecoveredExercise[],
): Promise<void> {
  return apiClient.post(
    '/api/sessions/recovered',
    { sessionId, workoutId, workoutName, startedAt, exercises } satisfies Schema<'RecoveredSessionRequest'>,
    AbortSignal.timeout(WRITE_TIMEOUT_MS),
  )
}

export function finishSession(sessionId: string): Promise<void> {
  return apiClient.post(`/api/sessions/${sessionId}/finish`, {}, AbortSignal.timeout(WRITE_TIMEOUT_MS))
}

export function getLastSession(workoutId: string, signal?: AbortSignal): Promise<LastSession> {
  return getWithLimit<LastSession>(`/api/workouts/${workoutId}/last-session`, signal)
}

export function getTargets(workoutId: string, signal?: AbortSignal): Promise<ExerciseTarget[]> {
  return getWithLimit<ExerciseTarget[]>(`/api/workouts/${workoutId}/targets`, signal)
}
