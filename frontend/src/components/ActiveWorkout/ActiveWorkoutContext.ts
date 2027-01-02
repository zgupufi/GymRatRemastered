import { createContext, useContext } from 'react'
import type { ActiveSession } from '../../api/sessions'
import type { Workout } from '../../api/workouts'

export type ActiveWorkoutState =
  | { status: 'loading' }
  | { status: 'none' }
  | {
      status: 'active'
      sessionId: string
      startedAt: number
      workout: Workout
      exercises: ActiveSession['exercises']
    }

export const ActiveWorkoutContext = createContext<ActiveWorkoutState>({ status: 'none' })

export function useActiveWorkout(): ActiveWorkoutState {
  return useContext(ActiveWorkoutContext)
}
