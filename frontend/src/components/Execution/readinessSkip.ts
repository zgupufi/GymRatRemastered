const STORAGE_KEY = 'gymrat_readiness_skipped'

export function rememberReadinessSkip(sessionId: string): void {
  try {
    localStorage.setItem(STORAGE_KEY, sessionId)
  } catch {
    return
  }
}

export function isReadinessSkipped(sessionId: string): boolean {
  try {
    return localStorage.getItem(STORAGE_KEY) === sessionId
  } catch {
    return false
  }
}
