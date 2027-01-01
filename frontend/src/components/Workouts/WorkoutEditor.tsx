import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react'
import { Reorder, useDragControls } from 'motion/react'
import { GripVertical, Trash2 } from 'lucide-react'
import { replaceWorkoutExercises, getWorkout } from '../../api/workouts'
import type { Exercise } from '../../api/exercises'
import { useWorkoutsChanged } from '../../lib/workoutsChanged'
import { Button } from '../ui/Button'
import { NumberInput } from '../ui/NumberInput'
import { Spinner } from '../ui/Spinner'
import { useToast } from '../ui/ToastContext'
import { ExercisePicker } from './ExercisePicker'
import {
  DEFAULT_EFFORT_ZONE,
  EFFORT_ZONE_GROUPS,
  effortZoneFromKey,
  effortZoneKey,
  effortZoneLabel,
  type EffortZone,
} from './effortZones'
import { enqueueWorkoutSave, isWorkoutDeleted, waitForWorkoutSaves } from './workoutSaveQueue'

const DEFAULT_SETS = 3
const MIN_SETS = 1
const MAX_SETS = 20
const DEFAULT_REPS_MIN = 8
const DEFAULT_REPS_MAX = 12
const MIN_REPS = 1
const MAX_REPS = 30
const MAX_EXERCISES = 50

interface EditItem {
  exercise: Exercise
  targetSets: string
  repsMin: string
  repsMax: string
  rirMin: number
  rirMax: number
  weightStepKg?: number
  sendWeightStep?: boolean
}

interface RemovedItem {
  item: EditItem
  index: number
}

type State = { status: 'loading' } | { status: 'error' } | { status: 'ready'; items: EditItem[] }

interface WorkoutEditorProps {
  workoutId: string
}

type SaveStatus = 'idle' | 'saving' | 'saved' | 'error'

type Entry = ReturnType<typeof toEntries>[number]

const AUTOSAVE_DELAY_MS = 600
const UNDO_VISIBLE_MS = 8000

const STATUS_TEXT: Record<SaveStatus, string> = {
  idle: '',
  saving: 'Saving…',
  saved: 'Saved',
  error: 'Could not save',
}

const INVALID_TEXT = 'Not saved: check the marked field'
const CLOSE_ERROR_TEXT = 'Could not save your last changes to the workout.'

function isValidSets(value: string): boolean {
  const sets = Number(value)
  return Number.isInteger(sets) && sets >= MIN_SETS && sets <= MAX_SETS
}

function isValidReps(value: string): boolean {
  const reps = Number(value)
  return value !== '' && Number.isInteger(reps) && reps >= MIN_REPS && reps <= MAX_REPS
}

function isValidRange(item: Pick<EditItem, 'repsMin' | 'repsMax'>): boolean {
  return isValidReps(item.repsMin) && isValidReps(item.repsMax) && Number(item.repsMin) <= Number(item.repsMax)
}

function isValidItem(item: EditItem): boolean {
  return isValidSets(item.targetSets) && isValidRange(item)
}

function toEntries(items: EditItem[]) {
  return items.map((item) => ({
    exerciseId: item.exercise.id,
    targetSets: Number(item.targetSets),
    repsMin: Number(item.repsMin),
    repsMax: Number(item.repsMax),
    rirMin: item.rirMin,
    rirMax: item.rirMax,
    ...(item.sendWeightStep ? { weightStepKg: item.weightStepKg } : {}),
  }))
}

function entriesToSave(items: EditItem[], sent: Entry[]): Entry[] {
  return toEntries(items).map((entry, index) => {
    if (isValidItem(items[index])) {
      return entry
    }
    const last = sent.find((other) => other.exerciseId === entry.exerciseId)
    return {
      ...entry,
      targetSets: last?.targetSets ?? DEFAULT_SETS,
      repsMin: last?.repsMin ?? DEFAULT_REPS_MIN,
      repsMax: last?.repsMax ?? DEFAULT_REPS_MAX,
    }
  })
}

interface RowProps {
  item: EditItem
  index: number
  count: number
  onSetsChange: (value: string) => void
  onRangeChange: (patch: Partial<Pick<EditItem, 'repsMin' | 'repsMax'>>) => void
  onZoneChange: (zone: EffortZone) => void
  onRemove: () => void
  onMove: (direction: -1 | 1) => void
}

