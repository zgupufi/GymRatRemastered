import type { WeightUnit } from '../../api/auth'
import { offerPrescription, offerReason, type DeloadOffer } from './deloadText'
import './Deload.css'

interface DeloadOfferCardProps {
  offer: DeloadOffer
  unit: WeightUnit
  busy: boolean
  onAccept: () => void
  onDecline: () => void
}

export function DeloadOfferCard({ offer, unit, busy, onAccept, onDecline }: DeloadOfferCardProps) {
  return (
    <div className="deload-offer">
      <h3>Take a deload week?</h3>
      <p>{offerReason(offer)}</p>
      <p>
        For one week: <strong>{offerPrescription(offer, unit)}</strong>, stopping with more reps left. Your saved
        workout does not change.
      </p>
      <div className="deload-actions">
        <button type="button" className="deload-actions__primary" disabled={busy} onClick={onAccept}>
          Start deload
        </button>
        <button type="button" disabled={busy} onClick={onDecline}>
          Not now
        </button>
      </div>
    </div>
  )
}
