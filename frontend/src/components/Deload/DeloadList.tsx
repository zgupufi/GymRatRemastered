import { useEffect, useState } from 'react'
import { endDeload, getDeloads, type Deload } from '../../api/deloads'
import { formatEndTime } from '../../lib/endTime'
import { useToast } from '../ui/ToastContext'
import { EndDeloadModal } from './EndDeloadModal'
import './Deload.css'

export function DeloadList({ onEnded }: { onEnded: () => void }) {
  const { showToast } = useToast()
  const [deloads, setDeloads] = useState<Deload[]>([])
  const [ending, setEnding] = useState<Deload | null>(null)
  const [busy, setBusy] = useState(false)
  const [reloadKey, setReloadKey] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    getDeloads(controller.signal)
      .then((page) => setDeloads(page.items))
      .catch(() => undefined)
    return () => controller.abort()
  }, [reloadKey])

  const confirm = async (deload: Deload) => {
    setBusy(true)
    try {
      await endDeload(deload.id)
      setDeloads((current) => current.filter((item) => item.id !== deload.id))
      onEnded()
    } catch {
      showToast('error', 'Could not end the deload. Try again.')
      setReloadKey((key) => key + 1)
    } finally {
      setBusy(false)
      setEnding(null)
    }
  }

  return (
    <>
      {deloads.length > 0 ? (
        <section className="deload-list" aria-labelledby="deload-list-title">
          <h2 id="deload-list-title">Deload</h2>
          <ul>
            {deloads.map((deload) => (
              <li key={deload.id}>
                <div>
                  <strong>{deload.exerciseName}</strong>
                  <small>
                    {deload.endsAt ? `Until ${formatEndTime(deload.endsAt)}` : 'Starts with your next session'}
                  </small>
                </div>
                <button
                  type="button"
                  aria-label={`End deload for ${deload.exerciseName}`}
                  onClick={() => setEnding(deload)}
                >
                  End
                </button>
              </li>
            ))}
          </ul>
        </section>
      ) : null}
      <EndDeloadModal
        exerciseName={ending?.exerciseName ?? null}
        busy={busy}
        onClose={() => setEnding(null)}
        onConfirm={() => {
          if (ending) {
            void confirm(ending)
          }
        }}
      />
    </>
  )
}
