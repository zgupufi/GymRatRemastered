import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Plus, X } from 'lucide-react'
import type { WeightUnit } from '../../api/auth'
import { ApiError } from '../../api/client'
import { getSessionDetail, saveCorrectedSets, type SessionDetail, type SetValues } from '../../api/sessionHistory'
import {
  emptyDraft,
  isValidDraft,
  MAX_REPS,
  MAX_SETS,
  MAX_WEIGHT_KG,
  parseWeight,
} from '../../components/Execution/sets'
import { Button } from '../../components/ui/Button'
import { NumberInput } from '../../components/ui/NumberInput'
import { restoredWeight, toKilograms, unitLabel } from '../../lib/weight'

type DetailExercise = SessionDetail['exercises'][number]
type StoredSet = DetailExercise['sets'][number]

interface Row {
  key: number
  weight: string
  reps: string
  reserve: string
  source: StoredSet | null
}

interface Problem {
  field: string
  message: string
}

interface HistoryEditorProps {
  sessionId: string
  detail: SessionDetail
  unit: WeightUnit
  onCancel: () => void
  onDirtyChange?: (dirty: boolean) => void
  onDetail: (detail: SessionDetail) => void
  onSaved: (detail: SessionDetail) => void
  onChangedElsewhere: (detail: SessionDetail, someSaved: boolean) => void
}

const SETS_CHANGED = 'BLException_SessionsService_SetsChanged'
const LAST_SET = 'BLException_SessionsService_LastSetOfSession'

function sortedSets(exercise: DetailExercise): StoredSet[] {
  return [...exercise.sets].sort((a, b) => a.setNumber - b.setNumber)
}

function toValues(set: StoredSet): SetValues {
  return { reps: set.reps, weightKg: set.weightKg, repsInReserve: set.repsInReserve }
}

function rowsOf(exercise: DetailExercise, nextKey: () => number, unit: WeightUnit): Row[] {
  return sortedSets(exercise).map((set) => ({
    key: nextKey(),
    weight: String(restoredWeight(set.weightKg, unit)),
    reps: String(set.reps),
    reserve: String(set.repsInReserve ?? ''),
    source: set,
  }))
}

function valuesOf(row: Row, unit: WeightUnit): SetValues {
  const weight = parseWeight(row.weight)
  const weightKg =
    row.source && weight === restoredWeight(row.source.weightKg, unit) ? row.source.weightKg : toKilograms(weight, unit)
  return { reps: Number(row.reps), weightKg, repsInReserve: row.reserve === '' ? null : Number(row.reserve) }
}

function sameValues(a: SetValues[], b: SetValues[]): boolean {
  return (
    a.length === b.length &&
    a.every(
      (set, index) =>
        set.reps === b[index].reps &&
        set.weightKg === b[index].weightKg &&
        (set.repsInReserve ?? null) === (b[index].repsInReserve ?? null),
    )
  )
}

function rowProblem(row: Row, unit: WeightUnit): 'reps' | 'weight' | 'rir' | null {
  const reserve = Number(row.reserve)
  if (!isValidDraft({ ...emptyDraft(), weight: '0', reps: row.reps }, unit)) return 'reps'
  if (!isValidDraft({ ...emptyDraft(), weight: row.weight, reps: '1' }, unit)) return 'weight'
  if (row.reserve !== '' && !(Number.isInteger(reserve) && reserve >= 0 && reserve <= 3)) return 'rir'
  return null
}

