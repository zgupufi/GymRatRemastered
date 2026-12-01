const STORAGE_KEY = 'gymrat_rating_dismissed'
const REMEMBERED = 10

function read(): string[] {
  try {
    const stored: unknown = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '[]')
    return Array.isArray(stored) ? stored.filter((item): item is string => typeof item === 'string') : []
  } catch {
    return []
  }
}

export function rememberRatingDismissed(sessionId: string): void {
  try {
    const next = [...read().filter((item) => item !== sessionId), sessionId].slice(-REMEMBERED)
    localStorage.setItem(STORAGE_KEY, JSON.stringify(next))
  } catch {
    return
  }
}

export function isRatingDismissed(sessionId: string): boolean {
  return read().includes(sessionId)
}
