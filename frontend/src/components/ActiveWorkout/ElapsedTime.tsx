import { useStopwatch } from '../../hooks/useStopwatch'
import { formatClock } from '../../lib/clock'

export function ElapsedTime({ since }: { since: number }) {
  const elapsed = useStopwatch(true, since)
  return <span className="elapsed-time">{formatClock(elapsed)}</span>
}
