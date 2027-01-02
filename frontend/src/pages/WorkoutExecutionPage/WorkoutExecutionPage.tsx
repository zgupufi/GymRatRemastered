import { forgetOtherDrafts } from '../../components/Execution/draftStore'
import { useEffect, useRef, useState } from 'react'
import { Check, Play, Target } from 'lucide-react'
import { Link, useLocation, useNavigate } from 'react-router-dom'
import { WeightUnit } from '../../api/auth'
import {
  getActiveSession,
  getLastSession,
  getTargets,
  startSession,
  type ActiveSession,
  type ExerciseTarget,
  type LastSession,
} from '../../api/sessions'
import { getSplit } from '../../api/split'
import { getWorkout, getWorkoutSummaries, type Workout, type WorkoutSummary } from '../../api/workouts'
import { useAuth } from '../../auth/AuthContext'
import { RunningWorkout } from '../../components/Execution/RunningWorkout'
import { waitForPendingSaves, waitForReadinessSave } from '../../components/Execution/saveQueue'
import { LostSets } from '../../components/Execution/LostSets'
import { flushSets } from '../../components/Execution/setSync'
import { useSetSyncIdentity } from '../../components/Execution/useSetSyncIdentity'
import { WorkoutPickerModal } from '../../components/Execution/WorkoutPickerModal'
import { PendingRatingPrompt } from '../../components/SessionRating/PendingRatingPrompt'
import { BackButton } from '../../components/ui/BackButton'
import { Button } from '../../components/ui/Button'
import { ButtonLink } from '../../components/ui/ButtonLink'
import { Spinner } from '../../components/ui/Spinner'
import { useToast } from '../../components/ui/ToastContext'
import { compareText, formatSet, volumeCompareText, type WorkoutResult } from '../../components/Execution/finishSummary'
import { formatClock } from '../../lib/clock'
import { fromKilograms, unitLabel } from '../../lib/weight'
import { WORKOUT_PATH, workoutPath } from '../../lib/workoutPath'
import './WorkoutExecutionPage.css'

const MAX_WORKOUTS = 100
const DEFAULT_REST_SECONDS = 90

type Phase =
  | { name: 'loading' }
  | { name: 'error' }
  | { name: 'idle'; workout: WorkoutSummary | null }
  | { name: 'finished'; sessionId: string; seconds: number; workoutName: string; result: WorkoutResult }
  | {
      name: 'running'
      workout: Workout
      sessionId: string
      last: LastSession
      targets: ExerciseTarget[]
      targetsFailed: boolean
      resume?: ActiveSession
    }

async function loadTargets(workoutId: string, signal?: AbortSignal) {
  try {
    return { list: await getTargets(workoutId, signal), failed: false }
  } catch {
    return { list: [] as ExerciseTarget[], failed: true }
  }
}

function todayNumber(): number {
  const jsDay = new Date().getDay()
  return jsDay === 0 ? 7 : jsDay
}

