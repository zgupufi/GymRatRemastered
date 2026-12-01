import type { WeightUnit } from '../../api/auth'
import { unitLabel } from '../../lib/weight'
import type { SetAdvice } from './setAdvice'

interface LoadAdviceProps {
  advice: SetAdvice
  repsMin: number
  unit: WeightUnit
  onAnswer: (weight: string) => void
}

export function LoadAdvice({ advice, repsMin, unit, onAnswer }: LoadAdviceProps) {
  const named = (weight: string) => `${weight} ${unitLabel(unit).toLowerCase()}`
  const action = (label: string, weight: string, primary: boolean) => (
    <button
      type="button"
      className={`load-advice__action${primary ? ' load-advice__action--primary' : ''}`}
      onClick={() => onAnswer(weight)}
    >
      {label} {named(weight)}
    </button>
  )

  if (advice.kind === 'unrated') {
    return (
      <div className="load-advice load-advice--quiet" role="group" aria-label="Load advice">
        <p>
          Low confidence: set {advice.setNumber} has no effort rating, so there is no load advice. Rate it to get some.
        </p>
      </div>
    )
  }
  if (advice.kind === 'blocked') {
    return (
      <div className="load-advice load-advice--quiet" role="group" aria-label="Load advice">
        <p>Set {advice.setNumber} was too heavy for your target. A step down is too big at this weight.</p>
        {advice.differs ? <div className="load-advice__actions">{action('Use', advice.performed, false)}</div> : null}
      </div>
    )
  }
  if (advice.kind === 'keep') {
    return (
      <div className="load-advice" role="group" aria-label="Load advice">
        <p>
          No change needed after set {advice.setNumber}. Keep {named(advice.performed)}.
        </p>
        <div className="load-advice__actions">{action('Use', advice.performed, true)}</div>
      </div>
    )
  }
  const harder = advice.shortOfReps ? `fell short of ${repsMin} reps` : 'felt harder than your target'
  const cause = advice.kind === 'lighter' ? harder : 'felt easier than your target'
  return (
    <div className={`load-advice load-advice--${advice.kind}`} role="group" aria-label="Load advice">
      <p>
        Set {advice.setNumber} {cause}. Try {named(advice.weight)} for the remaining sets.
      </p>
      <div className="load-advice__actions">
        {action('Use', advice.weight, true)}
        {action('Keep', advice.performed, false)}
      </div>
    </div>
  )
}
