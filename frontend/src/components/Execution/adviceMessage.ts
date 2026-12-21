import type { WeightUnit } from '../../api/auth'
import { unitLabel } from '../../lib/weight'
import type { SetAdvice } from './setAdvice'

export function weightName(weight: string, unit: WeightUnit): string {
  return `${weight} ${unitLabel(unit).toLowerCase()}`
}

export function adviceMessage(advice: SetAdvice, repsMin: number, unit: WeightUnit): string {
  if (advice.kind === 'unrated') {
    return `Low confidence: set ${advice.setNumber} has no effort rating, so there is no load advice. Rate it to get some.`
  }
  if (advice.kind === 'blocked' && advice.sessionLimit) {
    const { direction, percent } = advice.sessionLimit
    return `Set ${advice.setNumber} says to go ${direction}, but you are already ${percent}% ${direction === 'lighter' ? 'below' : 'above'} your first set. No further change is suggested this session.`
  }
  if (advice.kind === 'blocked') {
    return `Set ${advice.setNumber} was too heavy for your target. A step down is too big at this weight.`
  }
  if (advice.kind === 'keep') {
    return `No change needed after set ${advice.setNumber}. Keep ${weightName(advice.performed, unit)}.`
  }
  const harder = advice.shortOfReps ? `fell short of ${repsMin} reps` : 'left fewer reps in reserve than your target'
  const cause = advice.kind === 'lighter' ? harder : 'felt easier than your target'
  return `Set ${advice.setNumber} ${cause}. Try ${weightName(advice.weight, unit)} for the remaining sets.`
}