export function HistoryEditor({
  sessionId,
  detail,
  unit,
  onCancel,
  onDirtyChange,
  onDetail,
  onSaved,
  onChangedElsewhere,
}: HistoryEditorProps) {
  const counter = useRef(1_000_000)
  const nextKey = () => ++counter.current
  const form = useRef<HTMLFormElement>(null)
  const [rows, setRows] = useState<Record<string, Row[]>>(() => {
    let key = 0
    return Object.fromEntries(
      detail.exercises.map((exercise) => [exercise.exerciseId, rowsOf(exercise, () => ++key, unit)]),
    )
  })
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string>()
  const [invalid, setInvalid] = useState<string>()
  const dirty = detail.exercises.some(
    (exercise) =>
      !sameValues(
        (rows[exercise.exerciseId] ?? []).map((row) => valuesOf(row, unit)),
        sortedSets(exercise).map(toValues),
      ),
  )
  useEffect(() => {
    onDirtyChange?.(dirty)
  }, [dirty, onDirtyChange])
  useEffect(() => () => onDirtyChange?.(false), [onDirtyChange])
  const label = unitLabel(unit).toLowerCase()
  const totalRows = Object.values(rows).reduce((sum, list) => sum + list.length, 0)

  function focusLater(name: string) {
    requestAnimationFrame(() => {
      const target = form.current?.querySelector<HTMLElement>(`[name="${name}"], [data-add="${name}"]`)
      target?.focus()
    })
  }

  function update(exerciseId: string, change: (list: Row[]) => Row[]) {
    setRows((current) => ({ ...current, [exerciseId]: change(current[exerciseId] ?? []) }))
    setError(undefined)
    setInvalid(undefined)
  }

  function edit(exerciseId: string, key: number, field: 'weight' | 'reps' | 'reserve', value: string) {
    update(exerciseId, (list) => list.map((row) => (row.key === key ? { ...row, [field]: value } : row)))
  }

  function add(exerciseId: string) {
    const key = nextKey()
    update(exerciseId, (list) => {
      if (list.length >= MAX_SETS) return list
      const last = list[list.length - 1]
      return [...list, { key, weight: last?.weight ?? '', reps: last?.reps ?? '', reserve: '', source: null }]
    })
    focusLater(`${exerciseId}-${key}-reps`)
  }

  function remove(exerciseId: string, key: number) {
    update(exerciseId, (list) => list.filter((row) => row.key !== key))
    focusLater(exerciseId)
  }

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    for (const exercise of detail.exercises) {
      const list = rows[exercise.exerciseId] ?? []
      for (const [index, row] of list.entries()) {
        const part = rowProblem(row, unit)
        if (part) {
          const field = `${exercise.exerciseId}-${row.key}-${part}`
          const problem: Problem = {
            field,
            message: `Check set ${index + 1} of ${exercise.exerciseName}: 1 to ${MAX_REPS} reps, up to ${restoredWeight(MAX_WEIGHT_KG, unit)} ${label}, 0 to 3 in reserve.`,
          }
          setError(problem.message)
          setInvalid(problem.field)
          const target = event.currentTarget.elements.namedItem(problem.field)
          if (target instanceof HTMLElement) target.focus()
          return
        }
      }
    }
    const changed = detail.exercises.filter(
      (exercise) =>
        !sameValues(
          (rows[exercise.exerciseId] ?? []).map((row) => valuesOf(row, unit)),
          sortedSets(exercise).map(toValues),
        ),
    )
    if (changed.length === 0) {
      onCancel()
      return
    }
    setBusy(true)
    setError(undefined)
    let current = detail
    try {
      for (const exercise of changed) {
        const sets = (rows[exercise.exerciseId] ?? []).map((row) => valuesOf(row, unit))
        try {
          await saveCorrectedSets(sessionId, exercise.exerciseId, sets, sortedSets(exercise).map(toValues))
        } catch (failure) {
          const code = failure instanceof ApiError ? failure.code : undefined
          if (code === SETS_CHANGED) {
            let fresh: SessionDetail
            try {
              fresh = await getSessionDetail(sessionId, new AbortController().signal)
            } catch {
              setError(
                `This workout was changed on another device and could not be reloaded.${current !== detail ? ' Some of your changes may already be saved.' : ''} Please try again.`,
              )
              return
            }
            onChangedElsewhere(fresh, current !== detail)
            return
          }
          if (current !== detail) onDetail(current)
          const others = current !== detail ? ' The changes before it were saved.' : ''
          setError(
            code === LAST_SET
              ? 'A workout must keep at least one set. To remove it, delete the session.'
              : `Could not save ${exercise.exerciseName}.${others} Try again.`,
          )
          return
        }
        current = {
          ...current,
          exercises: current.exercises.map((item) =>
            item.exerciseId === exercise.exerciseId
              ? { ...item, sets: sets.map((set, index) => ({ setNumber: index + 1, ...set })) }
              : item,
          ),
        }
      }
      let fresh = current
      try {
        fresh = await getSessionDetail(sessionId, new AbortController().signal)
      } catch {
        fresh = { ...current, exercises: current.exercises.filter((item) => item.sets.length > 0) }
      }
      onSaved(fresh)
    } finally {
      setBusy(false)
    }
  }

  return (
    <form ref={form} noValidate onSubmit={(event) => void save(event)}>
      {error ? (
        <p role="alert" className="history-session__error">
          {error}
        </p>
      ) : null}
      <fieldset disabled={busy}>
        {detail.exercises.map((exercise) => {
          const list = rows[exercise.exerciseId] ?? []
          return (
            <section className="history-exercise" key={exercise.exerciseId}>
              <h4>{exercise.exerciseName}</h4>
              {list.length > 0 ? (
                <table aria-label={exercise.exerciseName}>
                  <thead>
                    <tr>
                      <th scope="col">Set</th>
                      <th scope="col">Reps</th>
                      <th scope="col">Weight ({label})</th>
                      <th scope="col">
                        <abbr title="Reps in reserve">RIR</abbr>
                      </th>
                      <th scope="col" className="history-exercise__remove-head">
                        <span className="visually-hidden">Remove</span>
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {list.map((row, index) => {
                      const name = `${exercise.exerciseName} set ${index + 1}`
                      const prefix = `${exercise.exerciseId}-${row.key}`
                      return (
                        <tr key={row.key}>
                          <th scope="row">{index + 1}</th>
                          <td>
                            <NumberInput
                              name={`${prefix}-reps`}
                              aria-label={`${name} reps`}
                              aria-invalid={invalid === `${prefix}-reps` || undefined}
                              value={row.reps}
                              onValueChange={(value) => edit(exercise.exerciseId, row.key, 'reps', value)}
                            />
                          </td>
                          <td>
                            <NumberInput
                              decimal
                              name={`${prefix}-weight`}
                              aria-label={`${name} weight in ${label}`}
                              aria-invalid={invalid === `${prefix}-weight` || undefined}
                              value={row.weight}
                              onValueChange={(value) => edit(exercise.exerciseId, row.key, 'weight', value)}
                            />
                          </td>
                          <td>
                            <NumberInput
                              name={`${prefix}-rir`}
                              aria-label={`${name} reps in reserve`}
                              aria-invalid={invalid === `${prefix}-rir` || undefined}
                              value={row.reserve}
                              onValueChange={(value) => edit(exercise.exerciseId, row.key, 'reserve', value)}
                            />
                          </td>
                          <td>
                            <Button
                              variant="ghost"
                              className="history-exercise__remove"
                              aria-label={`Remove set ${index + 1} of ${exercise.exerciseName}`}
                              disabled={totalRows <= 1}
                              onClick={() => remove(exercise.exerciseId, row.key)}
                            >
                              <X size={18} aria-hidden="true" />
                            </Button>
                          </td>
                        </tr>
                      )
                    })}
                  </tbody>
                </table>
              ) : (
                <p className="history-exercise__empty">No sets left. Add a set to keep this exercise.</p>
              )}
              {totalRows <= 1 && list.length === 1 ? (
                <p className="history-exercise__hint">
                  This is the last set of the workout. To remove it, delete the session.
                </p>
              ) : null}
              <Button
                variant="secondary"
                data-add={exercise.exerciseId}
                aria-label={`Add set to ${exercise.exerciseName}`}
                disabled={list.length >= MAX_SETS}
                onClick={() => add(exercise.exerciseId)}
              >
                <Plus size={16} aria-hidden="true" /> Add set
              </Button>
            </section>
          )
        })}
      </fieldset>
      <div className="history-session__actions">
        <Button variant="secondary" disabled={busy} onClick={onCancel}>
          Cancel
        </Button>
        <Button type="submit" loading={busy}>
          Save changes
        </Button>
      </div>
    </form>
  )
}
