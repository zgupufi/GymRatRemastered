import { useEffect, useRef, useState } from 'react'
import { ArrowRight, Check, ChevronDown, Volume2, VolumeX } from 'lucide-react'
import { Link, useNavigate } from 'react-router-dom'
import type { WeightUnit } from '../../api/auth'
import { ApiError } from '../../api/client'
import {
  finishSession,
  getTargets,
  saveExerciseSets,
  type ActiveSession,
  type ExerciseTarget,
  type LastSession,
} from '../../api/sessions'
import { acceptDeload, declineDeload, endDeload } from '../../api/deloads'
import type { Workout } from '../../api/workouts'
import { useRestTimer } from '../../hooks/useRestTimer'
import { useStopwatch } from '../../hooks/useStopwatch'
import { formatClock } from '../../lib/clock'
import { setCompletedHaptic, workoutFinishedHaptic } from '../../lib/haptics'
import { displayWeight, unitLabel } from '../../lib/weight'
import { Button } from '../ui/Button'
import { Modal } from '../ui/Modal'
import { useToast } from '../ui/ToastContext'
import { EndDeloadModal } from '../Deload/EndDeloadModal'
import { ReadinessPrompt } from './ReadinessPrompt'
import { RestTimerPill } from './RestTimerPill'
import { forgetPosition, recallPosition, rememberPosition } from './resumePosition'
import { enqueueSave, waitForPendingSaves, waitForReadinessSave } from './saveQueue'
import {
  addDraft,
  answerAdvice,
  applyTarget,
  changesPrescription,
  draftsFromSaved,
  emptyDrafts,
  removeLastDraft,
  restoreSets,
  suggestedSets,
  summarize,
  toEntries,
  type SetDraft,
  type WorkoutResult,
} from './sets'
import type { SetValues } from './setEntry'
import { SetsCard } from './SetsCard'
import { TargetBanner } from './TargetBanner'
import { useReadiness } from './useReadiness'

const SESSION_OVER_CODES = [
  'BLException_SessionsService_SessionAlreadyFinished',
  'BLException_SessionsService_SessionNotFound',
]

function isSessionOver(error: unknown): boolean {
  return error instanceof ApiError && SESSION_OVER_CODES.includes(error.code ?? '')
}

interface RunningWorkoutProps {
  workout: Workout
  sessionId: string
  last: LastSession
  targets: ExerciseTarget[]
  unit: WeightUnit
  restSeconds: number
  resume?: ActiveSession
  onFinished: (seconds: number, result: WorkoutResult) => void
}

function initialDrafts(
  workout: Workout,
  targets: ExerciseTarget[],
  unit: WeightUnit,
  resume: ActiveSession | undefined,
): Record<string, SetDraft[]> {
  const drafts: Record<string, SetDraft[]> = {}
  for (const [position, entry] of workout.exercises.entries()) {
    const saved = resume?.exercises.find((item) => item.exerciseId === entry.exercise.id)?.sets
    const count = suggestedSets(
      entry.targetSets,
      targets.find((item) => item.order === position + 1),
    )
    drafts[entry.exercise.id] = saved ? draftsFromSaved(count, saved, unit) : emptyDrafts(count)
  }
  return drafts
}

function initialIndex(workout: Workout, drafts: Record<string, SetDraft[]>): number {
  const open = workout.exercises.findIndex((entry) => !drafts[entry.exercise.id].every((draft) => draft.done))
  return open === -1 ? workout.exercises.length - 1 : open
}

function resumeIndex(workout: Workout, drafts: Record<string, SetDraft[]>, sessionId: string): number {
  const remembered = recallPosition(sessionId)
  const index = workout.exercises.findIndex((entry) => entry.exercise.id === remembered)
  return index === -1 ? initialIndex(workout, drafts) : index
}

