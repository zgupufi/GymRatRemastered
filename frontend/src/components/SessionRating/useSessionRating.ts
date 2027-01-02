import { useRef, useState } from 'react'
import { ApiError } from '../../api/client'
import { saveSessionRating } from '../../api/sessions'
import { useToast } from '../ui/ToastContext'

interface Rating {
  rpe: number | null
  minutes: number | undefined
}

const UNRATED: Rating = { rpe: null, minutes: undefined }
const WINDOW_CLOSED_CODE = 'BLException_SessionRatingsService_RatingWindowClosed'

export function useSessionRating(sessionId: string, onExpired: () => void, initial: Rating = UNRATED) {
  const { showToast } = useToast()
  const [rating, setRating] = useState(initial)
  const draft = useRef(initial)
  const saved = useRef(initial)
  const latest = useRef(0)
  const tail = useRef<Promise<unknown>>(Promise.resolve())

  const apply = (change: Partial<Rating>) => {
    const next = { ...draft.current, ...change }
    draft.current = next
    setRating(next)
    const { rpe, minutes } = next
    if (rpe === null) {
      return
    }
    const request = ++latest.current
    const save = tail.current.then(async () => {
      await saveSessionRating(sessionId, rpe, minutes)
      saved.current = next
    })
    tail.current = save.catch((error: unknown) => {
      if (error instanceof ApiError && error.code === WINDOW_CLOSED_CODE) {
        showToast('error', 'The time to rate this workout has passed.')
        onExpired()
        return
      }
      if (request === latest.current) {
        draft.current = saved.current
        setRating(saved.current)
        showToast('error', 'Could not save your session rating.')
      }
    })
  }

  return {
    ...rating,
    rate: (rpe: number) => apply({ rpe }),
    correctDuration: (minutes: number) => apply({ minutes }),
  }
}
