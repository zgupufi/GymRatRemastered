import { useRef, useState } from 'react'
import { saveReadiness } from '../../api/sessions'
import { useToast } from '../ui/ToastContext'
import { isReadinessDismissed, rememberReadinessDismissed } from './readinessDismissal'
import { enqueueReadinessSave } from './saveQueue'

export function useReadiness(sessionId: string, stored: number | null, trainingStarted: boolean, onSaved: () => void) {
  const { showToast } = useToast()
  const [value, setValue] = useState(stored)
  const [dismissed, setDismissed] = useState(() => trainingStarted || isReadinessDismissed(sessionId))
  const saved = useRef(stored)
  const latest = useRef(0)

  const select = (next: number) => {
    const request = ++latest.current
    setValue(next)
    enqueueReadinessSave(async () => {
      await saveReadiness(sessionId, next)
      saved.current = next
    }).then(
      () => {
        if (request === latest.current) {
          onSaved()
        }
      },
      () => {
        if (request === latest.current) {
          setValue(saved.current)
          showToast('error', 'Could not save your readiness.')
        }
      },
    )
  }

  const dismiss = () => {
    rememberReadinessDismissed(sessionId)
    setDismissed(true)
  }

  return { value, hidden: dismissed, select, dismiss }
}