export function RunningWorkout({
  workout,
  sessionId,
  last,
  targets: initialTargets,
  unit,
  restSeconds,
  resume,
  onFinished,
}: RunningWorkoutProps) {
  const { showToast } = useToast()
  const [targets, setTargets] = useState(initialTargets)
  const [drafts, setDrafts] = useState(() => initialDrafts(workout, targets, unit, resume))
  const [deloadBusy, setDeloadBusy] = useState(false)
  const [endingDeload, setEndingDeload] = useState<{ id: string; position: number } | null>(null)
  const [index, setIndex] = useState(() => (resume ? resumeIndex(workout, drafts, sessionId) : 0))
  const navigate = useNavigate()
  const [busy, setBusy] = useState(false)
  const [confirmingEnd, setConfirmingEnd] = useState(false)
  const unsaved = useRef(new Set<number>())
  const inFlight = useRef(new Map<number, number>())
  const latestDrafts = useRef(drafts)
  const finishing = useRef(false)
  const sessionOver = useRef(false)
  const mounted = useRef(true)
  const savedExercises = useRef(
    new Set(resume?.exercises.filter((item) => item.sets.length > 0).map((item) => item.exerciseId)),
  )
  const rest = useRestTimer()
  const targetsVersion = useRef(0)
  const refreshTargets = async () => {
    const version = ++targetsVersion.current
    try {
      await waitForPendingSaves()
      const fresh = await getTargets(workout.id)
      if (version === targetsVersion.current) {
        setTargets(fresh)
      }
    } catch {
      if (version === targetsVersion.current) {
        showToast('error', 'Readiness saved, but your targets could not be refreshed.')
      }
    }
  }
  const readiness = useReadiness(
    sessionId,
    resume?.readiness ?? null,
    resume?.exercises.some((item) => item.sets.length > 0) ?? false,
    () => void refreshTargets(),
  )
  const elapsed = useStopwatch(true, resume?.startedAt ? Date.parse(resume.startedAt) : undefined)

  const currentExerciseId = workout.exercises[index].exercise.id

  useEffect(() => {
    rememberPosition(sessionId, currentExerciseId)
  }, [sessionId, currentExerciseId])

  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false
    }
  }, [])

  useEffect(() => {
    latestDrafts.current = drafts
  }, [drafts])

  useEffect(() => {
    const warn = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [])

  const total = workout.exercises.length
  const exercise = workout.exercises[index].exercise
  const isLast = index === total - 1
  const allDone = drafts[exercise.id].every((draft) => draft.done)
  const advanceVariant = allDone ? 'primary' : 'secondary'
  const previous = last.exercises.find((item) => item.exerciseId === exercise.id)?.sets
  const startedCount = workout.exercises.filter((entry) => drafts[entry.exercise.id].some((draft) => draft.done)).length
  const lastTime = previous && previous.length > 0 ? [...previous].sort((a, b) => a.setNumber - b.setNumber) : null
  const bodyweight = exercise.equipment === 'Bodyweight'
  const detail = [exercise.mainMuscle, exercise.equipment].filter(Boolean).join(' · ')
  const target = targets.find((item) => item.order === index + 1)

  const sendSets = async (position: number, current: Record<string, SetDraft[]>) => {
    const exerciseId = workout.exercises[position].exercise.id
    const entries = toEntries(current[exerciseId], unit)
    if (entries.length > 0 || savedExercises.current.has(exerciseId)) {
      const served = targets.find((item) => item.order === position + 1)
      if (served && entries.length > 0) {
        await saveExerciseSets(sessionId, exerciseId, entries, {
          weightKg: served.weightKg,
          reps: served.reps,
          reason: served.reason,
          ...(served.adjustedRirMin == null ? {} : { rirMin: served.adjustedRirMin }),
        })
      } else {
        await saveExerciseSets(sessionId, exerciseId, entries)
      }
      if (entries.length > 0) {
        savedExercises.current.add(exerciseId)
      } else {
        savedExercises.current.delete(exerciseId)
      }
    }
    unsaved.current.delete(position)
  }

  const leaveEndedSession = () => {
    if (sessionOver.current) {
      return
    }
    sessionOver.current = true
    forgetPosition()
    rest.skip()
    showToast('error', 'This workout was already finished. Check your history.')
    if (mounted.current) {
      void navigate('/')
    }
  }

  const saveExercise = (position: number, current: Record<string, SetDraft[]>) =>
    enqueueSave(() => sendSets(position, current))

  const persistSets = (position: number, current: Record<string, SetDraft[]>) => {
    inFlight.current.set(position, (inFlight.current.get(position) ?? 0) + 1)
    saveExercise(position, current)
      .catch((error: unknown) => {
        if (isSessionOver(error)) {
          leaveEndedSession()
          return
        }
        unsaved.current.add(position)
        showToast('error', 'Could not save your sets. They will be sent again.')
      })
      .finally(() => {
        const left = (inFlight.current.get(position) ?? 1) - 1
        if (left > 0) {
          inFlight.current.set(position, left)
        } else {
          inFlight.current.delete(position)
        }
      })
  }

  const sendUnsaved = async (except: number, current: Record<string, SetDraft[]>) => {
    for (const position of [...unsaved.current].filter((item) => item !== except)) {
      await sendSets(position, current)
    }
  }

  const resendUnsaved = (except: number) => enqueueSave(() => sendUnsaved(except, latestDrafts.current))

  const changeDeload = async (position: number, change: () => Promise<unknown>, failure: string) => {
    setBusy(true)
    setDeloadBusy(true)
    const entry = workout.exercises[position]
    const targetIn = (list: ExerciseTarget[]) => list.find((item) => item.order === position + 1)
    const previous = targetIn(targets)
    let changed = false
    try {
      let fresh: ExerciseTarget[] = []
      await enqueueSave(async () => {
        await sendSets(position, latestDrafts.current)
        await change()
        changed = true
        await waitForReadinessSave()
        targetsVersion.current += 1
        fresh = await getTargets(workout.id)
      })
      setTargets(fresh)
      const next = targetIn(fresh)
      if (changesPrescription(previous, next)) {
        const count = suggestedSets(entry.targetSets, next)
        setDrafts((current) =>
          current[entry.exercise.id].some((draft) => draft.done)
            ? current
            : { ...current, [entry.exercise.id]: emptyDrafts(count) },
        )
      }
    } catch {
      showToast('error', changed ? 'Saved, but your targets could not be refreshed. Reopen the workout.' : failure)
      if (!changed) {
        getTargets(workout.id)
          .then(setTargets)
          .catch(() => undefined)
      }
    } finally {
      setBusy(false)
      setDeloadBusy(false)
      setEndingDeload(null)
    }
  }

  const move = (target: number) => {
    resendUnsaved(index).catch(() => undefined)
    persistSets(index, drafts)
    setIndex(target)
  }

  const finish = async () => {
    finishing.current = true
    setBusy(true)
    try {
      await enqueueSave(async () => {
        await sendUnsaved(index, drafts)
        await sendSets(index, drafts)
        await waitForReadinessSave()
        await finishSession(sessionId)
      })
      forgetPosition()
      workoutFinishedHaptic()
      rest.skip()
      onFinished(
        elapsed,
        summarize(
          workout.exercises.map((entry) => entry.exercise),
          drafts,
          unit,
        ),
      )
    } catch (error) {
      if (isSessionOver(error)) {
        leaveEndedSession()
        return
      }
      finishing.current = false
      showToast('error', 'Could not finish the workout. Try again.')
      setBusy(false)
    }
  }

  const minimize = async () => {
    const others = [...unsaved.current, ...inFlight.current.keys()].filter((position) => position !== index)
    if (others.length === 0) {
      persistSets(index, drafts)
      void navigate('/')
      return
    }
    setBusy(true)
    try {
      await enqueueSave(async () => {
        await sendUnsaved(index, drafts)
        await sendSets(index, drafts)
      })
    } catch (error) {
      if (isSessionOver(error)) {
        leaveEndedSession()
        return
      }
      unsaved.current.add(index)
      showToast('error', 'Could not save your sets. Try again.')
      setBusy(false)
      return
    }
    void navigate('/')
  }

  const updateDrafts = (change: (current: SetDraft[]) => SetDraft[]) => {
    setDrafts((current) => ({ ...current, [exercise.id]: change(current[exercise.id]) }))
  }

  const patchSet = (row: number, patch: Partial<SetDraft>) => {
    setDrafts((current) => ({
      ...current,
      [exercise.id]: current[exercise.id].map((draft, position) => (position === row ? { ...draft, ...patch } : draft)),
    }))
  }

  const changeSet = (row: number, patch: Partial<SetDraft>) => {
    if (finishing.current) {
      return
    }
    patchSet(row, patch.effort === undefined ? patch : { ...patch, adviceAnswered: false })
    const current = drafts[exercise.id]
    if (patch.effort !== undefined && current[row].done) {
      persistSets(index, {
        ...drafts,
        [exercise.id]: current.map((draft, position) => (position === row ? { ...draft, ...patch } : draft)),
      })
    }
  }

  const toggleSet = (row: number, values?: SetValues) => {
    if (finishing.current) {
      return false
    }
    const current = drafts[exercise.id]
    const completing = !current[row].done
    patchSet(row, { ...values, done: completing, adviceAnswered: false })
    if (!completing) {
      persistSets(index, {
        ...drafts,
        [exercise.id]: current.map((draft, position) => (position === row ? { ...draft, done: false } : draft)),
      })
      return true
    }
    readiness.dismiss()
    setCompletedHaptic()
    rest.start(restSeconds, exercise.name)
    const updated = current.map((draft, position) => (position === row ? { ...draft, ...values, done: true } : draft))
    persistSets(index, { ...drafts, [exercise.id]: updated })
    if (updated.every((draft) => draft.done) && !isLast) {
      resendUnsaved(index).catch(() => undefined)
      setIndex(index + 1)
    }
    return true
  }

  return (
    <main className="page execution execution--running">
      <div
        className="execution__progress"
        role="progressbar"
        aria-label="Workout progress"
        aria-valuemin={0}
        aria-valuemax={total}
        aria-valuenow={index + 1}
      >
        <i style={{ width: `${((index + 1) / total) * 100}%` }} />
      </div>
      <header className="execution__top">
        <button
          type="button"
          className="execution__back"
          aria-label="Minimize workout"
          disabled={busy}
          onClick={minimize}
        >
          <ChevronDown size={20} aria-hidden="true" />
        </button>
        <div className="execution__top-actions">
          <button
            type="button"
            className="execution__sound"
            aria-label="Rest sound"
            aria-pressed={rest.soundEnabled}
            onClick={rest.toggleSound}
          >
            {rest.soundEnabled ? <Volume2 size={18} aria-hidden="true" /> : <VolumeX size={18} aria-hidden="true" />}
          </button>
          <span className="execution__clock" aria-label="Elapsed time">
            {formatClock(elapsed)}
          </span>
        </div>
      </header>
      {readiness.hidden ? null : (
        <ReadinessPrompt value={readiness.value} onSelect={readiness.select} onSkip={readiness.dismiss} />
      )}
      <p className="execution__eyebrow">
        Exercise {index + 1} of {total}
      </p>
      <h2 className="execution__exercise">
        <Link to={`/exercises/${exercise.id}`}>{exercise.name}</Link>
      </h2>
      {detail ? <p className="execution__detail">{detail}</p> : null}
      {lastTime && target?.lastWeightKg == null ? (
        <p className="execution__last">
          Last time ({unitLabel(unit)}):{' '}
          {lastTime.map((set) => `${displayWeight(set.weightKg, unit)} × ${set.reps}`).join(' · ')}
        </p>
      ) : null}
      {target ? (
        <TargetBanner
          target={target}
          effort={workout.exercises[index]}
          unit={unit}
          bodyweight={bodyweight}
          setCount={drafts[exercise.id].length}
          onUse={() => updateDrafts((current) => applyTarget(current, target, unit))}
          onRestoreSets={(count) => updateDrafts((current) => restoreSets(current, count))}
          deloadBusy={deloadBusy || busy}
          onAcceptDeload={() =>
            void changeDeload(
              index,
              () => acceptDeload(workout.id, exercise.id),
              'Could not start the deload. Try again.',
            )
          }
          onDeclineDeload={() =>
            void changeDeload(
              index,
              () => declineDeload(workout.id, exercise.id),
              'Could not save your answer. Try again.',
            )
          }
          onEndDeload={() => {
            if (target.deload) {
              setEndingDeload({ id: target.deload.id, position: index })
            }
          }}
        />
      ) : null}
      <SetsCard
        drafts={drafts[exercise.id]}
        previous={previous}
        target={target}
        weightStepKg={target?.weightStepKg ?? workout.exercises[index].weightStepKg}
        unit={unit}
        bodyweight={bodyweight}
        onChange={changeSet}
        onToggle={toggleSet}
        onAdd={() => updateDrafts(addDraft)}
        onRemove={() => updateDrafts(removeLastDraft)}
        onAnswerAdvice={(source, weight) => updateDrafts((current) => answerAdvice(current, source, weight))}
      />
      <div className="execution__dock">
        <RestTimerPill
          remaining={rest.remaining}
          finished={rest.finished}
          onExtend={rest.extend}
          onReduce={rest.reduce}
          onSkip={rest.skip}
        />
        <div className="execution__controls">
          <Button variant="danger" disabled={busy} onClick={() => setConfirmingEnd(true)}>
            End
          </Button>
          {index > 0 ? (
            <Button variant="secondary" disabled={busy} onClick={() => move(index - 1)}>
              Previous
            </Button>
          ) : null}
          {isLast ? (
            <Button variant={advanceVariant} className="execution__next" loading={busy} onClick={finish}>
              Finish
              <Check size={18} aria-hidden="true" />
            </Button>
          ) : (
            <Button
              variant={advanceVariant}
              className="execution__next"
              disabled={busy}
              onClick={() => move(index + 1)}
            >
              Next
              <ArrowRight size={18} aria-hidden="true" />
            </Button>
          )}
        </div>
      </div>
      <EndDeloadModal
        exerciseName={endingDeload ? workout.exercises[endingDeload.position].exercise.name : null}
        busy={deloadBusy}
        onClose={() => setEndingDeload(null)}
        onConfirm={() => {
          if (endingDeload) {
            const { id, position } = endingDeload
            void changeDeload(position, () => endDeload(id), 'Could not end the deload. Try again.')
          }
        }}
      />
      <Modal open={confirmingEnd} title="End this workout?" onClose={() => setConfirmingEnd(false)}>
        <p className="execution__muted">
          {startedCount} of {total} {total === 1 ? 'exercise' : 'exercises'} started. Sets you logged will be saved.
        </p>
        <div className="execution__confirm">
          <Button size="lg" fullWidth onClick={() => setConfirmingEnd(false)}>
            Keep going
          </Button>
          <Button
            variant="danger"
            size="lg"
            fullWidth
            loading={busy}
            onClick={() => {
              setConfirmingEnd(false)
              void finish()
            }}
          >
            End workout
          </Button>
        </div>
      </Modal>
    </main>
  )
}
