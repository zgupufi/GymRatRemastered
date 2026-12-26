import { CloudOff } from 'lucide-react'
import { Button } from '../components/ui/Button'
import './ServerUnreachable.css'

export function ServerUnreachable({ onRetry }: { onRetry: () => void }) {
  return (
    <main className="server-unreachable">
      <CloudOff size={40} aria-hidden="true" />
      <h1>Could not reach the server</h1>
      <p>Your session is safe. We will try again in a moment, or you can try now.</p>
      <Button size="lg" onClick={onRetry}>
        Try again
      </Button>
    </main>
  )
}