function ExerciseRow({ item, index, count, onSetsChange, onRangeChange, onZoneChange, onRemove, onMove }: RowProps) {
  const controls = useDragControls()
  const { exercise } = item

  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    if (event.key === 'ArrowUp' && index > 0) {
      event.preventDefault()
      onMove(-1)
    } else if (event.key === 'ArrowDown' && index < count - 1) {
      event.preventDefault()
      onMove(1)
    }
  }

  return (
    <Reorder.Item
      value={item}
      as="li"
      className="workout-editor__row"
      dragListener={false}
      dragControls={controls}
      whileDrag={{ scale: 1.02 }}
    >
      <button
        type="button"
        className="workout-editor__grip"
        aria-label={`Reorder ${exercise.name}. Use the arrow keys to move it.`}
        onPointerDown={(event) => controls.start(event)}
        onKeyDown={handleKeyDown}
      >
        <GripVertical size={18} aria-hidden="true" />
      </button>
      <span className="workout-editor__index" aria-hidden="true">
        {index + 1}
      </span>
      <div className="workout-editor__name">
        <strong>{exercise.name}</strong>
        <small>{[exercise.mainMuscle, exercise.equipment].filter(Boolean).join(' · ')}</small>
      </div>
      <label className="workout-editor__sets">
        <span>Sets</span>
        <NumberInput
          aria-label={`Sets for ${exercise.name}`}
          min={MIN_SETS}
          max={MAX_SETS}
          value={item.targetSets}
          aria-invalid={isValidSets(item.targetSets) ? undefined : true}
          onValueChange={onSetsChange}
        />
      </label>
      <fieldset className="workout-editor__reps">
        <legend>Reps</legend>
        <NumberInput
          aria-label={`Minimum reps for ${exercise.name}`}
          min={MIN_REPS}
          max={MAX_REPS}
          value={item.repsMin}
          aria-invalid={isValidRange(item) ? undefined : true}
          onValueChange={(repsMin) => onRangeChange({ repsMin })}
        />
        <span aria-hidden="true">–</span>
        <NumberInput
          aria-label={`Maximum reps for ${exercise.name}`}
          min={MIN_REPS}
          max={MAX_REPS}
          value={item.repsMax}
          aria-invalid={isValidRange(item) ? undefined : true}
          onValueChange={(repsMax) => onRangeChange({ repsMax })}
        />
      </fieldset>
      <label className="workout-editor__effort">
        <span>Effort</span>
        <select
          aria-label={`Target effort for ${exercise.name}`}
          value={effortZoneKey(item)}
          onChange={(event) => onZoneChange(effortZoneFromKey(event.target.value))}
        >
          {EFFORT_ZONE_GROUPS.map((group) => (
            <optgroup key={group.label} label={group.label}>
              {group.zones.map((zone) => (
                <option key={effortZoneKey(zone)} value={effortZoneKey(zone)}>
                  {effortZoneLabel(zone)}
                </option>
              ))}
            </optgroup>
          ))}
        </select>
      </label>
      <button
        type="button"
        className="icon-button icon-button--danger"
        aria-label={`Remove ${exercise.name}`}
        onClick={onRemove}
      >
        <Trash2 size={16} aria-hidden="true" />
      </button>
    </Reorder.Item>
  )
}

