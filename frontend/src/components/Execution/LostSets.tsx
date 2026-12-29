import { useState, useSyncExternalStore } from 'react'
import type { WeightUnit } from '../../api/auth'
import { useAuth } from '../../auth/AuthContext'
import { Button } from '../ui/Button'
import { ConflictDialog } from './ConflictDialog'
import { adoptTheirs, discardEntry, keepMine, listEntries, readEntry, subscribeOutbox } from './setOutbox'
import { announceServerSets, flushSets } from './setSync'
import './LostSets.css'

interface LostSetsProps {
  unit: WeightUnit
}

function shown(entry: { state: string; gone?: boolean }): boolean {
  return entry.gone === true || entry.state === 'conflict' || entry.state === 'refused'
}

export function LostSets({ unit }: LostSetsProps) {
  const { user } = useAuth()
  const userId = user?.id ?? null
  const [reviewing, setReviewing] = useState<string | null>(null)
  const key = useSyncExternalStore(subscribeOutbox, () =>
    listEntries()
      .filter((entry) => shown(entry) && entry.owner !== null && entry.owner === userId)
      .map((entry) => `${entry.sessionId}:${entry.exerciseId}`)
      .join(','),
  )
  const keys = key === '' ? [] : key.split(',')
  const entries = listEntries().filter((entry) => keys.includes(`${entry.sessionId}:${entry.exerciseId}`))
  const open = reviewing ? entries.find((entry) => `${entry.sessionId}:${entry.exerciseId}` === reviewing) : undefined
  if (entries.length === 0) {
    return null
  }
  return (
    <section className="lost-sets" aria-label="Sets that could not be saved">
      <h2>Sets that could not be saved</h2>
      <p>The sets are kept on this phone until they are saved or you remove them.</p>
      <ul>
        {entries.map((entry) => {
          const id = `${entry.sessionId}:${entry.exerciseId}`
          const count = `${entry.sets.length} ${entry.sets.length === 1 ? 'set' : 'sets'}`
          return (
            <li key={id}>
              <span>
                {entry.workoutName} · {entry.exerciseName}: {count}
                {entry.state === 'conflict' ? ' (logged on two devices)' : entry.message ? ` (${entry.message})` : ''}
              </span>
              {entry.state === 'conflict' ? (
                <Button
                  size="sm"
                  variant="secondary"
                  aria-label={`Review ${entry.exerciseName} sets of ${entry.workoutName}`}
                  onClick={() => setReviewing(id)}
                >
                  Review
                </Button>
              ) : (
                <Button
                  size="sm"
                  variant="secondary"
                  aria-label={`Remove ${entry.exerciseName} sets of ${entry.workoutName}`}
                  onClick={() => discardEntry(entry.sessionId, entry.exerciseId)}
                >
                  Remove
                </Button>
              )}
            </li>
          )
        })}
      </ul>
      <ConflictDialog
        entry={open?.state === 'conflict' ? open : null}
        unit={unit}
        busy={false}
        onClose={() => setReviewing(null)}
        onKeepMine={() => {
          if (open) {
            keepMine(open.sessionId, open.exerciseId)
            setReviewing(null)
            void flushSets()
          }
        }}
        onUseTheirs={() => {
          if (open && readEntry(open.sessionId, open.exerciseId)) {
            adoptTheirs(open.sessionId, open.exerciseId)
            announceServerSets(open.sessionId)
            setReviewing(null)
          }
        }}
      />
    </section>
  )
}