export function WorkoutExecutionPage() {
  const { user } = useAuth()
  useSetSyncIdentity()
  const { showToast } = useToast()
  const unit = user?.weightUnit ?? WeightUnit.Kilograms
  const restSeconds = user?.defaultRestTimeSeconds ?? DEFAULT_REST_SECONDS

  const [phase, setPhase] = useState<Phase>({ name: 'loading' })
  const [workouts, setWorkouts] = useState<WorkoutSummary[]>([])
  const [pickerOpen, setPickerOpen] = useState(false)
  const [starting, setStarting] = useState(false)
  const [reloadKey, setReloadKey] = useState(0)
  const { pathname, state: locationState } = useLocation()
  const requestedWorkoutId = useRef<string | null>(
    typeof (locationState as { workoutId?: unknown } | null)?.workoutId === 'string'
      ? (locationState as { workoutId: string }).workoutId
      : null,
  )
  const navigate = useNavigate()
  const settled = phase.name !== 'loading' && phase.name !== 'error'
  const expectedPath = phase.name === 'running' ? workoutPath(phase.sessionId) : WORKOUT_PATH

  useEffect(() => {
    if (settled && pathname !== expectedPath) {
      void navigate(expectedPath, { replace: true })
    }
  }, [settled, pathname, expectedPath, navigate])

  useEffect(() => {
    const controller = new AbortController()
    const resumeActive = async (): Promise<Phase | null> => {
      void flushSets()
      await Promise.all([waitForPendingSaves(), waitForReadinessSave()])
      const active = await getActiveSession(controller.signal)
      forgetOtherDrafts(active.sessionId)
      if (!active.sessionId || !active.workoutId) {
        return null
      }
      const [workout, last, targets] = await Promise.all([
        getWorkout(active.workoutId, controller.signal),
        getLastSession(active.workoutId, controller.signal),
        loadTargets(active.workoutId, controller.signal),
      ])
      return workout.exercises.length > 0
        ? {
            name: 'running',
            workout,
            sessionId: active.sessionId,
            last,
            targets: targets.list,
            targetsFailed: targets.failed,
            resume: active,
          }
        : null
    }
    Promise.all([
      getSplit(controller.signal),
      getWorkoutSummaries(
        { sortBy: 'Name', direction: 'Ascending', page: 1, pageSize: MAX_WORKOUTS },
        controller.signal,
      ),
      resumeActive(),
    ])
      .then(([days, summaries, resumed]) => {
        if (controller.signal.aborted) {
          return
        }
        setWorkouts(summaries.items)
        if (resumed) {
          setPhase(resumed)
          return
        }
        const requested = summaries.items.find((item) => item.id === requestedWorkoutId.current)
        const today = days.find((day) => day.day === todayNumber())
        setPhase({ name: 'idle', workout: requested ?? today?.workout ?? null })
      })
      .catch(() => {
        if (!controller.signal.aborted) {
          setPhase({ name: 'error' })
        }
      })
    return () => controller.abort()
  }, [reloadKey])

  const begin = async (summary: WorkoutSummary) => {
    setStarting(true)
    try {
      const workout = await getWorkout(summary.id)
      if (workout.exercises.length === 0) {
        showToast('error', 'Add exercises to this workout first.')
        return
      }
      const session = await startSession(summary.id)
      const [active, last, targets] = await Promise.all([
        getActiveSession(),
        getLastSession(summary.id),
        loadTargets(summary.id),
      ])
      setPhase({
        name: 'running',
        workout,
        sessionId: session.id,
        last,
        targets: targets.list,
        targetsFailed: targets.failed,
        resume: active.sessionId === session.id ? active : undefined,
      })
    } catch {
      showToast('error', 'Could not start the workout. Try again.')
    } finally {
      setStarting(false)
    }
  }

  if (phase.name === 'loading') {
    return (
      <main className="page execution" aria-busy="true">
        <Spinner label="Loading your workout…" />
      </main>
    )
  }

  if (phase.name === 'error') {
    return (
      <main className="page execution">
        <BackButton />
        <div className="execution__card" role="alert">
          <h1>Could not load your workout</h1>
          <p className="execution__muted">Check your connection and try again.</p>
          <Button onClick={() => setReloadKey((key) => key + 1)}>Try again</Button>
        </div>
      </main>
    )
  }

  if (phase.name === 'running') {
    return (
      <RunningWorkout
        workout={phase.workout}
        sessionId={phase.sessionId}
        last={phase.last}
        targets={phase.targets}
        targetsFailed={phase.targetsFailed}
        unit={unit}
        restSeconds={restSeconds}
        resume={phase.resume}
        onFinished={(seconds, result) =>
          setPhase({ name: 'finished', sessionId: phase.sessionId, seconds, workoutName: phase.workout.name, result })
        }
      />
    )
  }

  if (phase.name === 'finished') {
    return (
      <main className="page execution">
        <div className="execution__card execution__card--summary">
          <span className="execution__badge" aria-hidden="true">
            <Check size={32} />
          </span>
          <h1>Workout finished</h1>
          <p className="execution__muted">{phase.workoutName}</p>
          <dl className="execution__stats">
            <div>
              <dt>Time</dt>
              <dd>{formatClock(phase.seconds)}</dd>
            </div>
            <div>
              <dt>Sets</dt>
              <dd>{phase.result.sets}</dd>
            </div>
            {phase.result.volumeKg === 0 ? (
              <div>
                <dt>Reps</dt>
                <dd>{phase.result.totalReps}</dd>
              </div>
            ) : (
              <div>
                <dt>Volume</dt>
                <dd>
                  {fromKilograms(phase.result.volumeKg, unit).toLocaleString('en-US')} {unitLabel(unit).toLowerCase()}
                </dd>
              </div>
            )}
          </dl>
          {volumeCompareText(phase.result, unit) ? (
            <p className="execution__muted">{volumeCompareText(phase.result, unit)}</p>
          ) : null}
          {phase.result.exercises.length > 0 ? (
            <ul className="execution__results" aria-label="Best set per exercise">
              {phase.result.exercises.map((item) => (
                <li key={item.id}>
                  <span>
                    <Link to={`/progress?exercise=${item.id}`}>{item.name}</Link>
                  </span>
                  <span>{item.best ? formatSet(item.best, unit, item.bodyweight) : null}</span>
                  {compareText(item, unit) ? <small>{compareText(item, unit)}</small> : null}
                </li>
              ))}
            </ul>
          ) : null}
          <ButtonLink to="/" size="lg" fullWidth>
            Done
          </ButtonLink>
          <ButtonLink to="/progress" variant="secondary" fullWidth>
            View progress
          </ButtonLink>
          <PendingRatingPrompt finishedSessionId={phase.sessionId} />
        </div>
      </main>
    )
  }

  const selected = phase.workout
  return (
    <main className="page execution">
      <BackButton />
      <LostSets unit={unit} />
      <div className="execution__card">
        {selected ? (
          <>
            <p className="execution__eyebrow">Today</p>
            <h1>{selected.name}</h1>
            {selected.exerciseCount === 0 ? (
              <>
                <p className="execution__muted">This workout has no exercises yet.</p>
                <ButtonLink to="/workouts" size="lg" fullWidth>
                  Add exercises first
                </ButtonLink>
              </>
            ) : (
              <Button size="lg" fullWidth loading={starting} onClick={() => begin(selected)}>
                {starting ? null : <Play size={18} aria-hidden="true" />}
                {starting ? 'Loading' : 'Start workout'}
              </Button>
            )}
            <Button variant="secondary" fullWidth onClick={() => setPickerOpen(true)}>
              Switch workout
            </Button>
          </>
        ) : (
          <>
            <span className="execution__badge execution__badge--neutral" aria-hidden="true">
              <Target size={32} />
            </span>
            <h1>Rest day</h1>
            <p className="execution__muted">Nothing is scheduled for today in your split.</p>
            <Button size="lg" fullWidth onClick={() => setPickerOpen(true)}>
              Start a workout
            </Button>
            <ButtonLink to="/split" variant="secondary" fullWidth>
              View split
            </ButtonLink>
          </>
        )}
      </div>
      <WorkoutPickerModal
        open={pickerOpen}
        workouts={workouts}
        selectedId={selected?.id ?? null}
        onClose={() => setPickerOpen(false)}
        onSelect={(workout) => {
          setPickerOpen(false)
          setPhase({ name: 'idle', workout })
        }}
      />
    </main>
  )
}