export function WorkoutEditor({ workoutId }: WorkoutEditorProps) {
  const [state, setState] = useState<State>({ status: 'loading' })
  const [saveStatus, setSaveStatus] = useState<SaveStatus>('idle')
  const { showToast } = useToast()
  const showToastRef = useRef(showToast)
  const unmounted = useRef(false)
  const failed = useRef(false)
  const closeSaveQueued = useRef(false)
  const dirty = useRef(false)
  const latest = useRef<EditItem[]>([])
  const sentEntries = useRef<Entry[]>([])
  const sentKey = useRef<string | null>(null)
  const inFlight = useRef(0)
  const everSent = useRef(false)
  const saveTimer = useRef<number | undefined>(undefined)
  const saveSequence = useRef(0)
  const externalChanges = useRef(0)
  const [revision, setRevision] = useState(0)
  const [removed, setRemoved] = useState<RemovedItem | null>(null)

  useEffect(() => {
    showToastRef.current = showToast
  }, [showToast])

  useWorkoutsChanged((source) => {
    if (source === 'page') {
      return
    }
    window.clearTimeout(saveTimer.current)
    dirty.current = false
    failed.current = false
    saveSequence.current += 1
    externalChanges.current += 1
    setSaveStatus('idle')
    setRemoved(null)
    setState({ status: 'loading' })
    setRevision((value) => value + 1)
  })

  useEffect(() => {
    const controller = new AbortController()
    waitForWorkoutSaves(workoutId)
      .then(() => getWorkout(workoutId, controller.signal))
      .then((workout) => {
        if (controller.signal.aborted) {
          return
        }
        const loaded = [...workout.exercises]
          .sort((a, b) => a.order - b.order)
          .map((entry) => ({
            exercise: entry.exercise,
            targetSets: String(entry.targetSets),
            repsMin: String(entry.repsMin),
            repsMax: String(entry.repsMax),
            rirMin: entry.rirMin,
            rirMax: entry.rirMax,
            weightStepKg: entry.weightStepKg,
          }))
        window.clearTimeout(saveTimer.current)
        dirty.current = false
        failed.current = false
        latest.current = loaded
        sentEntries.current = toEntries(loaded)
        sentKey.current = JSON.stringify(sentEntries.current)
        setState({ status: 'ready', items: loaded })
      })
      .catch(() => {
        if (!controller.signal.aborted) {
          setState({ status: 'error' })
        }
      })
    return () => controller.abort()
  }, [workoutId, revision])

  const items = useMemo(() => (state.status === 'ready' ? state.items : []), [state])
  const selectedIds = useMemo(() => new Set(items.map((item) => item.exercise.id)), [items])

  const send = useCallback(
    (entries: Entry[]) => {
      const changes = externalChanges.current
      const previousEntries = sentEntries.current
      const key = JSON.stringify(entries)
      sentEntries.current = entries
      sentKey.current = key
      everSent.current = true
      inFlight.current += 1
      return enqueueWorkoutSave(workoutId, async () => {
        if (changes === externalChanges.current) {
          await replaceWorkoutExercises(workoutId, entries)
        }
      })
        .catch((error: unknown) => {
          if (sentKey.current === key) {
            sentEntries.current = previousEntries
            sentKey.current = null
          }
          throw error
        })
        .finally(() => {
          inFlight.current -= 1
        })
    },
    [workoutId],
  )

  const nextEntries = useCallback((items: EditItem[]): Entry[] | null => {
    const entries = entriesToSave(items, sentEntries.current)
    return JSON.stringify(entries) === sentKey.current ? null : entries
  }, [])

  const persist = useCallback(
    async (items: EditItem[]) => {
      dirty.current = false
      const entries = nextEntries(items)
      if (!entries) {
        if (inFlight.current === 0) {
          setSaveStatus(everSent.current ? 'saved' : 'idle')
        }
        return
      }
      saveSequence.current += 1
      const sequence = saveSequence.current
      setSaveStatus('saving')
      try {
        await send(entries)
        if (sequence === saveSequence.current) {
          failed.current = false
          setSaveStatus(dirty.current ? 'saving' : 'saved')
        }
      } catch {
        if (unmounted.current) {
          if (!closeSaveQueued.current && !isWorkoutDeleted(workoutId)) {
            showToastRef.current('error', CLOSE_ERROR_TEXT)
          }
          return
        }
        if (sequence === saveSequence.current) {
          dirty.current = true
          failed.current = true
          setSaveStatus('error')
        }
      }
    },
    [send, nextEntries, workoutId],
  )

  const setItems = (next: EditItem[]) => {
    latest.current = next
    dirty.current = true
    window.clearTimeout(saveTimer.current)
    saveTimer.current = window.setTimeout(() => void persist(next), AUTOSAVE_DELAY_MS)
    setState({ status: 'ready', items: next })
  }

  useEffect(() => {
    unmounted.current = false
    closeSaveQueued.current = false
    return () => {
      unmounted.current = true
      window.clearTimeout(saveTimer.current)
      if (!dirty.current || isWorkoutDeleted(workoutId)) {
        return
      }
      const entries = nextEntries(latest.current)
      if (entries) {
        closeSaveQueued.current = true
        send(entries).catch(() => {
          if (!isWorkoutDeleted(workoutId)) {
            showToastRef.current('error', CLOSE_ERROR_TEXT)
          }
        })
      }
    }
  }, [send, nextEntries, workoutId])

  useEffect(() => {
    const warn = (event: BeforeUnloadEvent) => {
      if (dirty.current || failed.current) {
        event.preventDefault()
      }
    }
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [])

  useEffect(() => {
    if (!removed) {
      return
    }
    const timer = window.setTimeout(() => setRemoved(null), UNDO_VISIBLE_MS)
    return () => window.clearTimeout(timer)
  }, [removed])

  const remove = (index: number) => {
    setRemoved({ item: items[index], index })
    setItems(items.filter((_, i) => i !== index))
  }

  const undoRemove = ({ item, index }: RemovedItem) => {
    const stored = sentEntries.current.some((entry) => entry.exerciseId === item.exercise.id)
    const restored = { ...item, sendWeightStep: item.sendWeightStep || (!stored && item.weightStepKg !== undefined) }
    setRemoved(null)
    setItems([...items.slice(0, index), restored, ...items.slice(index)])
  }

  const move = (index: number, direction: -1 | 1) => {
    const next = [...items]
    const target = index + direction
    ;[next[index], next[target]] = [next[target], next[index]]
    setItems(next)
  }

  if (state.status === 'loading') {
    return <Spinner label="Loading workout…" />
  }
  if (state.status === 'error') {
    return <p role="alert">Could not load this workout.</p>
  }

  const hasInvalidField = !items.every(isValidItem)
  const undoable =
    removed && !selectedIds.has(removed.item.exercise.id) && items.length < MAX_EXERCISES ? removed : null
  const statusText = hasInvalidField ? INVALID_TEXT : STATUS_TEXT[saveStatus]

  return (
    <div className="workout-editor">
      <ExercisePicker
        full={items.length >= MAX_EXERCISES}
        selectedIds={selectedIds}
        onAdd={(exercise) =>
          setItems([
            ...items,
            {
              exercise,
              targetSets: String(DEFAULT_SETS),
              repsMin: String(DEFAULT_REPS_MIN),
              repsMax: String(DEFAULT_REPS_MAX),
              ...DEFAULT_EFFORT_ZONE,
            },
          ])
        }
      />
      {items.length === 0 ? (
        <p className="workout-editor__empty">You haven’t added any exercises yet.</p>
      ) : (
        <Reorder.Group as="ul" axis="y" values={items} onReorder={setItems} className="workout-editor__list">
          {items.map((item, index) => (
            <ExerciseRow
              key={item.exercise.id}
              item={item}
              index={index}
              count={items.length}
              onSetsChange={(value) =>
                setItems(items.map((entry, i) => (i === index ? { ...entry, targetSets: value } : entry)))
              }
              onRangeChange={(patch) =>
                setItems(items.map((entry, i) => (i === index ? { ...entry, ...patch } : entry)))
              }
              onZoneChange={(zone) => setItems(items.map((entry, i) => (i === index ? { ...entry, ...zone } : entry)))}
              onRemove={() => remove(index)}
              onMove={(direction) => move(index, direction)}
            />
          ))}
        </Reorder.Group>
      )}
      {undoable ? (
        <div className="workout-editor__undo" role="status">
          <span>Removed {undoable.item.exercise.name}</span>
          <Button size="sm" variant="secondary" onClick={() => undoRemove(undoable)}>
            Undo
          </Button>
        </div>
      ) : null}
      <div className="workout-editor__footer">
        <span>
          Drag the handle to reorder · sets {MIN_SETS}–{MAX_SETS} · reps {MIN_REPS}–{MAX_REPS} · effort is the reps left
          in reserve at the end of a set
        </span>
        <span className="workout-editor__status" role="status" data-status={hasInvalidField ? 'invalid' : saveStatus}>
          {statusText}
        </span>
        {saveStatus === 'error' && !hasInvalidField ? (
          <Button size="sm" variant="secondary" onClick={() => void persist(latest.current)}>
            Try again
          </Button>
        ) : null}
      </div>
    </div>
  )
}
