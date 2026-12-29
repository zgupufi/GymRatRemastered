export function formatClock(totalSeconds: number): string {
  const safe = Math.max(0, Math.floor(totalSeconds))
  const minutes = Math.floor(safe / 60)
  const seconds = safe % 60
  return `${String(minutes).padStart(2, '0')}:${String(seconds).padStart(2, '0')}`
}

const AGO_LIMIT_SECONDS = 600

export function restOverAgo(finishedAt: number, now: number): string {
  const seconds = Math.max(0, Math.floor((now - finishedAt) / 1000))
  return seconds >= AGO_LIMIT_SECONDS ? 'Rest over, over 10 min ago' : `Rest over, ${formatClock(seconds)} ago`
}
