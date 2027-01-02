import { useEffect, useRef, useState } from 'react'
import { motion } from 'motion/react'
import { BookOpen, CalendarDays, Check, ChevronRight, Dumbbell, LineChart, Play, type LucideIcon } from 'lucide-react'
import { Link } from 'react-router-dom'
import { WeightUnit } from '../../api/auth'
import { getLastSession, type LastSession } from '../../api/sessions'
import { getSplit, type SplitDay } from '../../api/split'
import { getWorkout, getWorkoutSummaries, type Workout, type WorkoutSummary } from '../../api/workouts'
import { useAuth } from '../../auth/AuthContext'
import { useActiveWorkout } from '../../components/ActiveWorkout/ActiveWorkoutContext'
import { DeloadList } from '../../components/Deload/DeloadList'
import { PendingRatingPrompt } from '../../components/SessionRating/PendingRatingPrompt'
import { formatDuration } from '../../components/SessionRating/ratingText'
import { Button } from '../../components/ui/Button'
import { ButtonLink } from '../../components/ui/ButtonLink'
import { Spinner } from '../../components/ui/Spinner'
import { spring } from '../../lib/motion'
import { fromKilograms, unitLabel } from '../../lib/weight'
import { WORKOUT_PATH } from '../../lib/workoutPath'
import { useWorkoutsChanged } from '../../lib/workoutsChanged'
import { DAY_NAMES } from '../../lib/dayNames'
import { WorkoutInProgress } from './WorkoutInProgress'
import './DashboardPage.css'

interface JumpLink {
  to: string
  title: string
  icon: LucideIcon
}

const jumpLinks: JumpLink[] = [
  { to: '/workouts', title: 'Workouts', icon: Dumbbell },
  { to: '/split', title: 'Split', icon: CalendarDays },
  { to: '/progress', title: 'Progress', icon: LineChart },
  { to: '/exercises', title: 'Library', icon: BookOpen },
]

const setupSteps = [
  { title: 'Create a workout', description: 'Pick exercises and sets' },
  { title: 'Assign it to days', description: 'Optional, but it powers “today”' },
  { title: 'Log your first session', description: 'Start from today’s card' },
]

type Plan =
  | { kind: 'empty' }
  | { kind: 'today'; workout: Workout; lastSessionAt: string | null }
  | { kind: 'done'; workout: Workout; last: LastSession; next: { dayName: string; workout: WorkoutSummary } | null }
  | { kind: 'unplanned'; workouts: WorkoutSummary[]; hasTrained: boolean }
  | { kind: 'rest'; next: { dayName: string; workout: WorkoutSummary } | null }

type State =
  { status: 'loading' } | { status: 'error' } | { status: 'ready'; plan: Plan; date: string; dayName: string }

const MAX_SHOWN_SECONDS = 4 * 60 * 60

function dayNumber(date: Date): number {
  const jsDay = date.getDay()
  return jsDay === 0 ? 7 : jsDay
}

function nextScheduled(days: SplitDay[], today: number): { dayName: string; workout: WorkoutSummary } | null {
  for (let offset = 1; offset <= 7; offset++) {
    const number = ((today - 1 + offset) % 7) + 1
    const entry = days.find((day) => day.day === number)
    if (entry?.workout) {
      return { dayName: DAY_NAMES[number - 1], workout: entry.workout }
    }
  }
  return null
}

function sameLocalDay(iso: string, now: Date): boolean {
  return new Date(iso).toDateString() === now.toDateString()
}

function sessionTotals(last: LastSession, unit: WeightUnit) {
  const sets = last.exercises.flatMap((entry) => entry.sets)
  const volumeKg = sets.reduce((total, set) => total + set.weightKg * set.reps, 0)
  const reps = sets.reduce((total, set) => total + set.reps, 0)
  return {
    sets: sets.length,
    volume:
      volumeKg > 0 ? `${fromKilograms(volumeKg, unit).toLocaleString('en-US')} ${unitLabel(unit).toLowerCase()}` : null,
    reps,
  }
}

function formatSessionDate(iso: string): string {
  return new Date(iso).toLocaleDateString('en-US', { weekday: 'short', month: 'short', day: 'numeric' })
}

