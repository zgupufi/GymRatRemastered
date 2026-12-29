import { useSyncExternalStore } from 'react'
import { useAuth } from '../../auth/AuthContext'
import { Button } from '../ui/Button'
import { discardEntry, listEntries, subscribeOutbox } from './setOutbox'
import './LostSets.css'

export function LostSets() {
  const { user } = useAuth()
  const userId = user?.id ?? null
  const key = useSyncExternalStore(subscribeOutbox, () =>
    listEntries()
      .filter((entry) => entry.gone && entry.owner !== null && entry.owner === userId)
      .map((entry) => `${entry.sessionId}:${entry.exerciseId}`)
      .join(','),
  )
  const entries = listEntries().filter((entry) => key.split(',').includes(`${entry.sessionId}:${entry.exerciseId}`))
  if (entries.length === 0) {
    return null
  }
  return (
    <section className="lost-sets" aria-label="Sets that could not be saved">
      <h2>Sets that could not be saved</h2>
      <p>These workouts no longer exist. The sets are kept on this phone until you remove them.</p>
      <ul>
        {entries.map((entry) => (
          <li key={`${entry.sessionId}:${entry.exerciseId}`}>
            <span>
              {entry.workoutName} · {entry.exerciseName}: {entry.sets.length} {entry.sets.length === 1 ? 'set' : 'sets'}
            </span>
            <Button
              size="sm"
              variant="secondary"
              aria-label={`Remove ${entry.exerciseName} sets of ${entry.workoutName}`}
              onClick={() => discardEntry(entry.sessionId, entry.exerciseId)}
            >
              Remove
            </Button>
          </li>
        ))}
      </ul>
    </section>
  )
}
