const STORAGE_KEY = 'gymrat_workout_position'

export function rememberPosition(sessionId: string, exerciseId: string): void {
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify({ sessionId, exerciseId }))
  } catch {
    return
  }
}

export function recallPosition(sessionId: string): string | null {
  try {
    const stored = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? 'null') as {
      sessionId?: unknown
      exerciseId?: unknown
    } | null
    return stored?.sessionId === sessionId && typeof stored.exerciseId === 'string' ? stored.exerciseId : null
  } catch {
    return null
  }
}

export function forgetPosition(): void {
  try {
    localStorage.removeItem(STORAGE_KEY)
  } catch {
    return
  }
}
