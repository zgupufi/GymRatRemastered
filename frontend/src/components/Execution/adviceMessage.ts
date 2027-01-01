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
    return `Another step would take you more than ${percent}% ${direction === 'lighter' ? 'below' : 'above'} your first set. Keep ${weightName(advice.performed, unit)} for the rest of this exercise.`
  }
  if (advice.kind === 'blocked' && advice.coarse) {
    return `Set ${advice.setNumber} was harder than your target, but one step down is too much here. Keep ${weightName(advice.performed, unit)} and stop with more reps left.`
  }
  if (advice.kind === 'blocked') {
    return `Set ${advice.setNumber} was too heavy for your target. A step down is too big at this weight.`
  }
  if (advice.kind === 'keep') {
    return `No change needed after set ${advice.setNumber}. Keep ${weightName(advice.performed, unit)}.`
  }
  const harder = advice.shortOfReps ? `fell short of ${repsMin} reps` : 'left fewer reps in reserve than your target'
  if (advice.kind === 'heavier' && advice.easierThanZone) {
    return `Set ${advice.setNumber} left 3 or more reps in reserve. Try ${weightName(advice.weight, unit)} x ${advice.reps} for the remaining sets.`
  }
  const cause = advice.kind === 'lighter' ? harder : 'went past your target'
  return `Set ${advice.setNumber} ${cause}. Try ${weightName(advice.weight, unit)} x ${advice.reps} for the remaining sets.`
}
