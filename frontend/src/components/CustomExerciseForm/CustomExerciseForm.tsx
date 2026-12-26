import { useRef, useState, type FormEvent } from 'react'
import { ApiError } from '../../api/client'
import { friendlyErrorMessage } from '../../api/errors'
import {
  ARCHIVED_CUSTOM_EXERCISE_NAME_CODE,
  createCustomExercise,
  EQUIPMENT_OPTIONS,
  getExercise,
  MUSCLE_GROUPS,
  restoreCustomExercise,
  updateCustomExercise,
  type Exercise,
} from '../../api/exercises'
import { Button } from '../ui/Button'
import { Input } from '../ui/Input'
import { Modal } from '../ui/Modal'
import './CustomExerciseForm.css'

interface CustomExerciseFormProps {
  exercise?: Exercise
  initialName?: string
  submitLabel: string
  onClose: () => void
  onSaved: (exercise: Exercise) => void
}

function readTextField(fields: FormData, name: string) {
  const value = fields.get(name)
  return typeof value === 'string' ? value.trim() : ''
}

export function CustomExerciseForm({ exercise, initialName, submitLabel, onClose, onSaved }: CustomExerciseFormProps) {
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [archivedId, setArchivedId] = useState<string>()
  const inFlight = useRef(false)

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    event.stopPropagation()
    if (inFlight.current) {
      return
    }
    const fields = new FormData(event.currentTarget)
    const request = {
      name: readTextField(fields, 'name'),
      mainMuscle: MUSCLE_GROUPS.find((option) => option === fields.get('muscle')) ?? null,
      equipment: EQUIPMENT_OPTIONS.find((option) => option === fields.get('equipment')) ?? null,
      note: readTextField(fields, 'note') || null,
      youtubeLink: readTextField(fields, 'video') || null,
    }
    if (!request.name) {
      setError('Enter an exercise name.')
      return
    }
    inFlight.current = true
    setSaving(true)
    setError('')
    setArchivedId(undefined)
    try {
      const saved = exercise ? await updateCustomExercise(exercise.id, request) : await createCustomExercise(request)
      onSaved(saved)
    } catch (failure) {
      if (failure instanceof ApiError && failure.code === ARCHIVED_CUSTOM_EXERCISE_NAME_CODE && failure.exerciseId) {
        setArchivedId(failure.exerciseId)
        return
      }
      setError(
        (failure instanceof ApiError ? failure.fieldErrors[0]?.message : undefined) ?? friendlyErrorMessage(failure),
      )
    } finally {
      inFlight.current = false
      setSaving(false)
    }
  }

  const restore = async () => {
    if (!archivedId || inFlight.current) {
      return
    }
    inFlight.current = true
    setSaving(true)
    setError('')
    try {
      await restoreCustomExercise(archivedId)
      onSaved(await getExercise(archivedId))
    } catch (failure) {
      setArchivedId(undefined)
      setError(friendlyErrorMessage(failure))
    } finally {
      inFlight.current = false
      setSaving(false)
    }
  }

  const close = () => {
    if (!inFlight.current) {
      onClose()
    }
  }

  return (
    <Modal open title={exercise ? 'Edit custom exercise' : 'Create custom exercise'} onClose={close}>
      <form className="custom-exercise-form" onSubmit={submit}>
        {!exercise ? <p>Only you can see your custom exercises.</p> : null}
        <Input
          label="Name"
          name="name"
          required
          maxLength={100}
          defaultValue={exercise?.name ?? initialName?.slice(0, 100)}
        />
        <div className="custom-exercise-form__classification">
          <label className="field">
            <span className="field__label">Main muscle</span>
            <select
              className="field__control custom-exercise-form__control"
              name="muscle"
              required
              defaultValue={exercise?.mainMuscle ?? ''}
            >
              <option value="">Select muscle</option>
              {MUSCLE_GROUPS.map((group) => (
                <option key={group}>{group}</option>
              ))}
            </select>
          </label>
          <label className="field">
            <span className="field__label">Equipment</span>
            <select
              className="field__control custom-exercise-form__control"
              name="equipment"
              required
              defaultValue={exercise?.equipment ?? ''}
            >
              <option value="">Select equipment</option>
              {EQUIPMENT_OPTIONS.map((equipment) => (
                <option key={equipment}>{equipment}</option>
              ))}
            </select>
          </label>
        </div>
        <label className="field">
          <span className="field__label">
            Note <span className="field__optional">optional</span>
          </span>
          <textarea
            className="field__control custom-exercise-form__control"
            name="note"
            rows={2}
            maxLength={2000}
            placeholder="Add a setup cue or reminder"
            defaultValue={exercise?.note ?? ''}
          />
        </label>
        <Input
          label="YouTube link"
          name="video"
          type="url"
          optional
          maxLength={200}
          placeholder="https://www.youtube.com/watch?v=…"
          defaultValue={exercise?.youtubeLink ?? ''}
        />
        {error ? <p role="alert">{error}</p> : null}
        {archivedId ? (
          <div className="custom-exercise-form__restore" role="alert">
            <p>You archived an exercise with this name. Restore it with its history?</p>
            <Button variant="secondary" onClick={restore} disabled={saving}>
              Restore
            </Button>
          </div>
        ) : null}
        <div className="custom-exercise-actions">
          <Button variant="secondary" onClick={close} disabled={saving}>
            Cancel
          </Button>
          <Button type="submit" loading={saving}>
            {submitLabel}
          </Button>
        </div>
      </form>
    </Modal>
  )
}
