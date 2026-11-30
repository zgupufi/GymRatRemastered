import { useEffect, useRef, useState, type FormEvent } from 'react'
import type { WeightUnit } from '../../api/auth'
import {
  correctSession,
  deleteSession,
  getSessionDetail,
  type SessionDetail,
  type SessionSummary,
  type SetCorrection,
} from '../../api/sessionHistory'
import { Button } from '../../components/ui/Button'
import { Modal } from '../../components/ui/Modal'
import { useToast } from '../../components/ui/ToastContext'
import { restoredWeight, toKilograms, unitLabel } from '../../lib/weight'
import { detailDateLabel, sessionDate } from './historyDates'

interface HistorySessionProps {
  entry: SessionSummary
  unit: WeightUnit
  onClose: () => void
  onDelete: () => void
}

function getChanges(detail: SessionDetail, unit: WeightUnit, values: FormData): SetCorrection[] {
  return detail.exercises.flatMap(({ exerciseId, sets }) =>
    sets.flatMap((set) => {
      const prefix = `${exerciseId}-${set.setNumber}`
      const reps = Number(values.get(`${prefix}-reps`))
      const weight = Number(values.get(`${prefix}-weight`))
      const weightKg = weight === restoredWeight(set.weightKg, unit) ? set.weightKg : toKilograms(weight, unit)
      const rir = values.get(`${prefix}-rir`)
      const repsInReserve = rir === '' ? null : Number(rir)
      return reps === set.reps && weightKg === set.weightKg && repsInReserve === set.repsInReserve
        ? []
        : [{ exerciseId, setNumber: set.setNumber, reps, weightKg, repsInReserve }]
    }),
  )
}

function SessionSets({
  exercises,
  unit,
  editing,
}: {
  exercises: SessionDetail['exercises']
  unit: WeightUnit
  editing: boolean
}) {
  return exercises.map((exercise) => (
    <section className="history-exercise" key={exercise.exerciseId}>
      <h4>{exercise.exerciseName}</h4>
      <table aria-label={exercise.exerciseName}>
        <thead>
          <tr>
            <th scope="col">Set</th>
            <th scope="col">Reps</th>
            <th scope="col">Weight ({unitLabel(unit).toLowerCase()})</th>
            <th scope="col">
              <abbr title="Reps in reserve">RIR</abbr>
            </th>
          </tr>
        </thead>
        <tbody>
          {exercise.sets.map((set) => {
            const prefix = `${exercise.exerciseId}-${set.setNumber}`
            const label = `${exercise.exerciseName} set ${set.setNumber}`
            const weight = restoredWeight(set.weightKg, unit)
            return (
              <tr key={set.setNumber}>
                <th scope="row">{set.setNumber}</th>
                <td>
                  {editing ? (
                    <input
                      type="number"
                      name={`${prefix}-reps`}
                      aria-label={`${label} reps`}
                      min={1}
                      max={1000}
                      required
                      defaultValue={set.reps}
                    />
                  ) : (
                    set.reps
                  )}
                </td>
                <td>
                  {editing ? (
                    <input
                      type="number"
                      name={`${prefix}-weight`}
                      aria-label={`${label} weight in ${unitLabel(unit).toLowerCase()}`}
                      min={0}
                      max={restoredWeight(2000, unit)}
                      step="0.01"
                      required
                      defaultValue={weight}
                    />
                  ) : (
                    weight
                  )}
                </td>
                <td>
                  {editing ? (
                    <input
                      type="number"
                      name={`${prefix}-rir`}
                      aria-label={`${label} reps in reserve`}
                      min={0}
                      max={3}
                      defaultValue={set.repsInReserve ?? ''}
                    />
                  ) : (
                    (set.repsInReserve ?? '—')
                  )}
                </td>
              </tr>
            )
          })}
        </tbody>
      </table>
    </section>
  ))
}

