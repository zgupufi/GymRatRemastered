import { useEffect, useRef, useState } from 'react'
import { Check } from 'lucide-react'
import { friendlyErrorMessage } from '../../api/errors'
import { getWorkout, getAllWorkoutSummaries, replaceWorkoutExercises, type WorkoutSummary } from '../../api/workouts'
import { isWorkoutChangedError, WORKOUT_CHANGED_TEXT } from '../../lib/workoutChangedError'
import { Modal } from '../ui/Modal'
import { Spinner } from '../ui/Spinner'
import { useToast } from '../ui/ToastContext'
import './AddToWorkoutModal.css'

const DEFAULT_TARGET_SETS = 3
const CLOSE_DELAY_MS = 1500

interface AddToWorkoutModalProps {
  open: boolean
  exerciseId: string
  exerciseName?: string
  onClose: () => void
}

type Status = 'loading' | 'ready' | 'error'

function WorkoutChoices({ exerciseId, onClose }: Omit<AddToWorkoutModalProps, 'open'>) {
  const { showToast } = useToast()
  const [status, setStatus] = useState<Status>('loading')
  const [workouts, setWorkouts] = useState<WorkoutSummary[]>([])
  const [addedId, setAddedId] = useState<string | null>(null)
  const [busyId, setBusyId] = useState<string | null>(null)
  const closeTimer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined)

  useEffect(() => {
    const request = new AbortController()
    getAllWorkoutSummaries(request.signal)
      .then((result) => {
        setWorkouts(result)
        setStatus('ready')
      })
      .catch(() => {
        if (!request.signal.aborted) {
          setStatus('error')
        }
      })
    return () => request.abort()
  }, [])

  useEffect(() => () => clearTimeout(closeTimer.current), [])

  const add = async (workout: WorkoutSummary) => {
    setBusyId(workout.id)
    try {
      const current = await getWorkout(workout.id)
      const ordered = [...current.exercises].sort((a, b) => a.order - b.order)
      const previousIds = ordered.map((entry) => entry.exercise.id)
      const requests = ordered.map((entry) => ({
        exerciseId: entry.exercise.id,
        targetSets: entry.targetSets,
      }))
      if (!requests.some((entry) => entry.exerciseId === exerciseId)) {
        requests.push({ exerciseId, targetSets: DEFAULT_TARGET_SETS })
        await replaceWorkoutExercises(workout.id, requests, previousIds)
      }
      setAddedId(workout.id)
      closeTimer.current = setTimeout(onClose, CLOSE_DELAY_MS)
    } catch (error) {
      showToast(
        'error',
        isWorkoutChangedError(error) ? `${WORKOUT_CHANGED_TEXT} Try again.` : friendlyErrorMessage(error),
      )
    } finally {
      setBusyId(null)
    }
  }

  if (status === 'loading') {
    return <Spinner label="Loading workouts…" />
  }
  if (status === 'error') {
    return <p role="alert">Could not load your workouts.</p>
  }
  if (workouts.length === 0) {
    return <p className="add-to-workout__empty">No workouts available. Create one in Workouts page!</p>
  }
  return (
    <ul className="add-to-workout__list">
      {workouts.map((workout) => {
        const added = addedId === workout.id
        return (
          <li key={workout.id}>
            <button
              type="button"
              className={`add-to-workout__row${added ? ' add-to-workout__row--added' : ''}`}
              disabled={busyId !== null || addedId !== null}
              onClick={() => add(workout)}
            >
              <span>{workout.name}</span>
              {added ? (
                <span className="add-to-workout__added">
                  <Check size={16} aria-hidden="true" />
                  Added
                </span>
              ) : null}
            </button>
          </li>
        )
      })}
    </ul>
  )
}

export function AddToWorkoutModal({ open, exerciseId, exerciseName, onClose }: AddToWorkoutModalProps) {
  return (
    <Modal open={open} title="Choose workout" onClose={onClose}>
      {exerciseName ? <p className="add-to-workout__subject">Adding {exerciseName}</p> : null}
      <WorkoutChoices exerciseId={exerciseId} onClose={onClose} />
    </Modal>
  )
}
