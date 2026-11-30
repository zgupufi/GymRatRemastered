import type { CoachSuggestion } from '../../api/coach'

export function isWorkoutProposal(suggestion: CoachSuggestion): boolean {
  return suggestion.kind === 'ReplaceExercises' || suggestion.kind === 'DeleteWorkout'
}
