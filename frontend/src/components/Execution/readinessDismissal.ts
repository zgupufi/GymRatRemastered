const STORAGE_KEY = 'gymrat_readiness_dismissed'

export function rememberReadinessDismissed(sessionId: string): void {
  try {
    localStorage.setItem(STORAGE_KEY, sessionId)
  } catch {
    return
  }
}

export function isReadinessDismissed(sessionId: string): boolean {
  try {
    return localStorage.getItem(STORAGE_KEY) === sessionId
  } catch {
    return false
  }
}
