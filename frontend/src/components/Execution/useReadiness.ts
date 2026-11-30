import { useRef, useState } from 'react'
import { saveReadiness } from '../../api/sessions'
import { useToast } from '../ui/ToastContext'
import { isReadinessSkipped, rememberReadinessSkip } from './readinessSkip'
import { enqueueSave } from './saveQueue'

export function useReadiness(sessionId: string, stored: number | null) {
  const { showToast } = useToast()
  const [value, setValue] = useState(stored)
  const [skipped, setSkipped] = useState(() => isReadinessSkipped(sessionId))
  const saved = useRef(stored)
  const latest = useRef(0)

  const select = (next: number) => {
    const request = ++latest.current
    setValue(next)
    enqueueSave(async () => {
      await saveReadiness(sessionId, next)
      saved.current = next
    }).catch(() => {
      if (request === latest.current) {
        setValue(saved.current)
        showToast('error', 'Could not save your readiness.')
      }
    })
  }

  const skip = () => {
    rememberReadinessSkip(sessionId)
    setSkipped(true)
  }

  return { value, hidden: value === null && skipped, select, skip }
}
