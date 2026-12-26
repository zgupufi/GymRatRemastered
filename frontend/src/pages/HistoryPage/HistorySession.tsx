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
import { emptyDraft, isValidDraft, MAX_REPS, MAX_WEIGHT_KG, parseWeight } from '../../components/Execution/sets'
import { Button } from '../../components/ui/Button'
import { Modal } from '../../components/ui/Modal'
import { NumberInput } from '../../components/ui/NumberInput'
import { useToast } from '../../components/ui/ToastContext'
import { restoredWeight, toKilograms, unitLabel } from '../../lib/weight'
import { detailDateLabel, sessionDate } from './historyDates'

interface HistorySessionProps {
  entry: SessionSummary
  unit: WeightUnit
  onClose: () => void
  onDelete: () => void
}

interface FormProblem {
  field: string
  message: string
}

function fieldText(values: FormData, name: string): string {
  const value = values.get(name)
  return typeof value === 'string' ? value : ''
}

function readForm(
  detail: SessionDetail,
  unit: WeightUnit,
  values: FormData,
): { changes: SetCorrection[] } | { problem: FormProblem } {
  const changes: SetCorrection[] = []
  for (const { exerciseId, exerciseName, sets } of detail.exercises) {
    for (const set of sets) {
      const prefix = `${exerciseId}-${set.setNumber}`
      const repsText = fieldText(values, `${prefix}-reps`)
      const weightText = fieldText(values, `${prefix}-weight`)
      const rirText = fieldText(values, `${prefix}-rir`)
      const rir = Number(rirText)
      const repsOk = isValidDraft({ ...emptyDraft(), weight: '0', reps: repsText }, unit)
      const weightOk = isValidDraft({ ...emptyDraft(), weight: weightText, reps: '1' }, unit)
      const rirOk = rirText === '' || (Number.isInteger(rir) && rir >= 0 && rir <= 3)
      if (!repsOk || !weightOk || !rirOk) {
        const part = !repsOk ? 'reps' : !weightOk ? 'weight' : 'rir'
        const limit = `${restoredWeight(MAX_WEIGHT_KG, unit)} ${unitLabel(unit).toLowerCase()}`
        return {
          problem: {
            field: `${prefix}-${part}`,
            message: `Check set ${set.setNumber} of ${exerciseName}: 1 to ${MAX_REPS} reps, up to ${limit}, 0 to 3 in reserve.`,
          },
        }
      }
      const reps = Number(repsText)
      const weight = parseWeight(weightText)
      const weightKg = weight === restoredWeight(set.weightKg, unit) ? set.weightKg : toKilograms(weight, unit)
      const repsInReserve = rirText === '' ? null : rir
      if (reps !== set.reps || weightKg !== set.weightKg || repsInReserve !== set.repsInReserve) {
        changes.push({ exerciseId, setNumber: set.setNumber, reps, weightKg, repsInReserve })
      }
    }
  }
  return { changes }
}

function HistoryNumber({
  initial,
  ...rest
}: {
  initial: string
  name: string
  'aria-label': string
  'aria-invalid'?: boolean
  decimal?: boolean
}) {
  const [value, setValue] = useState(initial)
  return <NumberInput {...rest} value={value} onValueChange={setValue} />
}

function SessionSets({
  exercises,
  unit,
  editing,
  invalid,
}: {
  exercises: SessionDetail['exercises']
  unit: WeightUnit
  editing: boolean
  invalid?: string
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
                    <HistoryNumber
                      name={`${prefix}-reps`}
                      aria-label={`${label} reps`}
                      aria-invalid={invalid === `${prefix}-reps` || undefined}
                      initial={String(set.reps)}
                    />
                  ) : (
                    set.reps
                  )}
                </td>
                <td>
                  {editing ? (
                    <HistoryNumber
                      decimal
                      name={`${prefix}-weight`}
                      aria-label={`${label} weight in ${unitLabel(unit).toLowerCase()}`}
                      aria-invalid={invalid === `${prefix}-weight` || undefined}
                      initial={String(weight)}
                    />
                  ) : (
                    weight
                  )}
                </td>
                <td>
                  {editing ? (
                    <HistoryNumber
                      name={`${prefix}-rir`}
                      aria-label={`${label} reps in reserve`}
                      aria-invalid={invalid === `${prefix}-rir` || undefined}
                      initial={String(set.repsInReserve ?? '')}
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
  const [invalid, setInvalid] = useState<string>()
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
    setInvalid(undefined)
  }

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!detail || busy) return
    const form = event.currentTarget
    const read = readForm(detail, unit, new FormData(form))
    if ('problem' in read) {
      setError(read.problem.message)
      setInvalid(read.problem.field)
      const field = form.elements.namedItem(read.problem.field)
      if (field instanceof HTMLElement) field.focus()
      return
    }
    setInvalid(undefined)
    const { changes } = read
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
          <form
            noValidate
            onChange={() => {
              if (invalid) {
                setInvalid(undefined)
                setError(undefined)
              }
            }}
            onSubmit={(event) => void save(event)}
          >
            <fieldset disabled={busy}>
              <SessionSets exercises={detail.exercises} unit={unit} editing invalid={invalid} />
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
