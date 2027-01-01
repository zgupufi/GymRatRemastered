import { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Activity, ChartNoAxesColumn, Search } from 'lucide-react'
import { ApiError } from '../../api/client'
import { getExercise, searchExercises, type Exercise } from '../../api/exercises'
import { WeightUnit } from '../../api/auth'
import { getExerciseProgress, type ProgressPoint, type ProgressRange } from '../../api/progress'
import { getSessionDetail, getSessionHistory } from '../../api/sessionHistory'
import { getSplit } from '../../api/split'
import { getWorkout } from '../../api/workouts'
import { useAuth } from '../../auth/AuthContext'
import { ProgressChart } from '../../components/Progression/ProgressChart'
import { Button } from '../../components/ui/Button'
import { Card } from '../../components/ui/Card'
import { Input } from '../../components/ui/Input'
import { formatFullDate } from '../../components/Progression/chartMath'
import { SegmentedControl } from '../../components/ui/SegmentedControl'
import { Spinner } from '../../components/ui/Spinner'
import { useDebouncedValue } from '../../hooks/useDebouncedValue'
import { displayWeight, unitLabel } from '../../lib/weight'
import './ProgressionPage.css'

const SEARCH_DELAY_MS = 300
const SUGGESTION_COUNT = 6
const TODAY_COUNT = 5
const RECENT_DAYS = 28
const RANGES: { value: ProgressRange; label: string }[] = [
  { value: 'ThreeMonths', label: '3 months' },
  { value: 'OneYear', label: '1 year' },
  { value: 'All', label: 'All' },
]

function readRange(value: string | null): ProgressRange {
  return RANGES.find((range) => range.value === value)?.value ?? 'OneYear'
}

