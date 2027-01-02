import { ChevronLeft, ChevronRight } from 'lucide-react'
import type { SessionHistory } from '../../api/sessionHistory'
import { Button } from '../../components/ui/Button'
import { DATE_LOCALE } from '../../lib/dateLocale'
import { dateKey, dayLabel, monthLabel, sameMonthDay, startOfMonth } from './historyDates'

const weekday = new Intl.DateTimeFormat(DATE_LOCALE, { weekday: 'short' })

interface HistoryCalendarProps {
  month: Date
  today: string
  selected: number | null
  days: SessionHistory['days']
  loading: boolean
  onDay: (day: number) => void
  onShift: (shift: number) => void
  onToday: () => void
}

export function HistoryCalendar({
  month,
  today,
  selected,
  days,
  loading,
  onDay,
  onShift,
  onToday,
}: HistoryCalendarProps) {
  const offset = (month.getDay() + 6) % 7
  const length = sameMonthDay(startOfMonth(month, 1), 0).getDate()
  const counts = new Map(days.map(({ date, count }) => [date, count]))

  return (
    <section className="history-panel" aria-label="Workout calendar">
      <div className="history-panel__head">
        <h2>{monthLabel.format(month)}</h2>
        <div className="history-calendar__controls">
          <Button variant="secondary" aria-label="Previous month" onClick={() => onShift(-1)}>
            <ChevronLeft size={18} aria-hidden="true" />
          </Button>
          <Button variant="secondary" onClick={onToday}>
            Today
          </Button>
          <Button variant="secondary" aria-label="Next month" onClick={() => onShift(1)}>
            <ChevronRight size={18} aria-hidden="true" />
          </Button>
        </div>
      </div>
      <div className="history-calendar__days" aria-busy={loading}>
        {Array.from({ length: 7 }, (_, index) => {
          const label = weekday.format(new Date(2024, 0, index + 1))
          return (
            <span key={label} className="history-calendar__weekday" aria-hidden="true">
              {label}
            </span>
          )
        })}
        {Array.from({ length: length }, (_, index) => {
          const day = index + 1
          const date = sameMonthDay(month, day)
          const key = dateKey(date)
          const count = counts.get(key) ?? 0
          return (
            <button
              type="button"
              key={key}
              className="history-calendar__day"
              style={day === 1 ? { gridColumnStart: offset + 1 } : undefined}
              aria-label={`${dayLabel.format(date)}${count > 0 ? `, ${count} ${count === 1 ? 'workout' : 'workouts'}` : ''}`}
              aria-current={key === today ? 'date' : undefined}
              aria-pressed={selected === day}
              data-filled={count > 0 || undefined}
              onClick={() => onDay(day)}
            >
              {day}
            </button>
          )
        })}
      </div>
      <p className="history-calendar__legend">Workout logged</p>
    </section>
  )
}