async function loadPlan(signal: AbortSignal, now: Date): Promise<Plan> {
  const [days, summaries] = await Promise.all([
    getSplit(signal),
    getWorkoutSummaries({ sortBy: 'Name', direction: 'Ascending', page: 1, pageSize: 1 }, signal),
  ])
  if (summaries.totalCount === 0) {
    return { kind: 'empty' }
  }
  const today = dayNumber(now)
  const scheduled = days.find((day) => day.day === today)?.workout
  if (!scheduled) {
    const next = nextScheduled(days, today)
    if (next) {
      return { kind: 'rest', next }
    }
    const newest = await getWorkoutSummaries(
      { sortBy: 'CreatedAt', direction: 'Descending', page: 1, pageSize: 5 },
      signal,
    )
    const sessions = await Promise.all(
      newest.items.map((workout) => getLastSession(workout.id, signal).catch(() => null)),
    )
    return {
      kind: 'unplanned',
      workouts: newest.items,
      hasTrained: sessions.some((session) => Boolean(session?.startedAt)),
    }
  }
  const [workout, last] = await Promise.all([
    getWorkout(scheduled.id, signal),
    getLastSession(scheduled.id, signal).catch(() => null),
  ])
  if (last?.startedAt && sameLocalDay(last.startedAt, now)) {
    return { kind: 'done', workout, last, next: nextScheduled(days, today) }
  }
  return { kind: 'today', workout, lastSessionAt: last?.startedAt ?? null }
}

function isStepDone(index: number, plan: Plan): boolean {
  return index === 0 || (index === 2 && plan.kind === 'unplanned' && plan.hasTrained)
}

function DoneTotals({ last, unit }: { last: LastSession; unit: WeightUnit }) {
  const totals = sessionTotals(last, unit)
  return (
    <dl className="dashboard__totals">
      {last.durationSeconds && last.durationSeconds < MAX_SHOWN_SECONDS ? (
        <div>
          <dt>Length</dt>
          <dd>{formatDuration(Math.max(1, Math.round(last.durationSeconds / 60)))}</dd>
        </div>
      ) : null}
      <div>
        <dt>Sets</dt>
        <dd>{totals.sets}</dd>
      </div>
      {totals.volume ? (
        <div>
          <dt>Volume</dt>
          <dd>{totals.volume}</dd>
        </div>
      ) : (
        <div>
          <dt>Reps</dt>
          <dd>{totals.reps}</dd>
        </div>
      )}
    </dl>
  )
}