function dayText(date: Date): string {
  const pad = (value: number) => String(value).padStart(2, '0')
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`
}

interface Choice {
  id: string
  name: string
  isArchived?: boolean
}

type SuggestionState =
  { status: 'error'; term: string } | { status: 'loaded'; term: string; items: Exercise[]; total: number }

type NameState = { id: string; choice: Choice | null; failed?: boolean }

interface Quick {
  heading: string
  label: string
  items: Choice[]
}

type ProgressState =
  | { key: string; status: 'error' }
  | { key: string; status: 'loaded'; points: ProgressPoint[]; omittedDays: number; isAssisted: boolean }

function todaySplitDay(): number {
  return ((new Date().getDay() + 6) % 7) + 1
}

export function ProgressionPage() {
  const { user } = useAuth()
  const unit = user?.weightUnit ?? WeightUnit.Kilograms
  const label = unitLabel(unit).toLowerCase()
  const [params, setParams] = useSearchParams()
  const exerciseId = params.get('exercise') ?? ''
  const range = readRange(params.get('range'))
  const [term, setTerm] = useState('')
  const [named, setNamed] = useState<NameState | null>(null)
  const [quick, setQuick] = useState<Quick | null>(null)
  const [suggestions, setSuggestions] = useState<SuggestionState | null>(null)
  const [progress, setProgress] = useState<ProgressState | null>(null)
  const [reloadKey, setReloadKey] = useState(0)
  const debouncedTerm = useDebouncedValue(term.trim(), SEARCH_DELAY_MS)
  const selected = exerciseId && named?.id === exerciseId ? named.choice : null
  const nameLoading = exerciseId !== '' && named?.id !== exerciseId
  const nameFailed = exerciseId !== '' && named?.id === exerciseId && named.failed === true
  const notFound = exerciseId !== '' && named?.id === exerciseId && named.choice === null && !named.failed
  const progressKey = `${exerciseId}|${range}|${reloadKey}`

  useEffect(() => {
    const controller = new AbortController()
    const recent = async (): Promise<Quick | null> => {
      const now = new Date()
      const from = new Date(now.getFullYear(), now.getMonth(), now.getDate() - RECENT_DAYS)
      const to = new Date(now.getFullYear(), now.getMonth(), now.getDate() + 1)
      const history = await getSessionHistory(dayText(from), dayText(to), 1, controller.signal)
      const last = history.items[0]
      if (!last) {
        return null
      }
      const detail = await getSessionDetail(last.id, controller.signal)
      const items = detail.exercises
        .slice(0, TODAY_COUNT)
        .map((entry) => ({ id: entry.exerciseId, name: entry.exerciseName }))
      return items.length > 0 ? { heading: 'From your last workout', label: 'From your last workout', items } : null
    }
    getSplit(controller.signal)
      .then((split) => {
        const workout = split.find((entry) => entry.day === todaySplitDay())?.workout
        return workout ? getWorkout(workout.id, controller.signal) : null
      })
      .then((workout) =>
        workout
          ? {
              heading: "From today's workout",
              label: "From today's workout",
              items: workout.exercises.slice(0, TODAY_COUNT).map((entry) => entry.exercise),
            }
          : recent(),
      )
      .then((result) => setQuick(result))
      .catch(() => undefined)
    return () => controller.abort()
  }, [])

  useEffect(() => {
    if (exerciseId || !debouncedTerm) {
      return
    }
    const controller = new AbortController()
    searchExercises({ term: debouncedTerm, pageSize: SUGGESTION_COUNT, includeArchived: true }, controller.signal)
      .then((result) =>
        setSuggestions({ status: 'loaded', term: debouncedTerm, items: result.items, total: result.totalCount }),
      )
      .catch(() => {
        if (!controller.signal.aborted) {
          setSuggestions({ status: 'error', term: debouncedTerm })
        }
      })
    return () => controller.abort()
  }, [exerciseId, debouncedTerm])

  useEffect(() => {
    if (!exerciseId || named?.id === exerciseId) {
      return
    }
    const controller = new AbortController()
    getExercise(exerciseId, controller.signal)
      .then((exercise) =>
        setNamed({
          id: exerciseId,
          choice: { id: exercise.id, name: exercise.name, isArchived: exercise.isArchived },
        }),
      )
      .catch((error: unknown) => {
        if (!controller.signal.aborted) {
          setNamed({ id: exerciseId, choice: null, failed: !(error instanceof ApiError && error.status === 404) })
        }
      })
    return () => controller.abort()
  }, [exerciseId, named?.id])

  const nameReady = selected !== null

  useEffect(() => {
    if (!exerciseId || !nameReady) {
      return
    }
    const controller = new AbortController()
    const key = `${exerciseId}|${range}|${reloadKey}`
    getExerciseProgress(exerciseId, controller.signal, range)
      .then((result) =>
        setProgress({
          key,
          status: 'loaded',
          points: result.points,
          omittedDays: result.omittedDays,
          isAssisted: result.isAssisted === true,
        }),
      )
      .catch(() => {
        if (!controller.signal.aborted) {
          setProgress({ key, status: 'error' })
        }
      })
    return () => controller.abort()
  }, [exerciseId, nameReady, range, reloadKey])

  const changeTerm = (value: string) => {
    setTerm(value)
    if (exerciseId) {
      setParams(range === 'OneYear' ? {} : { range })
    }
  }

  const choose = (choice: Choice) => {
    if (choice.id === exerciseId) {
      return
    }
    setNamed({ id: choice.id, choice })
    setParams(range === 'OneYear' ? { exercise: choice.id } : { exercise: choice.id, range })
  }

  const changeRange = (next: ProgressRange) => {
    setParams(next === 'OneYear' ? { exercise: exerciseId } : { exercise: exerciseId, range: next }, { replace: true })
  }

  const retry = () => setReloadKey((key) => key + 1)

  const current = progress?.key === progressKey ? progress : null
  const showSuggestions = !exerciseId && term.trim() !== ''
  const searching = suggestions === null || suggestions.term !== term.trim()
  const shownItems = !searching && suggestions.status === 'loaded' ? suggestions.items : []
  const totalMatches = !searching && suggestions.status === 'loaded' ? suggestions.total : 0

  return (
    <main className="page progression-page">
      <header className="page__header">
        <h1>Progress</h1>
        <p>Track your evolution and break plateaus.</p>
      </header>

      <Card tone="material" className="progression-page__panel">
        <div className="progression-page__search">
          <Input
            label="Exercise"
            placeholder="Search exercises…"
            icon={<Search size={18} />}
            value={selected ? selected.name : term}
            onChange={(event) => changeTerm(event.target.value)}
            autoComplete="off"
          />
          {showSuggestions ? (
            <div className="progression-page__suggestions">
              {searching ? <Spinner label="Searching…" /> : null}
              {!searching && suggestions.status === 'error' ? (
                <p role="alert">Could not search exercises. Try again.</p>
              ) : null}
              {!searching && suggestions.status === 'loaded' && suggestions.items.length === 0 ? (
                <p>No exercises found.</p>
              ) : null}
              {shownItems.length > 0 ? (
                <ul aria-label="Matching exercises">
                  {shownItems.map((exercise) => (
                    <li key={exercise.id}>
                      <button type="button" onClick={() => choose(exercise)}>
                        <span className="progression-page__exercise-name">{exercise.name}</span>
                        <span className="progression-page__muscle">
                          {exercise.isArchived ? 'Archived' : exercise.isCustom ? 'Custom' : exercise.mainMuscle}
                        </span>
                      </button>
                    </li>
                  ))}
                </ul>
              ) : null}
              {totalMatches > shownItems.length ? (
                <p>
                  {shownItems.length} of {totalMatches} shown. Keep typing to narrow it down.
                </p>
              ) : null}
            </div>
          ) : null}
        </div>
        {quick && quick.items.length > 0 ? (
          <section className="progression-page__today" aria-label={quick.label}>
            <h2>{quick.heading}</h2>
            <div>
              {quick.items.map((choice) => (
                <button
                  key={choice.id}
                  type="button"
                  className="progression-page__pill"
                  aria-pressed={choice.id === exerciseId}
                  onClick={() => choose(choice)}
                >
                  {choice.name}
                </button>
              ))}
            </div>
          </section>
        ) : null}
      </Card>

      {!exerciseId ? (
        <p className="progression-page__hint">
          Search for an exercise to see how your estimated one-rep max has changed.
        </p>
      ) : null}

      {nameLoading ? <Spinner label="Loading exercise…" /> : null}

      {nameFailed ? (
        <div className="progression-page__empty" role="alert">
          <strong>Could not load this exercise</strong>
          <p>Check your connection and try again.</p>
          <Button size="sm" variant="secondary" onClick={() => setNamed(null)}>
            Try again
          </Button>
        </div>
      ) : null}

      {notFound ? (
        <p className="progression-page__hint" role="alert">
          Exercise not found.
        </p>
      ) : null}

      {selected ? (
        <Card tone="material" className="progression-page__panel">
          <header className="progression-page__result-header">
            <div>
              <h2>{selected.name}</h2>
              {selected.isArchived ? <p>Archived</p> : null}
              <p>Estimated 1 rep max, {label}</p>
            </div>
            {current?.status === 'loaded' && current.points.length > 1 ? (
              <Summary points={current.points} unit={unit} />
            ) : null}
          </header>
          <SegmentedControl label="Period" options={RANGES} value={range} onChange={changeRange} />
          {current === null ? <Spinner label="Loading progress…" /> : null}
          {current?.status === 'error' ? (
            <div className="progression-page__empty" role="alert">
              <strong>Could not load your progress</strong>
              <p>Check your connection and try again.</p>
              <Button size="sm" variant="secondary" onClick={retry}>
                Try again
              </Button>
            </div>
          ) : null}
          {current?.status === 'loaded' && current.isAssisted ? (
            <div className="progression-page__empty">
              <span className="progression-page__icon" aria-hidden="true">
                <Activity size={22} />
              </span>
              <strong>Not available for assisted exercises</strong>
              <p>The help is not a load, so your strength can&apos;t be estimated from it.</p>
            </div>
          ) : null}
          {current?.status === 'loaded' &&
          !current.isAssisted &&
          current.points.length === 0 &&
          current.omittedDays > 0 ? (
            <div className="progression-page__empty">
              <span className="progression-page__icon" aria-hidden="true">
                <Activity size={22} />
              </span>
              <strong>Not enough data to estimate</strong>
              <p>
                Strength can&apos;t be estimated from sets above 12 reps. Log a set of 12 reps or fewer with an effort
                rating to see your progress.
              </p>
            </div>
          ) : null}
          {current?.status === 'loaded' &&
          !current.isAssisted &&
          current.points.length === 0 &&
          current.omittedDays === 0 ? (
            <div className="progression-page__empty">
              <span className="progression-page__icon" aria-hidden="true">
                <Activity size={22} />
              </span>
              {range === 'All' ? (
                <>
                  <strong>No data yet</strong>
                  <p>Complete this exercise in a workout and its progress will appear here.</p>
                </>
              ) : (
                <>
                  <strong>No sessions in this period</strong>
                  <Button size="sm" variant="secondary" onClick={() => changeRange('All')}>
                    Show all
                  </Button>
                </>
              )}
            </div>
          ) : null}
          {current?.status === 'loaded' && current.points.length === 1 ? (
            <div className="progression-page__empty">
              <span className="progression-page__icon" aria-hidden="true">
                <ChartNoAxesColumn size={22} />
              </span>
              <strong>
                {displayWeight(current.points[0].bestSet.weightKg, unit)} {label} × {current.points[0].bestSet.reps}
              </strong>
              <p>
                {current.points[0].isLowConfidence ? 'Rough estimate, no effort rating logged:' : 'Estimated 1 rep max'}{' '}
                {displayWeight(current.points[0].estimatedOneRepMax, unit)} {label}. Log one more session with this
                exercise to see your trend.
              </p>
            </div>
          ) : null}
          {current?.status === 'loaded' && current.points.length > 1 ? (
            <ProgressChart
              key={`${selected.id}|${range}`}
              exerciseName={selected.name}
              points={current.points}
              unit={unit}
            />
          ) : null}
          {current?.status === 'loaded' && current.points.length > 0 && current.omittedDays > 0 ? (
            <p className="progression-page__footnote">Days without a usable set aren&apos;t shown.</p>
          ) : null}
        </Card>
      ) : null}
    </main>
  )
}

function Summary({ points, unit }: { points: ProgressPoint[]; unit: WeightUnit }) {
  const label = unitLabel(unit).toLowerCase()
  const first = displayWeight(points[0].estimatedOneRepMax, unit)
  const last = displayWeight(points[points.length - 1].estimatedOneRepMax, unit)
  const change = Math.round((last - first) * 100) / 100
  return (
    <dl className="progression-page__summary">
      <div>
        <dd>
          {last} {label}
        </dd>
        <dt>{points[points.length - 1].isLowConfidence ? 'Current (rough estimate)' : 'Current'}</dt>
      </div>
      <div>
        <dd className={change >= 0 ? 'progression-page__gain' : undefined}>
          {change > 0 ? '+' : ''}
          {change} {label}
        </dd>
        <dt>
          Since {formatFullDate(points[0].date)}
          {points[0].isLowConfidence || points[points.length - 1].isLowConfidence ? ' (rough)' : ''}
        </dt>
      </div>
    </dl>
  )
}
