export const monthLabel = new Intl.DateTimeFormat(undefined, { month: 'long', year: 'numeric' })
export const dayLabel = new Intl.DateTimeFormat(undefined, { weekday: 'long', month: 'long', day: 'numeric' })
export const dateLabel = new Intl.DateTimeFormat(undefined, {
  weekday: 'short',
  month: 'short',
  day: 'numeric',
  hour: 'numeric',
  minute: '2-digit',
})
export const detailDateLabel = new Intl.DateTimeFormat(undefined, { dateStyle: 'full', timeStyle: 'short' })

export function startOfMonth(date: Date, shift = 0): Date {
  return new Date(date.getFullYear(), date.getMonth() + shift, 1)
}

export function sameMonthDay(month: Date, day: number): Date {
  return new Date(month.getFullYear(), month.getMonth(), day)
}

export function dateKey(date: Date): string {
  const pad = (value: number) => String(value).padStart(2, '0')
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`
}

export function sessionDate(startedAt: string, durationSeconds: number | null, formatter: Intl.DateTimeFormat): string {
  const date = formatter.format(new Date(startedAt))
  if (durationSeconds === null) return date
  const minutes = Math.floor(durationSeconds / 60)
  return `${date} · ${minutes > 0 ? `${minutes} min` : `${durationSeconds} sec`}`
}
