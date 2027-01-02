import { useEffect, useMemo, useRef, useState } from 'react'
import { Check, Plus, Search, X } from 'lucide-react'
import { searchExercises, type Exercise } from '../../api/exercises'
import { useDebouncedValue } from '../../hooks/useDebouncedValue'
import { musclesLabel } from '../../lib/exerciseLabels'
import { CustomExerciseForm } from '../CustomExerciseForm/CustomExerciseForm'
import { Button } from '../ui/Button'
import { Input } from '../ui/Input'

const SEARCH_DELAY_MS = 250
const RESULT_LIMIT = 100

interface ExercisePickerProps {
  full?: boolean
  selectedIds: ReadonlySet<string>
  onAdd: (exercise: Exercise) => void
}

type Results =
  | { status: 'idle' }
  | { status: 'error'; term: string }
  | { status: 'loaded'; term: string; exercises: Exercise[]; totalCount: number }

function groupByMuscle(exercises: Exercise[], term: string): [string, Exercise[]][] {
  const groups = new Map<string, Exercise[]>()
  for (const exercise of exercises) {
    groups.set(exercise.mainMuscle, [...(groups.get(exercise.mainMuscle) ?? []), exercise])
  }
  const needle = term.toLowerCase()
  const entries = [...groups.entries()]
  return [
    ...entries.filter(([muscle]) => muscle.toLowerCase().includes(needle)),
    ...entries.filter(([muscle]) => !muscle.toLowerCase().includes(needle)),
  ]
}

export function ExercisePicker({ full = false, selectedIds, onAdd }: ExercisePickerProps) {
  const [term, setTerm] = useState('')
  const [open, setOpen] = useState(false)
  const [creating, setCreating] = useState(false)
  const [results, setResults] = useState<Results>({ status: 'idle' })
  const [reloadKey, setReloadKey] = useState(0)
  const containerRef = useRef<HTMLDivElement>(null)
  const debouncedTerm = useDebouncedValue(term.trim(), SEARCH_DELAY_MS)

  useEffect(() => {
    if (!debouncedTerm) {
      return
    }
    const controller = new AbortController()
    searchExercises({ term: debouncedTerm, sortBy: 'MainMuscle', pageSize: RESULT_LIMIT }, controller.signal)
      .then((page) => {
        if (!controller.signal.aborted) {
          setResults({ status: 'loaded', term: debouncedTerm, exercises: page.items, totalCount: page.totalCount })
        }
      })
      .catch(() => {
        if (!controller.signal.aborted) {
          setResults({ status: 'error', term: debouncedTerm })
        }
      })
    return () => controller.abort()
  }, [debouncedTerm, reloadKey])

  useEffect(() => {
    if (!open || creating) {
      return
    }
    const close = (event: MouseEvent | KeyboardEvent) => {
      if (event instanceof KeyboardEvent) {
        if (event.key === 'Escape') {
          setOpen(false)
        }
        return
      }
      if (!containerRef.current?.contains(event.target as Node)) {
        setOpen(false)
      }
    }
    document.addEventListener('mousedown', close)
    document.addEventListener('keydown', close)
    return () => {
      document.removeEventListener('mousedown', close)
      document.removeEventListener('keydown', close)
    }
  }, [open, creating])

  const currentTerm = term.trim()
  const status = results.status !== 'idle' && results.term === currentTerm ? results.status : 'loading'
  const groups = useMemo(
    () =>
      results.status === 'loaded' && results.term === currentTerm ? groupByMuscle(results.exercises, currentTerm) : [],
    [results, currentTerm],
  )
  const totalCount = results.status === 'loaded' && results.term === currentTerm ? results.totalCount : 0
  const shownCount = groups.reduce((sum, [, exercises]) => sum + exercises.length, 0)
  const showPanel = open && currentTerm.length > 0

  const changeTerm = (value: string) => {
    setTerm(value)
    setOpen(true)
  }

  return (
    <div className="exercise-picker" ref={containerRef}>
      <Input
        aria-label="Search exercises"
        placeholder="Search exercises…"
        icon={<Search size={18} />}
        value={term}
        onChange={(event) => changeTerm(event.target.value)}
        onFocus={() => setOpen(true)}
        autoComplete="off"
        disabled={full}
        hint={full ? 'A workout can have up to 50 exercises.' : undefined}
      />
      {term ? (
        <button
          type="button"
          className="exercise-picker__clear"
          aria-label="Clear search"
          onClick={() => changeTerm('')}
        >
          <X size={16} aria-hidden="true" />
        </button>
      ) : null}
      {showPanel ? (
        <div className="exercise-picker__panel">
          {status === 'loading' ? <p className="exercise-picker__note">Searching…</p> : null}
          {status === 'error' ? (
            <p className="exercise-picker__note" role="alert">
              Could not load exercises.
            </p>
          ) : null}
          {status === 'loaded' && groups.length === 0 ? (
            <div className="exercise-picker__note exercise-picker__empty">
              <p>No exercises match “{currentTerm}”.</p>
              <Button size="sm" onClick={() => setCreating(true)}>
                Create custom exercise
              </Button>
            </div>
          ) : null}
          {groups.map(([muscle, exercises]) => (
            <div key={muscle}>
              <div className="exercise-picker__group">{muscle}</div>
              {exercises.map((exercise) => {
                const added = selectedIds.has(exercise.id)
                return (
                  <button
                    key={exercise.id}
                    type="button"
                    className="exercise-picker__row"
                    disabled={added}
                    aria-label={`${added ? 'Already added' : 'Add'} ${exercise.name}${exercise.isCustom ? ' (custom)' : ''}`}
                    onClick={() => {
                      onAdd(exercise)
                      changeTerm('')
                    }}
                  >
                    <span>
                      {exercise.name}
                      <small>
                        {[
                          exercise.mainMuscle,
                          musclesLabel(exercise.secondaryMuscles),
                          exercise.equipment,
                          exercise.isCustom && 'Custom',
                        ]
                          .filter(Boolean)
                          .join(' · ')}
                      </small>
                    </span>
                    {added ? (
                      <Check size={18} className="exercise-picker__added" aria-hidden="true" />
                    ) : (
                      <Plus size={18} aria-hidden="true" />
                    )}
                  </button>
                )
              })}
            </div>
          ))}
          {status === 'loaded' && groups.length > 0 ? (
            <div className="exercise-picker__note exercise-picker__empty">
              {totalCount > shownCount ? (
                <p>
                  Showing {shownCount} of {totalCount}. Keep typing to narrow it down.
                </p>
              ) : null}
              <Button size="sm" variant="secondary" onClick={() => setCreating(true)}>
                Create custom exercise
              </Button>
            </div>
          ) : null}
        </div>
      ) : null}
      {creating ? (
        <CustomExerciseForm
          initialName={currentTerm}
          submitLabel="Create and add"
          onClose={() => setCreating(false)}
          onSaved={(exercise) => {
            onAdd(exercise)
            setTerm('')
            setOpen(false)
            setCreating(false)
            setResults({ status: 'idle' })
            setReloadKey((key) => key + 1)
            containerRef.current?.querySelector('input')?.focus()
          }}
        />
      ) : null}
    </div>
  )
}
