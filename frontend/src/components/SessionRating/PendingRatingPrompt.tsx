import { useEffect, useState } from 'react'
import { getPendingRating, type PendingRating } from '../../api/sessions'
import { isRatingDismissed, rememberRatingDismissed } from './ratingDismissal'
import { formatFinishedAt } from './ratingText'
import { SessionRatingCard } from './SessionRatingCard'

interface PendingRatingPromptProps {
  finishedSessionId?: string
}

function toShow(pending: PendingRating, finishedSessionId: string | undefined): PendingRating | null {
  const { sessionId, recordedDurationSeconds } = pending
  if (!sessionId || recordedDurationSeconds === null || isRatingDismissed(sessionId)) {
    return null
  }
  const wanted = finishedSessionId === undefined ? pending.isDue : sessionId === finishedSessionId
  return wanted ? pending : null
}

export function PendingRatingPrompt({ finishedSessionId }: PendingRatingPromptProps) {
  const [pending, setPending] = useState<PendingRating | null>(null)
  const [revision, setRevision] = useState(0)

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
    getPendingRating(controller.signal)
      .then((next) => {
        if (!controller.signal.aborted) {
          setPending((current) => current ?? toShow(next, finishedSessionId))
        }
      })
      .catch(() => undefined)
    return () => controller.abort()
  }, [finishedSessionId, revision])

  if (!pending?.sessionId || pending.recordedDurationSeconds === null) {
    return null
  }

  const { sessionId, workoutName, finishedAt } = pending
  return (
    <SessionRatingCard
      key={sessionId}
      sessionId={sessionId}
      recordedDurationSeconds={pending.recordedDurationSeconds}
      durationNeedsCheck={pending.durationNeedsCheck}
      description={
        finishedSessionId === undefined
          ? [workoutName, finishedAt ? formatFinishedAt(finishedAt) : null].filter(Boolean).join(' · ')
          : 'Best answered about 30 minutes after training. Rate now, or later from the dashboard.'
      }
      onSkip={() => {
        rememberRatingDismissed(sessionId)
        setPending(null)
      }}
    />
  )
}
