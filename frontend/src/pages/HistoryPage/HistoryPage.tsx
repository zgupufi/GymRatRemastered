import { useEffect, useRef, useState } from 'react'
import { ChevronRight } from 'lucide-react'
import { WeightUnit } from '../../api/auth'
import { getSessionHistory, type SessionHistory, type SessionSummary } from '../../api/sessionHistory'
import { useAuth } from '../../auth/AuthContext'
import { Button } from '../../components/ui/Button'
import { useToast } from '../../components/ui/ToastContext'
import { HistoryCalendar } from './HistoryCalendar'
import { HistorySession } from './HistorySession'
import { dateKey, dateLabel, dayLabel, sameMonthDay, sessionDate, startOfMonth } from './historyDates'
import './HistoryPage.css'

interface HistoryResult {
  key: string
  data?: SessionHistory
  error?: boolean
}

function useHistoryRange(from: string | null, to: string | null, page: number, revision: number) {
  const key = `${from}/${to}/${page}/${revision}`
  const [result, setResult] = useState<HistoryResult>()
  const [lastRange, setLastRange] = useState<{ from: string; to: string; days: SessionHistory['days'] }>()
  useEffect(() => {
    if (from === null || to === null) return
    const controller = new AbortController()
    void getSessionHistory(from, to, page, controller.signal).then(
      (data) => {
        if (controller.signal.aborted) return
        setResult({ key, data })
        setLastRange({ from, to, days: data.days })
      },
      () => {
        if (!controller.signal.aborted) setResult({ key, error: true })
      },
    )
    return () => controller.abort()
  }, [from, to, page, key])
  return {
    result: result?.key === key ? result : undefined,
    days: lastRange?.from === from && lastRange.to === to ? lastRange.days : [],
  }
}

export function HistoryPage() {
  const { user } = useAuth()
  const { showToast } = useToast()
  const [month, setMonth] = useState(() => startOfMonth(new Date()))
  const [today, setToday] = useState(() => dateKey(new Date()))
  const [selected, setSelected] = useState<number | null>(null)
  const [page, setPage] = useState(1)
  const [revision, setRevision] = useState(0)
  const [session, setSession] = useState<SessionSummary | null>(null)
  const listHeading = useRef<HTMLHeadingElement>(null)
  const day = selected === null ? null : sameMonthDay(month, selected)
  const monthly = useHistoryRange(
    dateKey(month),
    dateKey(startOfMonth(month, 1)),
    selected === null ? page : 1,
    revision,
  )
  const daily = useHistoryRange(
    day && dateKey(day),
    selected === null ? null : dateKey(sameMonthDay(month, selected + 1)),
    page,
    revision,
  )
  const result = day ? daily.result : monthly.result
  const data = result?.data
  const pageCount = data ? Math.ceil(data.totalCount / data.pageSize) : 0

  function changeMonth(next: Date, dayToSelect: number | null = null) {
    setMonth(next)
    setSelected(dayToSelect)
    setPage(1)
  }

  function selectDay(next: number | null) {
    setSelected(next === selected ? null : next)
    setPage(1)
  }

  function refresh() {
    setRevision((value) => value + 1)
  }

  function changePage(next: number) {
    setPage(next)
    listHeading.current?.focus({ preventScroll: true })
  }

  function removeFromList() {
    setSession(null)
    if (data?.items.length === 1 && page > 1) setPage(page - 1)
    refresh()
    requestAnimationFrame(() => listHeading.current?.focus())
    showToast('success', 'Session deleted.')
  }

  return (
    <main className="page history-page">
      <header className="history-page__heading">
        <h1>Workout history</h1>
        <p>Browse and correct completed sessions.</p>
      </header>
      <div className="history-page__columns">
        <HistoryCalendar
          month={month}
          today={today}
          selected={selected}
          days={monthly.days}
          loading={!monthly.result}
          onDay={selectDay}
          onShift={(shift) => changeMonth(startOfMonth(month, shift))}
          onToday={() => {
            const now = new Date()
            setToday(dateKey(now))
            changeMonth(startOfMonth(now), now.getDate())
          }}
        />
        <section className="history-panel" aria-label="Workout sessions">
          <div className="history-panel__head">
            <h2 ref={listHeading} tabIndex={-1}>
              {day ? dayLabel.format(day) : 'Sessions this month'}
            </h2>
            {day && (
              <Button variant="secondary" size="sm" onClick={() => selectDay(null)}>
                Show month
              </Button>
            )}
          </div>
          {day && monthly.result?.error && !result?.error && (
            <p className="history-message" role="status">
              Calendar markers are unavailable.{' '}
              <button type="button" onClick={refresh}>
                Retry
              </button>
            </p>
          )}
          {!result && (
            <p className="history-message" role="status">
              Loading workouts…
            </p>
          )}
          {result?.error && (
            <div className="history-message">
              <p role="alert">Could not load workout history.</p>
              <Button variant="secondary" size="sm" onClick={refresh}>
                Retry
              </Button>
            </div>
          )}
          {data?.items.length === 0 && (
            <p className="history-message">No workouts logged {day ? 'on this day.' : 'this month.'}</p>
          )}
          {data && data.items.length > 0 && (
            <ul className="history-list">
              {data.items.map((entry) => (
                <li key={entry.id}>
                  <button className="history-list__row" type="button" onClick={() => setSession(entry)}>
                    <span>
                      <strong>{entry.workoutName ?? 'Deleted workout'}</strong>
                      <small>{sessionDate(entry.startedAt, entry.durationSeconds, dateLabel)}</small>
                    </span>
                    <ChevronRight size={19} aria-hidden="true" />
                  </button>
                </li>
              ))}
            </ul>
          )}
          {pageCount > 1 && (
            <nav className="history-list__paging" aria-label="Workout history pages">
              <Button variant="secondary" size="sm" disabled={page === 1} onClick={() => changePage(page - 1)}>
                Previous
              </Button>
              <span>
                Page {page} of {pageCount}
              </span>
              <Button variant="secondary" size="sm" disabled={page >= pageCount} onClick={() => changePage(page + 1)}>
                Next
              </Button>
            </nav>
          )}
        </section>
      </div>
      {session && (
        <HistorySession
          entry={session}
          unit={user?.weightUnit ?? WeightUnit.Kilograms}
          onClose={() => setSession(null)}
          onDelete={removeFromList}
        />
      )}
    </main>
  )
}
