import { useEffect, useRef, useState } from 'react'
import { AnimatePresence, motion } from 'motion/react'
import { getPendingRating, type PendingRating } from '../../api/sessions'
import { spring } from '../../lib/motion'
import { dismissedRatings, rememberRatingDismissed } from './ratingDismissal'
import { formatFinishedAt } from './ratingText'
import { JointAcheCard } from './JointAcheCard'
import { SessionRatingCard } from './SessionRatingCard'

interface PendingRatingPromptProps {
  finishedSessionId?: string
}

function toShow(pending: PendingRating, finishedSessionId: string | undefined): PendingRating | null {
  const { sessionId, recordedDurationSeconds } = pending
  if (!sessionId || recordedDurationSeconds === null) {
    return null
  }
  const wanted = finishedSessionId === undefined ? pending.isDue : sessionId === finishedSessionId
  return wanted ? pending : null
}

function describe({ workoutName, finishedAt }: PendingRating, finishedSessionId: string | undefined): string {
  return finishedSessionId === undefined
    ? [workoutName, finishedAt ? formatFinishedAt(finishedAt) : null].filter(Boolean).join(' · ')
    : 'Best answered about 30 minutes after training. Rate now, or later from the dashboard.'
}

export function PendingRatingPrompt({ finishedSessionId }: PendingRatingPromptProps) {
  const [pending, setPending] = useState<PendingRating | null>(null)
  const [revision, setRevision] = useState(0)
  const engaged = useRef<string | null>(null)

  useEffect(() => {
    if (finishedSessionId !== undefined) {
      return
    }
    const refresh = () => {
      if (document.visibilityState === 'visible') {
        setRevision((value) => value + 1)
      }
    }
    document.addEventListener('visibilitychange', refresh)
    return () => document.removeEventListener('visibilitychange', refresh)
  }, [finishedSessionId])

  useEffect(() => {
    const controller = new AbortController()
    getPendingRating(dismissedRatings(), controller.signal)
      .then((next) => {
        if (!controller.signal.aborted) {
          setPending((current) =>
            current && current.sessionId === engaged.current ? current : toShow(next, finishedSessionId),
          )
        }
      })
      .catch(() => undefined)
    return () => controller.abort()
  }, [finishedSessionId, revision])

  return (
    <AnimatePresence>
      {pending?.sessionId && pending.recordedDurationSeconds !== null ? (
        <motion.div
          key={pending.sessionId}
          initial={{ opacity: 0, y: 12 }}
          animate={{ opacity: 1, y: 0 }}
          exit={{ opacity: 0, y: 12, pointerEvents: 'none' }}
          transition={spring}
        >
          <SessionRatingCard
            sessionId={pending.sessionId}
            recordedDurationSeconds={pending.recordedDurationSeconds}
            durationNeedsCheck={pending.durationNeedsCheck}
            description={describe(pending, finishedSessionId)}
            onEngage={() => {
              engaged.current = pending.sessionId
            }}
            onSkip={() => {
              rememberRatingDismissed(String(pending.sessionId))
              setPending(null)
            }}
            onExpired={() => setPending(null)}
          />
          {pending.exercises.length > 0 ? (
            <JointAcheCard
              key={pending.sessionId}
              sessionId={pending.sessionId}
              exercises={pending.exercises}
              onExpired={() => setPending(null)}
            />
          ) : null}
        </motion.div>
      ) : null}
    </AnimatePresence>
  )
}
