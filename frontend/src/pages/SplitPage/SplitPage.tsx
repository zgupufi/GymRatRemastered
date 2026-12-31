import { useEffect, useMemo, useRef, useState } from 'react'
import { Check } from 'lucide-react'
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
const DAY_NUMBERS = DAY_NAMES.map((_, index) => index + 1)

type Selection = Record<number, string | null>

type State =
  { status: 'loading' } | { status: 'error' } | { status: 'loaded'; workouts: WorkoutSummary[]; saved: Selection }

function todayNumber(): number {
  const jsDay = new Date().getDay()
  return jsDay === 0 ? 7 : jsDay
}

export function SplitPage() {
  const { showToast } = useToast()
  const [state, setState] = useState<State>({ status: 'loading' })
  const [selection, setSelection] = useState<Selection>({})
  const [reloadKey, setReloadKey] = useState(0)
  const [saving, setSaving] = useState(false)
  const todayRef = useRef<HTMLLIElement>(null)
  const selectionRef = useRef<Selection>({})
  const savedRef = useRef<Selection | null>(null)
  const saveEpoch = useRef(0)
  const [conflictDays, setConflictDays] = useState<number[]>([])
  const [removedNotes, setRemovedNotes] = useState<string[]>([])
  const today = todayNumber()
  useWorkoutsChanged(() => setReloadKey((key) => key + 1))

  useEffect(() => {
    selectionRef.current = selection
  }, [selection])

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
        if (saveEpoch.current !== epoch) {
          setReloadKey((key) => key + 1)
          return
        }
        const saved: Selection = {}
        for (const day of days) {
          saved[day.day] = day.workout?.id ?? null
        }
        const previous = savedRef.current
        const known = new Set(workouts.items.map((workout) => workout.id))
        const next: Selection = { ...saved }
        const conflicts: number[] = []
        const removed: string[] = []
        if (previous) {
          for (const day of DAY_NUMBERS) {
            const chosen = selectionRef.current[day] ?? null
            if (chosen === (previous[day] ?? null)) {
              continue
            }
            if (chosen === null || known.has(chosen)) {
              next[day] = chosen
              if ((saved[day] ?? null) !== (previous[day] ?? null) && (saved[day] ?? null) !== chosen) {
                conflicts.push(day)
              }
            } else {
              removed.push(`The workout you chose for ${DAY_NAMES[day - 1]} was deleted. The day shows what is stored.`)
            }
          }
        }
        savedRef.current = saved
        setConflictDays((current) => [...new Set([...current, ...conflicts])])
        if (removed.length > 0) {
          setRemovedNotes(removed)
        }
        setSelection(next)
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

  const changedDays = useMemo(() => {
    if (state.status !== 'loaded') {
      return []
    }
    return DAY_NUMBERS.filter((day) => (selection[day] ?? null) !== (state.saved[day] ?? null))
  }, [state, selection])

  const save = async () => {
    if (state.status !== 'loaded') {
      return
    }
    setSaving(true)
    saveEpoch.current += 1
    try {
      await Promise.all(changedDays.map((day) => assignSplitDay(day, selection[day] ?? null)))
      const savedDays: Selection = {}
      for (const day of changedDays) {
        savedDays[day] = selection[day] ?? null
      }
      savedRef.current = { ...savedRef.current, ...savedDays }
      setRemovedNotes([])
      setState((current) =>
        current.status === 'loaded' ? { ...current, saved: { ...current.saved, ...savedDays } } : current,
      )
      showToast('success', 'Split saved')
    } catch {
      showToast('error', 'Could not save your split. Try again.')
    } finally {
      saveEpoch.current += 1
      setSaving(false)
    }
  }

  const notes = useMemo(() => {
    if (state.status !== 'loaded') {
      return []
    }
    const coachNotes = conflictDays
      .filter((day) => (selection[day] ?? null) !== (state.saved[day] ?? null))
      .map((day) => {
        const coachName = state.workouts.find((workout) => workout.id === state.saved[day])?.name ?? 'a rest day'
        return `The coach changed ${DAY_NAMES[day - 1]} to ${coachName}. Your choice is kept until you save.`
      })
    return [...coachNotes, ...removedNotes]
  }, [state, selection, conflictDays, removedNotes])

  return (
    <main className="page split-page">
      <header className="page__header split-page__header">
        <div>
          <h1>Split</h1>
          <p>Assign a workout to each day of the week, or leave it as a rest day.</p>
        </div>
        <Button onClick={save} loading={saving} disabled={state.status !== 'loaded' || changedDays.length === 0}>
          <Check size={18} aria-hidden="true" />
          Save split
        </Button>
      </header>

      {notes.length > 0 ? (
        <div className="split-page__note" role="status">
          {notes.map((note) => (
            <p key={note}>{note}</p>
          ))}
        </div>
      ) : null}

      {state.status === 'loading' ? <Spinner label="Loading your split…" /> : null}
      {state.status === 'error' ? (
        <div className="split-page__empty" role="alert">
          <strong>Could not load your split</strong>
          <p>Check your connection and try again.</p>
          <Button size="sm" variant="secondary" onClick={() => setReloadKey((key) => key + 1)}>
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
                onChange={(workoutId) => {
                  setRemovedNotes([])
                  setSelection((current) => ({ ...current, [day]: workoutId }))
                }}
              />
            )
          })}
        </ul>
      ) : null}
    </main>
  )
}
