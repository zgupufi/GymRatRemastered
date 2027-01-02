import { useEffect, useState, useSyncExternalStore } from 'react'
import { CloudOff } from 'lucide-react'
import { parseSummaryKey, subscribeOutbox, summaryKey } from './setOutbox'
import './SaveStatus.css'

const SLOW_SAVE_MS = 2000

interface SaveStatusProps {
  sessionId: string
  userId: string | null
  onReview?: () => void
}

function plural(count: number): string {
  return `${count} ${count === 1 ? 'set' : 'sets'}`
}

export function SaveStatus({ sessionId, userId, onReview }: SaveStatusProps) {
  const key = useSyncExternalStore(subscribeOutbox, () => summaryKey(sessionId, userId))
  const summary = parseSummaryKey(key)
  const waiting = summary.waiting > 0
  const [slow, setSlow] = useState(false)

  useEffect(() => {
    if (!waiting) {
      return
    }
    const timer = setTimeout(() => setSlow(true), SLOW_SAVE_MS)
    return () => {
      clearTimeout(timer)
      setSlow(false)
    }
  }, [waiting])

  const lines: string[] = []
  if (waiting && (summary.trouble || slow || summary.memoryOnly)) {
    lines.push(
      summary.memoryOnly
        ? `${plural(summary.waiting)} not sent yet. Keep this page open.`
        : `${plural(summary.waiting)} not sent yet. They are kept on this phone.`,
    )
  }
  if (summary.refused > 0) {
    lines.push(`${plural(summary.refused)} could not be saved. They are kept on this phone.`)
  }
  if (summary.conflict > 0) {
    lines.push(`${plural(summary.conflict)} need your decision. They are kept on this phone.`)
  }

  return (
    <div className="save-status" role="status">
      {lines.length > 0 ? (
        <p className="save-status__line">
          <CloudOff size={16} aria-hidden="true" />
          <span>{lines.join(' ')}</span>
          {summary.conflict > 0 && onReview ? (
            <button type="button" className="save-status__review" onClick={onReview}>
              Review
            </button>
          ) : null}
        </p>
      ) : null}
    </div>
  )
}
