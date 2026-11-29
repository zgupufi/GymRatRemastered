const STORAGE_KEY = 'gymrat_workout_position'

export function rememberPosition(sessionId: string, index: number): void {
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify({ sessionId, index }))
  } catch {
    return
  }
}

export function recallPosition(sessionId: string, total: number): number | null {
  try {
    const stored = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? 'null') as {
      sessionId?: unknown
      index?: unknown
    } | null
    const index = stored?.index
    return stored?.sessionId === sessionId &&
      typeof index === 'number' &&
      Number.isInteger(index) &&
      index >= 0 &&
      index < total
      ? index
      : null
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
