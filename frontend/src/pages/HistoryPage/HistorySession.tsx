import { useEffect, useRef, useState } from 'react'
import type { WeightUnit } from '../../api/auth'
import { deleteSession, getSessionDetail, type SessionDetail, type SessionSummary } from '../../api/sessionHistory'
import { Button } from '../../components/ui/Button'
import { Modal } from '../../components/ui/Modal'
import { useToast } from '../../components/ui/ToastContext'
import { restoredWeight, unitLabel } from '../../lib/weight'
import { HistoryEditor } from './HistoryEditor'
import { detailDateLabel, sessionDate } from './historyDates'

interface HistorySessionProps {
  entry: SessionSummary
  unit: WeightUnit
  onClose: () => void
  onDelete: () => void
}

function SessionSets({ exercises, unit }: { exercises: SessionDetail['exercises']; unit: WeightUnit }) {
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
            const weight = restoredWeight(set.weightKg, unit)
            return (
              <tr key={set.setNumber}>
                <th scope="row">{set.setNumber}</th>
                <td>{set.reps}</td>
                <td>{weight}</td>
                <td>{set.repsInReserve ?? '—'}</td>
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
  const [editorDirty, setEditorDirty] = useState(false)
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
      dirty={mode === 'edit' && editorDirty}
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
            <SessionSets exercises={detail.exercises} unit={unit} />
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
          <HistoryEditor
            sessionId={id}
            detail={detail}
            unit={unit}
            onCancel={() => show('view')}
            onDirtyChange={setEditorDirty}
            onDetail={setDetail}
            onSaved={(fresh) => {
              setDetail(fresh)
              show('view')
              showToast('success', 'Session updated.')
            }}
            onChangedElsewhere={(fresh, someSaved) => {
              setDetail(fresh)
              show('view')
              setError(
                `This workout was changed on another device.${someSaved ? ' Some of your changes may already be saved.' : ''} Please check the sets.`,
              )
            }}
          />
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
