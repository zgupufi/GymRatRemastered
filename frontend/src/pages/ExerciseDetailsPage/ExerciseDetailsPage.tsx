import { useEffect, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { friendlyErrorMessage } from '../../api/errors'
import { archiveCustomExercise, getExercise, restoreCustomExercise, type Exercise } from '../../api/exercises'
import { AddToWorkoutModal } from '../../components/AddToWorkoutModal/AddToWorkoutModal'
import { CustomExerciseForm } from '../../components/CustomExerciseForm/CustomExerciseForm'
import { BackButton } from '../../components/ui/BackButton'
import { Button } from '../../components/ui/Button'
import { ButtonLink } from '../../components/ui/ButtonLink'
import { DifficultyChip } from '../../components/ui/DifficultyChip'
import { Modal } from '../../components/ui/Modal'
import { Spinner } from '../../components/ui/Spinner'
import { musclesLabel } from '../../lib/exerciseLabels'
import { youtubeEmbedUrl } from '../../lib/youtube'
import './ExerciseDetailsPage.css'

type State =
  | { status: 'loading' }
  | { status: 'missing' }
  | { status: 'error'; message: string }
  | { status: 'ready'; exercise: Exercise }

export function ExerciseDetailsPage() {
  const { id = '' } = useParams()
  return <ExerciseDetails key={id} id={id} />
}

function ExerciseDetails({ id }: { id: string }) {
  const navigate = useNavigate()
  const [state, setState] = useState<State>({ status: 'loading' })
  const [chooserOpen, setChooserOpen] = useState(false)
  const [editing, setEditing] = useState(false)
  const [archiveOpen, setArchiveOpen] = useState(false)
  const [archiving, setArchiving] = useState(false)
  const [restoring, setRestoring] = useState(false)
  const [restoreError, setRestoreError] = useState('')
  const [archiveError, setArchiveError] = useState('')

  useEffect(() => {
    const request = new AbortController()
    getExercise(id, request.signal)
      .then((exercise) => setState({ status: 'ready', exercise }))
      .catch((error: unknown) => {
        if (request.signal.aborted) {
          return
        }
        if (error instanceof ApiError && (error.status === 404 || error.status === 400)) {
          setState({ status: 'missing' })
        } else {
          setState({ status: 'error', message: friendlyErrorMessage(error) })
        }
      })
    return () => request.abort()
  }, [id])

  if (state.status === 'loading') {
    return (
      <main className="page">
        <BackButton fallback="/exercises" />
        <Spinner label="Loading exercise…" />
      </main>
    )
  }

  if (state.status !== 'ready') {
    return (
      <main className="page">
        <BackButton fallback="/exercises" />
        <header className="page__header exercise-details__missing">
          <h1>{state.status === 'missing' ? 'Exercise not found.' : 'Could not load exercise'}</h1>
          {state.status === 'error' ? <p role="alert">{state.message}</p> : null}
        </header>
      </main>
    )
  }

  const { exercise } = state
  const embedUrl = youtubeEmbedUrl(exercise.youtubeLink)
  const showVideo = Boolean(embedUrl) || !exercise.isCustom
  const secondary = musclesLabel(exercise.secondaryMuscles)
  const description = exercise.description?.trim()
  const execution = [exercise.execution, description].filter(Boolean).join(' ')

  const archive = async () => {
    setArchiving(true)
    setArchiveError('')
    try {
      await archiveCustomExercise(exercise.id)
      await navigate('/exercises', { replace: true })
    } catch (failure) {
      setArchiveError(friendlyErrorMessage(failure))
    } finally {
      setArchiving(false)
    }
  }

  const restore = async () => {
    setRestoring(true)
    setRestoreError('')
    try {
      await restoreCustomExercise(exercise.id)
      setState({ status: 'ready', exercise: { ...exercise, isArchived: false } })
    } catch (failure) {
      setRestoreError(friendlyErrorMessage(failure))
    } finally {
      setRestoring(false)
    }
  }

  return (
    <main className="page exercise-details">
      <BackButton fallback="/exercises" />
      <header className="exercise-details__header">
        <div>
          {exercise.isCustom ? (
            <p>{exercise.isArchived ? 'Archived' : 'Custom'}</p>
          ) : (
            <DifficultyChip difficulty={exercise.difficulty} />
          )}
          <h1>{exercise.name}</h1>
          <ButtonLink to={`/progress?exercise=${exercise.id}`} variant="secondary" size="sm">
            View progress
          </ButtonLink>
        </div>
        {exercise.isCustom && exercise.isArchived ? (
          <div className="custom-exercise-actions">
            <Button variant="secondary" loading={restoring} onClick={() => void restore()}>
              Restore
            </Button>
          </div>
        ) : null}
        {!exercise.isArchived ? (
          <div className="custom-exercise-actions">
            {exercise.isCustom ? (
              <>
                <Button variant="secondary" onClick={() => setEditing(true)}>
                  Edit
                </Button>
                <Button
                  variant="secondary"
                  onClick={() => {
                    setArchiveError('')
                    setArchiveOpen(true)
                  }}
                >
                  Archive
                </Button>
              </>
            ) : null}
            <Button size="lg" onClick={() => setChooserOpen(true)}>
              + Add to workout
            </Button>
          </div>
        ) : null}
      </header>

      {restoreError ? <p role="alert">{restoreError}</p> : null}

      <div className={showVideo ? 'exercise-details__body' : 'exercise-details__body exercise-details__body--single'}>
        {showVideo ? (
          <div className="exercise-details__video">
            {embedUrl ? (
              <iframe
                src={embedUrl}
                title={`${exercise.name} demo`}
                allow="accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture"
                allowFullScreen
                loading="lazy"
                referrerPolicy="strict-origin-when-cross-origin"
              />
            ) : (
              <p>Demo video unavailable</p>
            )}
          </div>
        ) : null}

        <div className="exercise-details__side">
          <div className="exercise-details__facts">
            <div className="exercise-details__fact">
              <span className="eyebrow">Main muscle</span>
              <strong>{exercise.mainMuscle}</strong>
            </div>
            {!exercise.isCustom ? (
              <div className="exercise-details__fact">
                <span className="eyebrow">Secondary</span>
                <strong>{secondary || '—'}</strong>
              </div>
            ) : null}
            <div
              className={
                exercise.isCustom ? 'exercise-details__fact' : 'exercise-details__fact exercise-details__fact--wide'
              }
            >
              <span className="eyebrow">Equipment</span>
              <strong>{exercise.equipment}</strong>
            </div>
          </div>

          {exercise.isCustom ? (
            exercise.note ? (
              <section className="exercise-details__how">
                <h2 className="eyebrow">Note</h2>
                <p className="exercise-details__note">{exercise.note}</p>
              </section>
            ) : null
          ) : (
            <section className="exercise-details__how" aria-labelledby="how-to-perform">
              <h2 id="how-to-perform" className="eyebrow">
                How to perform
              </h2>
              <ol className="exercise-details__steps">
                {exercise.setup ? (
                  <li>
                    <h3>Setup</h3>
                    <p>{exercise.setup}</p>
                  </li>
                ) : null}
                {execution ? (
                  <li>
                    <h3>Execution</h3>
                    <p>{execution}</p>
                  </li>
                ) : null}
              </ol>
            </section>
          )}
        </div>
      </div>

      <AddToWorkoutModal
        open={chooserOpen}
        exerciseId={exercise.id}
        exerciseName={exercise.name}
        onClose={() => setChooserOpen(false)}
      />
      {editing ? (
        <CustomExerciseForm
          exercise={exercise}
          submitLabel="Save changes"
          onClose={() => setEditing(false)}
          onSaved={(saved) => {
            setState({ status: 'ready', exercise: saved })
            setEditing(false)
          }}
        />
      ) : null}
      <Modal
        open={archiveOpen}
        title="Archive custom exercise?"
        onClose={() => {
          if (!archiving) setArchiveOpen(false)
        }}
      >
        <div className="custom-exercise-form">
          <p>
            “{exercise.name}” will disappear from the Library, workout picker, and coach search. Your logged sets and
            progress will stay available.
          </p>
          <p>You can still log it in workouts that already include it.</p>
          <p>You can restore it later from its page.</p>
          {archiveError ? <p role="alert">{archiveError}</p> : null}
          <div className="custom-exercise-actions">
            <Button variant="secondary" disabled={archiving} onClick={() => setArchiveOpen(false)}>
              Cancel
            </Button>
            <Button variant="danger" loading={archiving} onClick={() => void archive()}>
              Archive exercise
            </Button>
          </div>
        </div>
      </Modal>
    </main>
  )
}