export function DashboardPage() {
  const { user } = useAuth()
  const unit = user?.weightUnit ?? WeightUnit.Kilograms
  const activeWorkout = useActiveWorkout()
  const [state, setState] = useState<State>({ status: 'loading' })
  const [reloadKey, setReloadKey] = useState(0)
  const [endedDeloads, setEndedDeloads] = useState(0)
  const [changes, setChanges] = useState(0)
  const loadedDate = useRef<string | null>(null)
  const planHidden = activeWorkout.status === 'active'
  useWorkoutsChanged(() => setChanges((count) => count + 1))

  useEffect(() => {
    if (planHidden) {
      return
    }
    const controller = new AbortController()
    const now = new Date()
    const date = now.toDateString()
    loadPlan(controller.signal, now)
      .then((plan) => {
        if (!controller.signal.aborted) {
          loadedDate.current = date
          setState({ status: 'ready', plan, date, dayName: DAY_NAMES[dayNumber(now) - 1] })
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) {
          setState((current) =>
            current.status === 'ready' && current.date === new Date().toDateString() ? current : { status: 'error' },
          )
        }
      })
    return () => controller.abort()
  }, [reloadKey, changes, planHidden])

  useEffect(() => {
    const refresh = () => {
      if (document.visibilityState === 'visible' && loadedDate.current !== new Date().toDateString()) {
        setChanges((count) => count + 1)
      }
    }
    document.addEventListener('visibilitychange', refresh)
    window.addEventListener('focus', refresh)
    return () => {
      document.removeEventListener('visibilitychange', refresh)
      window.removeEventListener('focus', refresh)
    }
  }, [])

  if (planHidden && state.status === 'ready') {
    setState({ status: 'loading' })
  }

  const loadedOn = state.status === 'ready' ? state.date : null
  useEffect(() => {
    const now = new Date()
    const midnight = new Date(now.getFullYear(), now.getMonth(), now.getDate() + 1, 0, 0, 1)
    const timer = window.setTimeout(() => setChanges((count) => count + 1), midnight.getTime() - now.getTime())
    return () => window.clearTimeout(timer)
  }, [loadedOn])

  const dayName = state.status === 'ready' ? state.dayName : ''
  const retry = () => {
    setState({ status: 'loading' })
    setReloadKey((key) => key + 1)
  }

  const loading = activeWorkout.status === 'loading' || (activeWorkout.status === 'none' && state.status === 'loading')
  const showPlan = activeWorkout.status === 'none'

  return (
    <main className="page dashboard">
      {loading ? <Spinner label="Loading your day…" /> : null}
      {activeWorkout.status === 'active' ? (
        <WorkoutInProgress
          key={`${activeWorkout.sessionId}-${endedDeloads}`}
          refreshKey={changes}
          workout={activeWorkout.workout}
          startedAt={activeWorkout.startedAt}
          sessionId={activeWorkout.sessionId}
          saved={activeWorkout.exercises}
        />
      ) : null}
      {showPlan && state.status === 'error' ? (
        <section className="dashboard__hero" role="alert">
          <h1>Could not load your day</h1>
          <p>Check your connection and try again.</p>
          <Button variant="secondary" onClick={retry}>
            Try again
          </Button>
        </section>
      ) : null}
      {showPlan && state.status === 'ready' ? (
        <motion.section
          className="dashboard__hero"
          aria-labelledby="dashboard-title"
          initial={{ opacity: 0, y: 12 }}
          animate={{ opacity: 1, y: 0 }}
          transition={spring}
        >
          {state.plan.kind === 'empty' ? (
            <>
              <p className="dashboard__eyebrow">Welcome, {user?.firstName}</p>
              <h1 id="dashboard-title">Let’s set up your first week</h1>
              <ol className="dashboard__steps">
                {setupSteps.map((step, index) => (
                  <li key={step.title}>
                    <span className="dashboard__step-number" aria-hidden="true">
                      {index + 1}
                    </span>
                    <div>
                      <strong>{step.title}</strong>
                      <span>{step.description}</span>
                    </div>
                  </li>
                ))}
              </ol>
              <ButtonLink to="/workouts" size="lg" fullWidth>
                Create your first workout
              </ButtonLink>
            </>
          ) : null}
          {state.plan.kind === 'today' ? (
            <>
              <p className="dashboard__eyebrow">{dayName}</p>
              <h1 id="dashboard-title">{state.plan.workout.name}</h1>
              <ul className="dashboard__exercises" aria-label="Exercises in today’s workout">
                {[...state.plan.workout.exercises]
                  .sort((a, b) => a.order - b.order)
                  .map((entry) => (
                    <li key={entry.exercise.id}>
                      <span>{entry.exercise.name}</span>
                      <small>
                        {entry.targetSets} {entry.targetSets === 1 ? 'set' : 'sets'}
                      </small>
                    </li>
                  ))}
              </ul>
              <ButtonLink to={WORKOUT_PATH} size="lg" fullWidth>
                <Play size={18} fill="currentColor" aria-hidden="true" />
                Start workout
              </ButtonLink>
              {state.plan.lastSessionAt ? (
                <p className="dashboard__hint">Last session: {formatSessionDate(state.plan.lastSessionAt)}</p>
              ) : null}
            </>
          ) : null}
          {state.plan.kind === 'done' ? (
            <>
              <p className="dashboard__eyebrow">{dayName}</p>
              <h1 id="dashboard-title">Done today</h1>
              <p className="dashboard__hint dashboard__hint--left">{state.plan.workout.name}</p>
              <DoneTotals last={state.plan.last} unit={unit} />
              {state.plan.next ? (
                <div className="dashboard__next">
                  <span>Next up</span>
                  <strong>
                    {state.plan.next.dayName === dayName ? `Next ${dayName}` : state.plan.next.dayName} ·{' '}
                    {state.plan.next.workout.name}
                  </strong>
                </div>
              ) : null}
              <ButtonLink
                to={WORKOUT_PATH}
                state={{ workoutId: state.plan.workout.id }}
                variant="secondary"
                size="lg"
                fullWidth
              >
                Train again
              </ButtonLink>
            </>
          ) : null}
          {state.plan.kind === 'unplanned' ? (
            <>
              <p className="dashboard__eyebrow">{state.plan.hasTrained ? dayName : `Welcome, ${user?.firstName}`}</p>
              <h1 id="dashboard-title">{state.plan.hasTrained ? 'Start a workout' : 'Your first week'}</h1>
              <ol className="dashboard__steps">
                {setupSteps.map((step, index) => (
                  <li key={step.title}>
                    <span
                      className={
                        isStepDone(index, state.plan)
                          ? 'dashboard__step-number dashboard__step-number--done'
                          : 'dashboard__step-number'
                      }
                      aria-hidden="true"
                    >
                      {isStepDone(index, state.plan) ? <Check size={16} /> : index + 1}
                    </span>
                    <div>
                      <strong>{step.title}</strong>
                      <span>
                        {isStepDone(index, state.plan)
                          ? 'Done'
                          : index === 2
                            ? 'Start any workout below'
                            : step.description}
                      </span>
                    </div>
                  </li>
                ))}
              </ol>
              <ul className="dashboard__starts" aria-label="Your newest workouts">
                {state.plan.workouts.map((workout) => (
                  <li key={workout.id}>
                    <div>
                      <strong>{workout.name}</strong>
                      <small>
                        {workout.exerciseCount === 0
                          ? 'No exercises yet'
                          : `${workout.exerciseCount} ${workout.exerciseCount === 1 ? 'exercise' : 'exercises'}`}
                      </small>
                    </div>
                    {workout.exerciseCount === 0 ? (
                      <ButtonLink to="/workouts" variant="secondary" size="sm">
                        Add exercises
                      </ButtonLink>
                    ) : (
                      <ButtonLink
                        to={WORKOUT_PATH}
                        state={{ workoutId: workout.id }}
                        size="sm"
                        aria-label={`Start ${workout.name}`}
                      >
                        Start
                      </ButtonLink>
                    )}
                  </li>
                ))}
              </ul>
              <ButtonLink to="/split" variant="secondary" fullWidth>
                Plan your week
              </ButtonLink>
            </>
          ) : null}
          {state.plan.kind === 'rest' ? (
            <>
              <p className="dashboard__eyebrow">{dayName}</p>
              <h1 id="dashboard-title">Rest day</h1>
              {state.plan.next ? (
                <div className="dashboard__next">
                  <span>Next up</span>
                  <strong>
                    {state.plan.next.dayName} · {state.plan.next.workout.name}
                  </strong>
                </div>
              ) : (
                <p className="dashboard__hint">Nothing is scheduled yet. Assign your workouts to days in the split.</p>
              )}
              <ButtonLink to={WORKOUT_PATH} variant="secondary" size="lg" fullWidth>
                Start a workout anyway
              </ButtonLink>
              {!state.plan.next ? (
                <ButtonLink to="/split" variant="ghost" fullWidth>
                  Plan your week
                </ButtonLink>
              ) : null}
            </>
          ) : null}
        </motion.section>
      ) : null}

      {loading ? null : <DeloadList key={changes} onEnded={() => setEndedDeloads((count) => count + 1)} />}

      {showPlan && state.status !== 'loading' ? <PendingRatingPrompt /> : null}

      <section aria-labelledby="jump-title">
        <h2 id="jump-title" className="dashboard__jump-title">
          Jump to
        </h2>
        <ul className="dashboard__jump">
          {jumpLinks.map((link) => {
            const Icon = link.icon
            return (
              <li key={link.to}>
                <Link to={link.to}>
                  <Icon size={20} aria-hidden="true" />
                  <span>{link.title}</span>
                  <ChevronRight size={18} aria-hidden="true" />
                </Link>
              </li>
            )
          })}
        </ul>
      </section>
    </main>
  )
}
