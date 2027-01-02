import { apiClient } from './client'
import { toQuery, type ListParams, type PagedResult } from './pagination'
import type { Schema } from './schema'

export type Exercise = Schema<'ExerciseDto'>
export type SaveCustomExerciseRequest = Schema<'SaveCustomExerciseRequest'>

export const MUSCLE_GROUPS: Schema<'MuscleGroup'>[] = [
  'Back',
  'Biceps',
  'Chest',
  'Core',
  'Legs',
  'Shoulders',
  'Triceps',
]
export const EQUIPMENT_OPTIONS: Schema<'Equipment'>[] = [
  'Barbell',
  'Bench',
  'Bodyweight',
  'Cable',
  'Dumbbells',
  'Machine',
]

export type ExerciseSortField = 'Name' | 'MainMuscle' | 'Difficulty'

export interface ExerciseListParams extends ListParams<ExerciseSortField> {
  muscle?: string
  includeArchived?: boolean
}

export function searchExercises(params: ExerciseListParams, signal?: AbortSignal): Promise<PagedResult<Exercise>> {
  const query = new URLSearchParams(toQuery(params))
  if (params.muscle) {
    query.set('muscle', params.muscle)
  }
  if (params.includeArchived) {
    query.set('includeArchived', 'true')
  }
  const text = query.toString()
  return apiClient.get<PagedResult<Exercise>>(`/api/exercises${text ? `?${text}` : ''}`, signal)
}

export function getExercise(id: string, signal?: AbortSignal): Promise<Exercise> {
  return apiClient.get<Exercise>(`/api/exercises/${encodeURIComponent(id)}`, signal)
}

export function createCustomExercise(request: SaveCustomExerciseRequest): Promise<Exercise> {
  return apiClient.post<Exercise>('/api/exercises', request)
}

export function updateCustomExercise(id: string, request: SaveCustomExerciseRequest): Promise<Exercise> {
  return apiClient.patch<Exercise>(`/api/exercises/${encodeURIComponent(id)}`, request)
}

export const ARCHIVED_CUSTOM_EXERCISE_NAME_CODE = 'BLException_ExercisesService_ArchivedCustomExerciseName'

export function restoreCustomExercise(id: string): Promise<void> {
  return apiClient.post(`/api/exercises/${encodeURIComponent(id)}/restore`, {})
}

export function archiveCustomExercise(id: string): Promise<void> {
  return apiClient.delete(`/api/exercises/${encodeURIComponent(id)}`)
}
