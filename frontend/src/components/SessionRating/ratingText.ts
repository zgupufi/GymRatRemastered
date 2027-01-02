export const MINIMUM_MINUTES = 1
export const MAXIMUM_MINUTES = 360

export function formatDuration(totalMinutes: number): string {
  const hours = Math.floor(totalMinutes / 60)
  const minutes = totalMinutes % 60
  if (hours === 0) {
    return `${minutes} min`
  }
  return minutes === 0 ? `${hours} h` : `${hours} h ${minutes} min`
}

export function formatFinishedAt(iso: string, now = new Date()): string {
  const finished = new Date(iso)
  const time = finished.toLocaleTimeString('en-US', { hour: 'numeric', minute: '2-digit' })
  if (finished.toDateString() === now.toDateString()) {
    return `Today, ${time}`
  }
  const day = finished.toLocaleDateString('en-US', { weekday: 'short', month: 'short', day: 'numeric' })
  return `${day}, ${time}`
}

export function parseMinutes(text: string): number | null {
  const minutes = Number(text)
  return Number.isInteger(minutes) && minutes >= MINIMUM_MINUTES && minutes <= MAXIMUM_MINUTES ? minutes : null
}
