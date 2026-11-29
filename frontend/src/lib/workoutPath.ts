export const WORKOUT_PATH = '/workout'

export function workoutPath(sessionId: string): string {
  return `${WORKOUT_PATH}/${sessionId}`
}

export function isWorkoutPath(pathname: string): boolean {
  return pathname === WORKOUT_PATH || pathname.startsWith(`${WORKOUT_PATH}/`)
}
