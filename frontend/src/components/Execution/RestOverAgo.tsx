import { useEffect, useState } from 'react'
import { restOverAgo } from '../../lib/clock'

export function RestOverAgo({ finishedAt, className }: { finishedAt: number; className?: string }) {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const id = window.setInterval(() => setNow(Date.now()), 1000)
    return () => window.clearInterval(id)
  }, [])
  return <span className={className}>{restOverAgo(finishedAt, now)}</span>
}
