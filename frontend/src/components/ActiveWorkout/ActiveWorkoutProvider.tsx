import { useEffect, useState, type ReactNode } from 'react'
import { useLocation } from 'react-router-dom'
import { getActiveSession } from '../../api/sessions'
import { getWorkout } from '../../api/workouts'
import { useAuth } from '../../auth/AuthContext'
import { stopRestUnlessSession } from '../../lib/restTimer'
import { isWorkoutPath } from '../../lib/workoutPath'
import { useWorkoutsChanged } from '../../lib/workoutsChanged'
import { waitForPendingSaves } from '../Execution/saveQueue'
import { mergeWaitingSets } from '../Execution/setOutbox'
import { ActiveWorkoutContext, type ActiveWorkoutState } from './ActiveWorkoutContext'

const LOADING: ActiveWorkoutState = { status: 'loading' }
const NONE: ActiveWorkoutState = { status: 'none' }

async function loadActiveWorkout(signal: AbortSignal, userId: string | null): Promise<ActiveWorkoutState> {
  await waitForPendingSaves().catch(() => undefined)
  const active = await getActiveSession(signal)
  if (!active.sessionId || !active.workoutId || !active.startedAt) {
    return NONE
  }
  const workout = await getWorkout(active.workoutId, signal)
  return workout.exercises.length > 0
    ? {
        status: 'active',
        sessionId: active.sessionId,
        startedAt: Date.parse(active.startedAt),
        workout,
        exercises: mergeWaitingSets(active.exercises, active.sessionId, userId),
      }
    : NONE
}

export function ActiveWorkoutProvider({ children }: { children: ReactNode }) {
  const { status, user } = useAuth()
  const userId = user?.id ?? null
  const { pathname } = useLocation()
  const enabled = status === 'authenticated' && !isWorkoutPath(pathname)
  const [state, setState] = useState<ActiveWorkoutState>(LOADING)
  const [revision, setRevision] = useState(0)

  if (!enabled && state !== LOADING) {
    setState(LOADING)
  }

  useWorkoutsChanged(() => setRevision((value) => value + 1))

  useEffect(() => {
    if (status === 'anonymous') {
      stopRestUnlessSession(null, null)
    }
  }, [status])

  useEffect(() => {
    const refresh = () => {
      if (document.visibilityState === 'visible') {
        setRevision((value) => value + 1)
      }
    }
    document.addEventListener('visibilitychange', refresh)
    return () => document.removeEventListener('visibilitychange', refresh)
  }, [])

  useEffect(() => {
    if (!enabled) {
      return
    }
    const controller = new AbortController()
    loadActiveWorkout(controller.signal, userId)
      .then((next) => {
        if (!controller.signal.aborted) {
          stopRestUnlessSession(next.status === 'active' ? next.sessionId : null, userId)
          setState(next)
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) {
          setState((current) => (current.status === 'loading' ? NONE : current))
        }
      })
    return () => controller.abort()
  }, [enabled, pathname, revision, userId])

  const idle = status === 'loading' ? LOADING : NONE

  return <ActiveWorkoutContext.Provider value={enabled ? state : idle}>{children}</ActiveWorkoutContext.Provider>
}
