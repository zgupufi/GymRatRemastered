import { useId, useRef, useState } from 'react'
import { motion } from 'motion/react'
import { ApiError } from '../../api/client'
import { saveJointAches, type PendingRating } from '../../api/sessions'
import { press, spring } from '../../lib/motion'
import { useToast } from '../ui/ToastContext'

const WINDOW_CLOSED_CODE = 'BLException_SessionRatingsService_RatingWindowClosed'

interface JointAcheCardProps {
  sessionId: string
  exercises: PendingRating['exercises']
  onExpired: () => void
  onEngage?: () => void
  onDone?: () => void
  context?: string
}

export function JointAcheCard({ sessionId, exercises, onExpired, onEngage, onDone, context }: JointAcheCardProps) {
  const { showToast } = useToast()
  const titleId = useId()
  const [flagged, setFlagged] = useState(
    () => new Set(exercises.filter((exercise) => exercise.hasJointAche).map((exercise) => exercise.exerciseId)),
  )
  const saved = useRef(flagged)
  const latest = useRef(0)
  const tail = useRef<Promise<unknown>>(Promise.resolve())

  const toggle = (exerciseId: string) => {
    onEngage?.()
    const next = new Set(flagged)
    if (!next.delete(exerciseId)) {
      next.add(exerciseId)
    }
    setFlagged(next)
    const request = ++latest.current
    const save = tail.current.then(async () => {
      await saveJointAches(sessionId, [...next])
      saved.current = next
    })
    tail.current = save.catch((error: unknown) => {
      if (error instanceof ApiError && error.code === WINDOW_CLOSED_CODE) {
        showToast('error', 'The time to note this has passed.')
        onExpired()
        return
      }
      if (request === latest.current) {
        setFlagged(saved.current)
        showToast('error', 'Could not save your note.')
      }
    })
  }

  return (
    <section className="joint-ache" aria-labelledby={titleId}>
      <h2 id={titleId}>
        Joint ache or soreness? <small>Optional</small>
      </h2>
      {context ? <p className="joint-ache__context">{context}</p> : null}
      <p className="joint-ache__description">
        Tap any exercise that left a joint achy or sore today. Leave blank if none.
      </p>
      <ul className="joint-ache__list">
        {exercises.map((exercise) => {
          const on = flagged.has(exercise.exerciseId)
          return (
            <li key={exercise.exerciseId}>
              <motion.button
                type="button"
                className="joint-ache__option"
                aria-pressed={on}
                whileTap={press}
                transition={spring}
                onClick={() => toggle(exercise.exerciseId)}
              >
                <span>{exercise.name}</span>
                <i aria-hidden="true">{on ? 'Achy ✓' : 'None'}</i>
              </motion.button>
            </li>
          )
        })}
      </ul>
      <p className="joint-ache__note">
        The app only uses this to suggest an easier week or a different variation. It is not a diagnosis. If pain is
        sharp or keeps coming back, see a doctor or physiotherapist.
      </p>
      {onDone ? (
        <button type="button" className="joint-ache__done" onClick={onDone}>
          Done
        </button>
      ) : null}
    </section>
  )
}
