import type { PendingRating } from '../api/sessions'

export const noPendingRating: PendingRating = {
  sessionId: null,
  workoutName: null,
  finishedAt: null,
  recordedDurationSeconds: null,
  durationNeedsCheck: false,
  isDue: false,
  exercises: [],
}
