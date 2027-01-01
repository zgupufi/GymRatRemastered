import { useCallback, useEffect, useRef, useState } from 'react'
import { assignSplitDay, getSplit } from '../../api/split'
import { getWorkoutSummaries, type WorkoutSummary } from '../../api/workouts'
import { DayCard } from '../../components/Split/DayCard'
import { Button } from '../../components/ui/Button'
import { ButtonLink } from '../../components/ui/ButtonLink'
import { Spinner } from '../../components/ui/Spinner'
import { useToast } from '../../components/ui/ToastContext'
import { useWorkoutsChanged } from '../../lib/workoutsChanged'
import { DAY_NAMES } from '../../lib/dayNames'
import './SplitPage.css'

const MAX_WORKOUTS = 100

type Selection = Record<number, string | null>

type State =
  { status: 'loading' } | { status: 'error' } | { status: 'loaded'; workouts: WorkoutSummary[]; saved: Selection }

function todayNumber(): number {
  const jsDay = new Date().getDay()
  return jsDay === 0 ? 7 : jsDay
}

type SaveStatus = 'idle' | 'saving' | 'saved' | 'error'

const STATUS_TEXT: Record<SaveStatus, string> = {
  idle: '',
  saving: 'Saving…',
  saved: 'Saved',
  error: 'Could not save. Your last change was undone.',
}

export function SplitPage() {
  const { showToast } = useToast()
  const [state, setState] = useState<State>({ status: 'loading' })
  const [selection, setSelection] = useState<Selection>({})
  const [reloadKey, setReloadKey] = useState(0)
  const [status, setStatus] = useState<SaveStatus>('idle')
  const todayRef = useRef<HTMLLIElement>(null)
  const selectionRef = useRef<Selection>({})
  const savedRef = useRef<Selection>({})
  const queues = useRef(new Map<number, Promise<void>>())
  const pending = useRef(0)
  const failed = useRef(false)
  const reloadWaiting = useRef(false)
  const saveEpoch = useRef(0)
  const today = todayNumber()

  const reload = useCallback(() => {
    if (pending.current > 0) {
      reloadWaiting.current = true
      return
    }
    setReloadKey((key) => key + 1)
  }, [])
  useWorkoutsChanged(reload)

  useEffect(() => {
    const controller = new AbortController()
    const epoch = saveEpoch.current
    Promise.all([
      getSplit(controller.signal),
      getWorkoutSummaries(
        { sortBy: 'Name', direction: 'Ascending', page: 1, pageSize: MAX_WORKOUTS },
        controller.signal,
      ),
    ])
      .then(([days, workouts]) => {
        if (pending.current > 0 || saveEpoch.current !== epoch) {
          reloadWaiting.current = true
          if (pending.current === 0) {
            reloadWaiting.current = false
            setReloadKey((key) => key + 1)
          }
          return
        }
        const saved: Selection = {}
        for (const day of days) {
          saved[day.day] = day.workout?.id ?? null
        }
        savedRef.current = saved
        selectionRef.current = saved
        setSelection(saved)
        setState({ status: 'loaded', workouts: workouts.items, saved })
      })
      .catch(() => {
        if (!controller.signal.aborted) {
          setState((current) => (current.status === 'loaded' ? current : { status: 'error' }))
        }
      })
    return () => controller.abort()
  }, [reloadKey])

  const loaded = state.status === 'loaded'

  useEffect(() => {
    if (loaded) {
      const reduceMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
      todayRef.current?.scrollIntoView({ behavior: reduceMotion ? 'auto' : 'smooth', block: 'center' })
    }
  }, [loaded])

  const saveDay = useCallback(
    (day: number) => {
      const previous = queues.current.get(day) ?? Promise.resolve()
      pending.current += 1
      saveEpoch.current += 1
      setStatus('saving')
      const next = previous.then(async () => {
        const wanted = selectionRef.current[day] ?? null
        if (wanted === (savedRef.current[day] ?? null)) {
          return
        }
        try {
          await assignSplitDay(day, wanted)
          savedRef.current = { ...savedRef.current, [day]: wanted }
        } catch {
          failed.current = true
          const stored = savedRef.current[day] ?? null
          if ((selectionRef.current[day] ?? null) === wanted) {
            selectionRef.current = { ...selectionRef.current, [day]: stored }
            setSelection(selectionRef.current)
          }
          showToast('error', `Could not save ${DAY_NAMES[day - 1]}. Your last change was undone.`)
        }
      })
      queues.current.set(day, next)
      void next.then(() => {
        pending.current -= 1
        saveEpoch.current += 1
        if (pending.current > 0) {
          return
        }
        setStatus(failed.current ? 'error' : 'saved')
        failed.current = false
        if (reloadWaiting.current) {
          reloadWaiting.current = false
          setReloadKey((key) => key + 1)
        }
      })
    },
    [showToast],
  )

  const choose = (day: number, workoutId: string | null) => {
    selectionRef.current = { ...selectionRef.current, [day]: workoutId }
    setSelection(selectionRef.current)
    saveDay(day)
  }

  return (
    <main className="page split-page">
      <header className="page__header split-page__header">
        <div>
          <h1>Split</h1>
          <p>Assign a workout to each day of the week, or leave it as a rest day.</p>
        </div>
        <p className="split-page__status" role="status" data-status={status}>
          {STATUS_TEXT[status]}
        </p>
      </header>

      {state.status === 'loading' ? <Spinner label="Loading your split…" /> : null}
      {state.status === 'error' ? (
        <div className="split-page__empty" role="alert">
          <strong>Could not load your split</strong>
          <p>Check your connection and try again.</p>
          <Button size="sm" variant="secondary" onClick={reload}>
            Try again
          </Button>
        </div>
      ) : null}
      {state.status === 'loaded' && state.workouts.length === 0 ? (
        <div className="split-page__empty">
          <strong>No workouts to assign yet</strong>
          <p>Create a workout first, then come back to plan your week.</p>
          <ButtonLink to="/workouts" size="sm" variant="secondary">
            Create a workout
          </ButtonLink>
        </div>
      ) : null}
      {state.status === 'loaded' ? (
        <ul className="split-page__grid">
          {DAY_NAMES.map((name, index) => {
            const day = index + 1
            return (
              <DayCard
                key={day}
                ref={day === today ? todayRef : undefined}
                name={name}
                isToday={day === today}
                workouts={state.workouts}
                workoutId={selection[day] ?? null}
                onChange={(workoutId) => choose(day, workoutId)}
              />
            )
          })}
        </ul>
      ) : null}
    </main>
  )
}
