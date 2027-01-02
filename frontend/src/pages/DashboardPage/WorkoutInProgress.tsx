import { useEffect, useState } from 'react'
import { motion } from 'motion/react'
import { Check, Play } from 'lucide-react'
import { getTargets, type ActiveSession, type ExerciseTarget } from '../../api/sessions'
import type { Workout } from '../../api/workouts'
import { ElapsedTime } from '../../components/ActiveWorkout/ElapsedTime'
import { suggestedSets } from '../../components/Execution/sets'
import { ButtonLink } from '../../components/ui/ButtonLink'
import { spring } from '../../lib/motion'
import { workoutPath } from '../../lib/workoutPath'

interface WorkoutInProgressProps {
  sessionId: string
  workout: Workout
  startedAt: number
  saved: ActiveSession['exercises']
  refreshKey: number
}

export function WorkoutInProgress({ sessionId, workout, startedAt, saved, refreshKey }: WorkoutInProgressProps) {
  const [targets, setTargets] = useState<ExerciseTarget[]>([])

  useEffect(() => {
    const controller = new AbortController()
    getTargets(workout.id, controller.signal)
      .then(setTargets)
      .catch(() => undefined)
    return () => controller.abort()
  }, [workout.id, refreshKey])

  const rows = [...workout.exercises]
    .sort((a, b) => a.order - b.order)
    .map((entry) => {
      const logged = saved.find((item) => item.exerciseId === entry.exercise.id)?.sets.length ?? 0
      const target = targets.find((item) => item.exerciseId === entry.exercise.id)
      return { entry, logged, planned: Math.max(suggestedSets(entry.targetSets, target), logged) }
    })
  const logged = rows.reduce((sum, row) => sum + row.logged, 0)
  const planned = rows.reduce((sum, row) => sum + row.planned, 0)

  return (
    <motion.section
      className="dashboard__hero"
      aria-labelledby="dashboard-title"
      initial={{ opacity: 0, y: 12 }}
      animate={{ opacity: 1, y: 0 }}
      transition={spring}
    >
      <p className="dashboard__eyebrow dashboard__eyebrow--live">Workout in progress</p>
      <h1 id="dashboard-title">{workout.name}</h1>
      <p className="dashboard__summary">
        {logged} of {planned} sets logged · <ElapsedTime since={startedAt} />
      </p>
      <ul className="dashboard__exercises" aria-label="Exercises in this workout">
        {rows.map((row) => {
          const complete = row.planned > 0 && row.logged === row.planned
          return (
            <li key={row.entry.order}>
              <span>{row.entry.exercise.name}</span>
              <small className={complete ? 'dashboard__sets--complete' : undefined}>
                {complete ? <Check size={14} aria-hidden="true" /> : null}
                {row.logged} of {row.planned} {row.planned === 1 ? 'set' : 'sets'}
              </small>
            </li>
          )
        })}
      </ul>
      <ButtonLink to={workoutPath(sessionId)} size="lg" fullWidth>
        <Play size={18} fill="currentColor" aria-hidden="true" />
        Resume workout
      </ButtonLink>
    </motion.section>
  )
}
