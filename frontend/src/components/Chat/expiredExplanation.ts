import type { ChatSuggestion } from './useChat'

export function expiredExplanation(suggestion: ChatSuggestion): string {
  if (suggestion.workoutDeleted) {
    return `${suggestion.workoutName} was deleted.`
  }
  const retry = 'Ask the coach again to get an up to date proposal.'
  return suggestion.editedSinceProposed
    ? `${suggestion.workoutName} was edited after this was suggested. ${retry}`
    : retry
}
