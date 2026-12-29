import type { WeightUnit } from '../../api/auth'
import type { SessionSetEntry } from '../../api/sessions'
import { displayWeight, unitLabel } from '../../lib/weight'
import { Button } from '../ui/Button'
import { Modal } from '../ui/Modal'
import type { OutboxEntry } from './setOutbox'
import './ConflictDialog.css'

interface ConflictDialogProps {
  entry: OutboxEntry | null
  unit: WeightUnit
  busy: boolean
  onClose: () => void
  onKeepMine: () => void
  onUseTheirs: () => void
}

function describe(set: SessionSetEntry, unit: WeightUnit): string {
  const weight =
    set.weightKg === 0 ? 'Bodyweight' : `${displayWeight(set.weightKg, unit)} ${unitLabel(unit).toLowerCase()}`
  const left = set.repsInReserve == null ? '' : `, ${set.repsInReserve} left`
  return `${weight} × ${set.reps}${left}`
}

function List({ title, sets, unit }: { title: string; sets: SessionSetEntry[]; unit: WeightUnit }) {
  return (
    <section className="conflict__list" aria-label={title}>
      <h3>{title}</h3>
      {sets.length === 0 ? (
        <p>No sets</p>
      ) : (
        <ol>
          {sets.map((set, position) => (
            <li key={position}>{describe(set, unit)}</li>
          ))}
        </ol>
      )}
    </section>
  )
}

export function ConflictDialog({ entry, unit, busy, onClose, onKeepMine, onUseTheirs }: ConflictDialogProps) {
  return (
    <Modal open={entry !== null} title={`${entry?.exerciseName ?? ''} was logged on two devices`} onClose={onClose}>
      {entry ? (
        <>
          <div className="conflict__lists">
            <List title="This phone" sets={entry.sets} unit={unit} />
            <List title="Other device" sets={entry.theirs ?? []} unit={unit} />
          </div>
          <div className="conflict__actions">
            <Button size="lg" fullWidth loading={busy} onClick={onKeepMine}>
              Keep this phone&apos;s sets
            </Button>
            <Button variant="secondary" size="lg" fullWidth loading={busy} onClick={onUseTheirs}>
              Use the other sets
            </Button>
          </div>
        </>
      ) : null}
    </Modal>
  )
}
