import type { WeightUnit } from '../../api/auth'
import { weightName } from './adviceMessage'
import type { SetAdvice } from './setAdvice'

interface LoadAdviceProps {
  advice: SetAdvice
  message: string
  unit: WeightUnit
  bodyweight?: boolean
  onAnswer: (weight: string, reps?: string) => void
}

function tone(advice: SetAdvice): string {
  if (advice.kind === 'unrated' || advice.kind === 'blocked') {
    return ' load-advice--quiet'
  }
  return advice.kind === 'lighter' ? ' load-advice--lighter' : ''
}

export function LoadAdvice({ advice, message, unit, bodyweight = false, onAnswer }: LoadAdviceProps) {
  const action = (label: string, weight: string, primary: boolean, reps?: string) => (
    <button
      type="button"
      className={`load-advice__action${primary ? ' load-advice__action--primary' : ''}`}
      onClick={() => onAnswer(weight, reps)}
    >
      {label} {bodyweight && Number(weight) === 0 ? 'bodyweight' : weightName(weight, unit, bodyweight)}
    </button>
  )
  const actions = () => {
    if (advice.kind === 'unrated' || (advice.kind === 'blocked' && !advice.differs)) {
      return null
    }
    return (
      <div className="load-advice__actions">
        {advice.kind === 'blocked' ? action('Use', advice.performed, false) : null}
        {advice.kind === 'keep' ? action('Use', advice.performed, true) : null}
        {advice.kind === 'lighter' || advice.kind === 'heavier' ? (
          <>
            {action('Use', advice.weight, true, advice.reps)}
            {action('Keep', advice.performed, false)}
          </>
        ) : null}
      </div>
    )
  }

  return (
    <div className={`load-advice${tone(advice)}`} role="group" aria-label="Load advice">
      <p>{message}</p>
      {actions()}
    </div>
  )
}
