import { motion } from 'motion/react'
import { Link } from 'react-router-dom'
import { spring } from '../../lib/motion'
import { workoutPath } from '../../lib/workoutPath'
import { useRestTimer } from '../../hooks/useRestTimer'
import { formatClock } from '../../lib/clock'
import { ElapsedTime } from './ElapsedTime'
import './WorkoutBar.css'

interface WorkoutBarProps {
  sessionId: string
  name: string
  startedAt: number
}

export function WorkoutBar({ sessionId, name, startedAt }: WorkoutBarProps) {
  const rest = useRestTimer(sessionId)
  const restText = rest.remaining !== null ? `Rest ${formatClock(rest.remaining)}` : rest.finished ? 'Rest over' : null
  return (
    <motion.aside
      className="workout-bar"
      aria-label="Workout in progress"
      initial={{ opacity: 0, y: 16 }}
      animate={{ opacity: 1, y: 0 }}
      transition={spring}
    >
      <Link to={workoutPath(sessionId)} className="workout-bar__link">
        <span className="workout-bar__dot" aria-hidden="true" />
        <span className="workout-bar__text">
          <strong>{name}</strong>
          <span>
            Workout in progress · <ElapsedTime key={startedAt} since={startedAt} />
            {restText ? ` · ${restText}` : null}
          </span>
        </span>
        <span className="workout-bar__resume">Resume</span>
      </Link>
    </motion.aside>
  )
}
