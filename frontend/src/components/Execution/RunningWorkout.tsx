import { useEffect, useRef, useState, useSyncExternalStore } from 'react'
import { ArrowRight, Check, ChevronDown, Volume2, VolumeX } from 'lucide-react'
import { Link, useNavigate } from 'react-router-dom'
import type { WeightUnit } from '../../api/auth'
import type { ApiError } from '../../api/client'
import {
  finishSession,
  getActiveSession,
  getTargets,
  type ActiveSession,
  type SessionSetEntry,
  type ExerciseTarget,
  type LastSession,
} from '../../api/sessions'
import { acceptDeload, declineDeload, endDeload } from '../../api/deloads'
import type { Workout } from '../../api/workouts'
import { useAuth } from '../../auth/AuthContext'
import { useRestTimer } from '../../hooks/useRestTimer'
import { useScreenWakeLock } from '../../lib/wakeLock'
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
import { forgetDrafts, restoreDrafts, saveDrafts } from './draftStore'
import { forgetPosition, recallPosition, rememberPosition } from './resumePosition'
import { enqueueSave, waitForPendingSaves, waitForReadinessSave } from './saveQueue'
import {
  addDraft,
  answerAdvice,
  applyTarget,
  changesPrescription,
  draftsFromSaved,
  emptyDrafts,
  isAssistedExercise,
  isUntouched,
  mergeServerSets,
  removeLastDraft,
  restoreSets,
  suggestedSets,
  toEntries,
  type SetDraft,
} from './sets'
import { summarize, type WorkoutResult } from './finishSummary'
import type { SetValues } from './setEntry'
import { ConflictDialog } from './ConflictDialog'
import { SaveStatus } from './SaveStatus'
import { SetsCard } from './SetsCard'
import {
  adoptTheirs,
  entriesForSession,
  entriesFromServer,
  keepMine,
  readEntry,
  rememberConfirmed,
  setsToSession,
  subscribeOutbox,
  waitingCount,
  writeSets,
  type OutboxEntry,
} from './setOutbox'
import { announceServerSets, flushSets, flushSetsInQueue, isSessionOver, onSessionOver } from './setSync'
import { TargetBanner } from './TargetBanner'
import { TargetsNotice } from './TargetsNotice'
import { withTimeLimit } from './timeLimit'
import { useReadiness } from './useReadiness'

interface RunningWorkoutProps {
  workout: Workout
  sessionId: string
  last: LastSession
  targets: ExerciseTarget[]
  unit: WeightUnit
  restSeconds: number
  resume?: ActiveSession
  targetsFailed?: boolean
  onFinished: (seconds: number, result: WorkoutResult) => void
}

