const STORAGE_KEY = 'gymrat_rating_dismissed'
const REMEMBERED = 10

export function dismissedRatings(): string[] {
  try {
    const stored: unknown = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '[]')
    return Array.isArray(stored) ? stored.filter((item): item is string => typeof item === 'string') : []
  } catch {
    return []
  }
}

export function rememberRatingDismissed(sessionId: string): void {
  try {
    const next = [...dismissedRatings().filter((item) => item !== sessionId), sessionId].slice(-REMEMBERED)
    localStorage.setItem(STORAGE_KEY, JSON.stringify(next))
  } catch {
    return
  }
}
