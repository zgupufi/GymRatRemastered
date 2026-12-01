import { useRef, useState } from 'react'
import { saveSessionRating } from '../../api/sessions'
import { useToast } from '../ui/ToastContext'

interface Rating {
  rpe: number | null
  minutes: number | undefined
}

const UNRATED: Rating = { rpe: null, minutes: undefined }

export function useSessionRating(sessionId: string) {
  const { showToast } = useToast()
  const [rating, setRating] = useState(UNRATED)
  const draft = useRef(UNRATED)
  const saved = useRef(UNRATED)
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
    tail.current = save.catch(() => {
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
