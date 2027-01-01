import { ApiError } from '../api/client'

const WORKOUT_CHANGED_CODE = 'BLException_WorkoutsService_WorkoutChanged'

export const WORKOUT_CHANGED_TEXT = 'This workout was changed on another device.'

export function isWorkoutChangedError(error: unknown): boolean {
  return error instanceof ApiError && error.code === WORKOUT_CHANGED_CODE
}
