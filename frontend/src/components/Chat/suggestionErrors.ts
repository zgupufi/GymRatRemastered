import { ApiError } from '../../api/client'
import type { CoachSuggestion } from '../../api/coach'
import { friendlyErrorMessage } from '../../api/errors'

export const STALE_CODE = 'BLException_CoachService_SuggestionStale'

export const NOT_PENDING_CODE = 'BLException_CoachService_SuggestionNotPending'

export const NOT_FOUND_CODE = 'BLException_CoachService_SuggestionNotFound'

export const OUTDATED_CODE = 'BLException_CoachService_SuggestionOutdated'

const NOT_IN_WORKOUT_CODE = 'BLException_CoachService_ExerciseNotInWorkout'

const ASK_AGAIN = 'Ask the coach again.'

export function suggestionErrorMessage(error: unknown, suggestion?: CoachSuggestion): string {
  if (error instanceof ApiError) {
    switch (error.code) {
      case STALE_CODE:
        return `The workout changed after this was suggested. ${ASK_AGAIN}`
      case NOT_PENDING_CODE:
        return 'This suggestion was already answered or has expired.'
      case NOT_FOUND_CODE:
        return 'This suggestion is no longer available.'
      case OUTDATED_CODE:
        return `Your training changed after this was suggested. ${ASK_AGAIN}`
      case NOT_IN_WORKOUT_CODE:
        return suggestion
          ? `${suggestion.exerciseName} is no longer in ${suggestion.workoutName}.`
          : 'That exercise is no longer in the workout.'
    }
  }
  if (error instanceof ApiError && error.code?.startsWith('BLException_CoachService_')) {
    return `The coach could not do that. ${ASK_AGAIN}`
  }
  return error instanceof ApiError && error.code && error.status >= 400 && error.status < 500
    ? error.message
    : friendlyErrorMessage(error)
}