function initialDrafts(
  workout: Workout,
  targets: ExerciseTarget[],
  unit: WeightUnit,
  resume: ActiveSession | undefined,
  stored: Record<string, SessionSetEntry[]>,
): Record<string, SetDraft[]> {
  const drafts: Record<string, SetDraft[]> = {}
  for (const entry of workout.exercises) {
    const waiting = stored[entry.exercise.id]
    const saved = waiting
      ? setsToSession(waiting)
      : resume?.exercises.find((item) => item.exerciseId === entry.exercise.id)?.sets
    const count = suggestedSets(
      entry.targetSets,
      targets.find((item) => item.exerciseId === entry.exercise.id),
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

const LOG_GUARD_MS = 400
const CHANGE_LIMIT_MS = 15_000

export function RunningWorkout({
  workout,
  sessionId,
  last,
  targets: initialTargets,
  unit,
  restSeconds,
  resume,
  targetsFailed: initialTargetsFailed = false,
  onFinished,
}: RunningWorkoutProps) {
  const { showToast } = useToast()
  const { user } = useAuth()
  const userId = user?.id ?? null
  const [targets, setTargets] = useState(initialTargets)
  const [drafts, setDrafts] = useState(() =>
    restoreDrafts(
      sessionId,
      unit,
      initialDrafts(
        workout,
        targets,
        unit,
        resume,
        Object.fromEntries(entriesForSession(sessionId, userId).map((entry) => [entry.exerciseId, entry.sets])),
      ),
    ),
  )
  const [deloadBusy, setDeloadBusy] = useState(false)
  const [endingDeload, setEndingDeload] = useState<{ id: string; position: number } | null>(null)
  const [index, setIndex] = useState(() => (resume ? resumeIndex(workout, drafts, sessionId) : 0))
  const navigate = useNavigate()
  const [busy, setBusy] = useState(false)
  const [confirmingEnd, setConfirmingEnd] = useState(false)
  const [confirmingFinish, setConfirmingFinish] = useState(false)
  const [refusedLeft, setRefusedLeft] = useState<OutboxEntry[] | null>(null)
  const [targetsFailed, setTargetsFailed] = useState(initialTargetsFailed)
  const [retryingTargets, setRetryingTargets] = useState(false)
  const finishLost = useRef(false)
  const [dismissedConflicts, setDismissedConflicts] = useState<string[]>([])
  const conflictIds = useSyncExternalStore(subscribeOutbox, () =>
    entriesForSession(sessionId, userId)
      .filter((entry) => entry.state === 'conflict')
      .map((entry) => entry.exerciseId)
      .join(','),
  )
  const workoutOver = useRef(false)
  const headingRef = useRef<HTMLHeadingElement>(null)
  const shownIndex = useRef(index)
  const retrying = useRef(false)
  const loggedVersion = useRef(0)
  const lastLog = useRef({ at: 0, edited: true })
  const refreshing = useRef(false)
  const finishing = useRef(false)
  const sessionOver = useRef(false)
  const mounted = useRef(true)
  const rest = useRestTimer(sessionId, userId)
  useScreenWakeLock()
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
    for (const item of resume?.exercises ?? []) {
      rememberConfirmed(sessionId, item.exerciseId, entriesFromServer(item.sets))
    }
  }, [sessionId, resume])

  useEffect(() => {
    const warn = (event: BeforeUnloadEvent) => {
      if (waitingCount(sessionId, userId) > 0) {
        event.preventDefault()
      }
    }
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [sessionId, userId])

  useEffect(() => {
    if (shownIndex.current === index) {
      return
    }
    shownIndex.current = index
    window.scrollTo({ top: 0 })
    headingRef.current?.focus({ preventScroll: true })
  }, [index])

  useEffect(() => {
    if (!workoutOver.current) {
      saveDrafts(sessionId, unit, drafts)
    }
  }, [sessionId, unit, drafts])

  const openConflict =
    conflictIds
      .split(',')
      .filter((id) => id !== '' && !dismissedConflicts.includes(id))
      .map((id) => readEntry(sessionId, id))
      .find((entry) => entry?.state === 'conflict') ?? null

  const total = workout.exercises.length
  const exercise = workout.exercises[index].exercise
  const isLast = index === total - 1
  const allDone = drafts[exercise.id].every((draft) => draft.done)
  const advanceVariant = allDone ? 'primary' : 'secondary'
  const previous = last.exercises.find((item) => item.exerciseId === exercise.id)?.sets
  const allSets = workout.exercises.reduce((sum, entry) => sum + drafts[entry.exercise.id].length, 0)
  const loggedSets = workout.exercises.reduce(
    (sum, entry) => sum + drafts[entry.exercise.id].filter((draft) => draft.done).length,
    0,
  )
  const startedCount = workout.exercises.filter((entry) => drafts[entry.exercise.id].some((draft) => draft.done)).length
  const lastTime = previous && previous.length > 0 ? [...previous].sort((a, b) => a.setNumber - b.setNumber) : null
  const bodyweight = exercise.equipment === 'Bodyweight'
  const detail = [exercise.mainMuscle, exercise.equipment].filter(Boolean).join(' · ')
  const target = targets.find((item) => item.exerciseId === exercise.id)

  const leaveEndedSession = () => {
    if (sessionOver.current) {
      return
    }
    sessionOver.current = true
    forgetPosition()
    workoutOver.current = true
    forgetDrafts(sessionId)
    rest.skip()
    const kept = entriesForSession(sessionId, userId).length
    showToast(
      'error',
      kept > 0
        ? 'This workout was ended on another device. Your sets are being added to it.'
        : 'This workout was already finished. Check your history.',
    )
    if (mounted.current) {
      void navigate('/')
    }
  }

  useEffect(() => onSessionOver((overId) => overId === sessionId && leaveEndedSession()))

  useEffect(() => {
    const refresh = async () => {
      if (refreshing.current || finishing.current || document.visibilityState !== 'visible') {
        return
      }
      refreshing.current = true
      const version = loggedVersion.current
      try {
        await flushSets()
        const active = await getActiveSession()
        if (!mounted.current || finishing.current || version !== loggedVersion.current) {
          return
        }
        if (active.sessionId !== sessionId) {
          leaveEndedSession()
          return
        }
        const waiting = new Set(entriesForSession(sessionId, userId).map((entry) => entry.exerciseId))
        setDrafts((current) => {
          const next = { ...current }
          for (const entry of workout.exercises) {
            const id = entry.exercise.id
            if (waiting.has(id)) {
              continue
            }
            const saved = active.exercises.find((item) => item.exerciseId === id)?.sets ?? []
            next[id] = mergeServerSets(current[id], saved, unit)
          }
          return workout.exercises.every((entry) => next[entry.exercise.id] === current[entry.exercise.id])
            ? current
            : next
        })
      } catch {
        return
      } finally {
        refreshing.current = false
      }
    }
    const onStorage = (event: StorageEvent) => {
      if (event.key === null || event.key.startsWith('gymrat_sets:')) {
        void refresh()
      }
    }
    const onAdopted = (event: Event) => {
      if ((event as CustomEvent<string>).detail === sessionId) {
        void refresh()
      }
    }
    document.addEventListener('visibilitychange', refresh)
    window.addEventListener('storage', onStorage)
    window.addEventListener('gymrat:server-sets', onAdopted)
    return () => {
      document.removeEventListener('visibilitychange', refresh)
      window.removeEventListener('storage', onStorage)
      window.removeEventListener('gymrat:server-sets', onAdopted)
    }
  })

  const storeSets = (position: number, current: Record<string, SetDraft[]>) => {
    loggedVersion.current += 1
    const entry = workout.exercises[position]
    const entries = toEntries(current[entry.exercise.id], unit)
    const served = targets.find((item) => item.exerciseId === entry.exercise.id)
    writeSets({
      owner: userId,
      sessionId,
      exerciseId: entry.exercise.id,
      workoutName: workout.name,
      exerciseName: entry.exercise.name,
      workoutId: workout.id,
      ...(resume?.startedAt ? { startedAt: resume.startedAt } : {}),
      sets: entries,
      target:
        served && entries.length > 0
          ? {
              weightKg: served.weightKg,
              reps: served.reps,
              reason: served.reason,
              ...(served.adjustedRirMin == null ? {} : { rirMin: served.adjustedRirMin }),
            }
          : null,
    })
    void flushSets()
  }

  const changeDeload = async (position: number, change: () => Promise<unknown>, failure: string) => {
    setBusy(true)
    setDeloadBusy(true)
    const entry = workout.exercises[position]
    const targetIn = (list: ExerciseTarget[]) => list.find((item) => item.exerciseId === entry.exercise.id)
    const previous = targetIn(targets)
    let changed = false
    try {
      await enqueueSave(async () => {
        await flushSetsInQueue()
        if (waitingCount(sessionId, userId) > 0) {
          throw new Error('Sets are still waiting to be sent')
        }
        await withTimeLimit(change(), CHANGE_LIMIT_MS)
        changed = true
        await waitForReadinessSave()
      })
      const version = ++targetsVersion.current
      const fresh = await getTargets(workout.id)
      if (version === targetsVersion.current) {
        setTargets(fresh)
        setTargetsFailed(false)
      }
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
    void flushSets()
    setIndex(target)
  }

  const summaryExercises = () =>
    workout.exercises.map((entry) => ({
      ...entry.exercise,
      isAssisted: isAssistedExercise(
        entry.exercise.id,
        targets.find((item) => item.exerciseId === entry.exercise.id)?.isAssisted,
      ),
    }))

  const complete = () => {
    forgetPosition()
    workoutOver.current = true
    forgetDrafts(sessionId)
    workoutFinishedHaptic()
    rest.skip()
    onFinished(elapsed, summarize(summaryExercises(), drafts, unit, { last, targets }))
  }

  const finish = async (skipRefused = false) => {
    finishing.current = true
    setBusy(true)
    const earlierAnswerLost = finishLost.current
    try {
      await flushSets()
      const left = entriesForSession(sessionId, userId)
      if (left.some((entry) => entry.state === 'waiting')) {
        finishing.current = false
        setBusy(false)
        showToast('error', 'Your sets are not sent yet. They are kept on this phone. Finish when they have been sent.')
        return
      }
      if (left.length > 0 && !skipRefused) {
        finishing.current = false
        setBusy(false)
        if (left.some((entry) => entry.state === 'conflict')) {
          setDismissedConflicts([])
        } else {
          setRefusedLeft(left)
        }
        return
      }
      await enqueueSave(async () => {
        await waitForReadinessSave()
        await finishSession(sessionId)
      })
      complete()
    } catch (error) {
      if (isSessionOver(error)) {
        const code = (error as ApiError).code
        const setsLogged = summarize(summaryExercises(), drafts, unit).sets
        if (earlierAnswerLost && (code === 'BLException_SessionsService_SessionAlreadyFinished' || setsLogged === 0)) {
          complete()
          return
        }
        leaveEndedSession()
        return
      }
      finishLost.current = true
      finishing.current = false
      showToast('error', 'Could not finish the workout. Try again.')
      setBusy(false)
    }
  }

  const retryTargets = async () => {
    if (retrying.current) {
      return
    }
    retrying.current = true
    setRetryingTargets(true)
    try {
      const version = ++targetsVersion.current
      const fresh = await getTargets(workout.id)
      if (version !== targetsVersion.current || !mounted.current) {
        return
      }
      setTargets(fresh)
      setTargetsFailed(false)
      setDrafts((current) => {
        const next = { ...current }
        for (const entry of workout.exercises) {
          const id = entry.exercise.id
          const served = fresh.find((item) => item.exerciseId === id)
          if (isUntouched(current[id])) {
            next[id] = emptyDrafts(suggestedSets(entry.targetSets, served))
          }
        }
        return next
      })
    } catch {
      showToast('error', 'Targets could not be loaded. Try again.')
    } finally {
      retrying.current = false
      setRetryingTargets(false)
    }
  }

  useEffect(() => {
    if (!targetsFailed) {
      return
    }
    const reconnect = () => void retryTargets()
    window.addEventListener('online', reconnect)
    return () => window.removeEventListener('online', reconnect)
  })

  const openSets = workout.exercises.reduce(
    (count, entry) => count + drafts[entry.exercise.id].filter((draft) => !draft.done).length,
    0,
  )

  const requestFinish = () => {
    if (openSets > 0) {
      setConfirmingFinish(true)
      return
    }
    void finish()
  }

  const minimize = () => {
    void flushSets()
    void navigate('/')
  }

  const updateDrafts = (change: (current: SetDraft[]) => SetDraft[]) => {
    lastLog.current.edited = true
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
    lastLog.current.edited = true
    patchSet(row, patch.effort === undefined ? patch : { ...patch, adviceAnswered: false })
    const current = drafts[exercise.id]
    if (patch.effort !== undefined && current[row].done) {
      storeSets(index, {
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
    if (completing) {
      const now = Date.now()
      if (!lastLog.current.edited && now - lastLog.current.at < LOG_GUARD_MS) {
        return false
      }
      lastLog.current = { at: now, edited: false }
    }
    patchSet(row, { ...values, done: completing, adviceAnswered: false })
    if (!completing) {
      storeSets(index, {
        ...drafts,
        [exercise.id]: current.map((draft, position) => (position === row ? { ...draft, done: false } : draft)),
      })
      return true
    }
    readiness.dismiss()
    setCompletedHaptic()
    rest.start(restSeconds, exercise.name)
    const updated = current.map((draft, position) => (position === row ? { ...draft, ...values, done: true } : draft))
    storeSets(index, { ...drafts, [exercise.id]: updated })
    if (updated.every((draft) => draft.done) && !isLast) {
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
        aria-valuemax={allSets}
        aria-valuenow={loggedSets}
        aria-valuetext={`${loggedSets} of ${allSets} sets logged`}
      >
        <i style={{ width: `${(loggedSets / allSets) * 100}%` }} />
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
          <span className="execution__clock" role="timer" aria-label="Elapsed time">
            {formatClock(elapsed)}
          </span>
        </div>
      </header>
      <SaveStatus sessionId={sessionId} userId={userId} onReview={() => setDismissedConflicts([])} />
      {targetsFailed ? <TargetsNotice busy={retryingTargets} onRetry={() => void retryTargets()} /> : null}
      {readiness.hidden ? null : (
        <ReadinessPrompt value={readiness.value} onSelect={readiness.select} onSkip={readiness.dismiss} />
      )}
      <p className="execution__eyebrow">
        Exercise {index + 1} of {total}
      </p>
      <h2 className="execution__exercise" ref={headingRef} tabIndex={-1}>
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
        onAnswerAdvice={(source, weight, reps) =>
          updateDrafts((current) => answerAdvice(current, source, weight, reps))
        }
      />
      <div className="execution__dock">
        <RestTimerPill
          remaining={rest.remaining}
          finishedAt={rest.finishedAt}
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
            <Button variant={advanceVariant} className="execution__next" loading={busy} onClick={requestFinish}>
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
      <Modal open={confirmingFinish} title="Finish workout?" onClose={() => setConfirmingFinish(false)}>
        <p className="execution__muted">
          {openSets} {openSets === 1 ? 'set is' : 'sets are'} not logged yet.
        </p>
        <div className="execution__confirm">
          <Button size="lg" fullWidth onClick={() => setConfirmingFinish(false)}>
            Keep going
          </Button>
          <Button
            variant="secondary"
            size="lg"
            fullWidth
            loading={busy}
            onClick={() => {
              setConfirmingFinish(false)
              void finish()
            }}
          >
            Finish anyway
          </Button>
        </div>
      </Modal>
      <ConflictDialog
        entry={openConflict}
        unit={unit}
        busy={false}
        onClose={() => openConflict && setDismissedConflicts((current) => [...current, openConflict.exerciseId])}
        onKeepMine={() => {
          if (openConflict) {
            keepMine(sessionId, openConflict.exerciseId)
            void flushSets()
          }
        }}
        onUseTheirs={() => {
          const theirs = openConflict ? adoptTheirs(sessionId, openConflict.exerciseId) : null
          if (openConflict && theirs) {
            loggedVersion.current += 1
            setDrafts((current) => ({
              ...current,
              [openConflict.exerciseId]: mergeServerSets(current[openConflict.exerciseId], setsToSession(theirs), unit),
            }))
            announceServerSets(sessionId)
          }
        }}
      />
      <Modal open={refusedLeft !== null} title="Some sets could not be saved" onClose={() => setRefusedLeft(null)}>
        <ul className="execution__muted">
          {(refusedLeft ?? []).map((entry) => (
            <li key={entry.exerciseId}>
              {entry.exerciseName}: {entry.message ?? 'The server refused these sets.'}
            </li>
          ))}
        </ul>
        <p className="execution__muted">
          If you finish without them, they stay stored on this phone but are not shown here again.
        </p>
        <div className="execution__confirm">
          <Button size="lg" fullWidth onClick={() => setRefusedLeft(null)}>
            Keep going
          </Button>
          <Button
            variant="secondary"
            size="lg"
            fullWidth
            loading={busy}
            onClick={() => {
              setRefusedLeft(null)
              void finish(true)
            }}
          >
            Finish without these sets
          </Button>
        </div>
      </Modal>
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
