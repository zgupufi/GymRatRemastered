import { Button } from '../ui/Button'
import './TargetsNotice.css'

interface TargetsNoticeProps {
  busy: boolean
  onRetry: () => void
}

export function TargetsNotice({ busy, onRetry }: TargetsNoticeProps) {
  return (
    <div className="targets-notice" role="status">
      <span>Targets could not be loaded.</span>
      <Button size="sm" variant="secondary" loading={busy} onClick={onRetry}>
        Try again
      </Button>
    </div>
  )
}