export function HistorySession({ entry, unit, onClose, onDelete }: HistorySessionProps) {
  const { showToast } = useToast()
  const [detail, setDetail] = useState<SessionDetail>()
  const [loadError, setLoadError] = useState(false)
  const [attempt, setAttempt] = useState(0)
  const [mode, setMode] = useState<'view' | 'edit' | 'delete'>('view')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string>()
  const content = useRef<HTMLDivElement>(null)
  const { id } = entry

  useEffect(() => {
    const controller = new AbortController()
    void getSessionDetail(id, controller.signal).then(
      (data) => {
        if (!controller.signal.aborted) setDetail(data)
      },
      () => {
        if (!controller.signal.aborted) setLoadError(true)
      },
    )
    return () => controller.abort()
  }, [id, attempt])

  useEffect(() => {
    const selector = mode === 'edit' ? 'input' : mode === 'delete' ? '[data-cancel]' : '[data-edit]'
    content.current?.querySelector<HTMLElement>(selector)?.focus()
  }, [mode])

  function show(next: typeof mode) {
    setMode(next)
    setError(undefined)
  }

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!detail || busy) return
    const changes = getChanges(detail, unit, new FormData(event.currentTarget))
    if (changes.length === 0) {
      show('view')
      return
    }
    setBusy(true)
    setError(undefined)
    try {
      await correctSession(id, changes)
      const bySet = new Map(changes.map((change) => [`${change.exerciseId}-${change.setNumber}`, change]))
      setDetail({
        ...detail,
        exercises: detail.exercises.map((exercise) => ({
          ...exercise,
          sets: exercise.sets.map((set) => {
            const updated = bySet.get(`${exercise.exerciseId}-${set.setNumber}`)
            return updated
              ? {
                  setNumber: set.setNumber,
                  reps: updated.reps,
                  weightKg: updated.weightKg,
                  repsInReserve: updated.repsInReserve,
                }
              : set
          }),
        })),
      })
      show('view')
      showToast('success', 'Session updated.')
    } catch {
      setError('Could not save the changes. Try again.')
    } finally {
      setBusy(false)
    }
  }

  async function remove() {
    if (busy) return
    setBusy(true)
    setError(undefined)
    try {
      await deleteSession(id)
      onDelete()
    } catch {
      setError('Could not delete the session. Try again.')
      setBusy(false)
    }
  }

  const name = entry.workoutName ?? 'Deleted workout'
  const metadata = sessionDate(entry.startedAt, entry.durationSeconds, detailDateLabel)
  const title = mode === 'edit' ? 'Edit sets' : mode === 'delete' ? 'Delete this session?' : name
  return (
    <Modal
      open
      title={title}
      onClose={() => {
        if (!busy) onClose()
      }}
    >
      <div className="history-session" ref={content}>
        <p className="history-session__meta">
          {mode === 'edit' && `${name} · `}
          {metadata}
        </p>
        {!detail && !loadError && <p role="status">Loading session…</p>}
        {loadError && (
          <>
            <p role="alert">Could not load the session.</p>
            <Button
              variant="secondary"
              onClick={() => {
                setLoadError(false)
                setAttempt(attempt + 1)
              }}
            >
              Retry
            </Button>
          </>
        )}
        {error && (
          <p role="alert" className="history-session__error">
            {error}
          </p>
        )}
        {detail && mode === 'view' && (
          <>
            {detail.exercises.length === 0 && <p>No sets logged for this session.</p>}
            <SessionSets exercises={detail.exercises} unit={unit} editing={false} />
            <div className="history-session__actions">
              <Button variant="danger" onClick={() => show('delete')}>
                Delete session
              </Button>
              {detail.exercises.length > 0 && (
                <Button data-edit onClick={() => show('edit')}>
                  Edit sets
                </Button>
              )}
            </div>
          </>
        )}
        {detail && mode === 'edit' && (
          <form onSubmit={(event) => void save(event)}>
            <fieldset disabled={busy}>
              <SessionSets exercises={detail.exercises} unit={unit} editing />
            </fieldset>
            <div className="history-session__actions">
              <Button variant="secondary" disabled={busy} onClick={() => show('view')}>
                Cancel
              </Button>
              <Button type="submit" loading={busy}>
                Save changes
              </Button>
            </div>
          </form>
        )}
        {mode === 'delete' && (
          <>
            <p>
              {name} will be removed from History and Progress. Future targets may change. This action cannot be undone.
            </p>
            <div className="history-session__actions">
              <Button data-cancel variant="secondary" disabled={busy} onClick={() => show('view')}>
                Cancel
              </Button>
              <Button variant="danger" loading={busy} onClick={() => void remove()}>
                Delete session
              </Button>
            </div>
          </>
        )}
      </div>
    </Modal>
  )
}
