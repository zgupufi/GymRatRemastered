import { Button } from '../ui/Button'
import { Modal } from '../ui/Modal'
import './Deload.css'

interface EndDeloadModalProps {
  exerciseName: string | null
  busy: boolean
  onClose: () => void
  onConfirm: () => void
}

export function EndDeloadModal({ exerciseName, busy, onClose, onConfirm }: EndDeloadModalProps) {
  return (
    <Modal open={exerciseName !== null} title="End the deload?" onClose={onClose}>
      <p className="deload-modal__text">Your next targets for {exerciseName} go back to normal.</p>
      <div className="deload-modal__actions">
        <Button size="lg" fullWidth onClick={onClose}>
          Keep deloading
        </Button>
        <Button variant="secondary" size="lg" fullWidth loading={busy} onClick={onConfirm}>
          End deload
        </Button>
      </div>
    </Modal>
  )
}
