import { apiClient } from './client'
import type { Schema } from './schema'

export type BestSet = Schema<'BestSetDto'>

export type ProgressPoint = Schema<'ExerciseProgressDto'>

export type ExerciseProgress = Schema<'ExerciseProgressResponseDto'>

function localTimeZone(): string | undefined {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || undefined
  } catch {
    return undefined
  }
}

export type ProgressRange = 'ThreeMonths' | 'OneYear' | 'All'

export function getExerciseProgress(
  exerciseId: string,
  signal?: AbortSignal,
  range?: ProgressRange,
): Promise<ExerciseProgress> {
  const params = new URLSearchParams()
  const timeZone = localTimeZone()
  if (timeZone) params.set('timeZone', timeZone)
  if (range) params.set('range', range)
  const query = params.size > 0 ? `?${params.toString()}` : ''
  return apiClient.get<ExerciseProgress>(`/api/exercises/${exerciseId}/progress${query}`, signal)
}
