import { useState } from 'react'
import type { PendingRating } from '../../api/sessions'
import { announceWorkoutsChanged } from '../../lib/workoutsChanged'
import { JointAcheCard } from './JointAcheCard'
import { formatFinishedAt } from './ratingText'
import { SessionRatingCard } from './SessionRatingCard'
import './SessionRating.css'

type Recent = NonNullable<PendingRating['recent']>

interface RecentRatingLineProps {
  recent: Recent
  onChanged: () => void
  onEditing: (editing: boolean) => void
}

function describe(recent: Recent): string {
  const aches = recent.exercises.filter((exercise) => exercise.hasJointAche).map((exercise) => exercise.name)
  return [
    recent.workoutName,
    formatFinishedAt(recent.finishedAt),
    recent.sessionRpe === null ? 'No effort rating' : `Effort ${recent.sessionRpe} of 10`,
    aches.length === 0 ? 'No joint ache' : `Joint ache: ${aches.join(', ')}`,
  ]
    .filter(Boolean)
    .join(' · ')
}

export function RecentRatingLine({ recent, onChanged, onEditing }: RecentRatingLineProps) {
  const [editing, setEditing] = useState(false)

  const open = () => {
    setEditing(true)
    onEditing(true)
  }

  const close = () => {
    setEditing(false)
    onEditing(false)
    announceWorkoutsChanged()
    onChanged()
  }

  if (!editing) {
    return (
      <div className="recent-rating">
        <p>{describe(recent)}</p>
        <button type="button" onClick={open}>
          Change
        </button>
      </div>
    )
  }

  return (
    <div className="recent-rating__editor">
      <SessionRatingCard
        sessionId={recent.sessionId}
        recordedDurationSeconds={recent.recordedDurationSeconds}
        durationNeedsCheck={recent.durationNeedsCheck && recent.durationMinutes === null}
        description="Change your answer for this workout."
        initial={{ rpe: recent.sessionRpe, minutes: recent.durationMinutes ?? undefined }}
        onEngage={() => undefined}
        onSkip={close}
        skipLabel="Close"
        onExpired={close}
      />
      {recent.exercises.length > 0 ? (
        <JointAcheCard sessionId={recent.sessionId} exercises={recent.exercises} onExpired={close} />
      ) : null}
      <button type="button" className="recent-rating__done" onClick={close}>
        Done
      </button>
    </div>
  )
}
