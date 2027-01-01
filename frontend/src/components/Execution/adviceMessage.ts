import type { WeightUnit } from '../../api/auth'
import { unitLabel } from '../../lib/weight'
import type { SetAdvice } from './setAdvice'

export function weightName(weight: string, unit: WeightUnit, bodyweight = false): string {
  const load = `${weight} ${unitLabel(unit).toLowerCase()}`
  if (!bodyweight) {
    return load
  }
  return Number(weight) === 0 ? 'no added weight' : `${load} added`
}

export function adviceMessage(advice: SetAdvice, repsMin: number, unit: WeightUnit, bodyweight = false): string {
  const name = (weight: string) => weightName(weight, unit, bodyweight)
  if (advice.kind === 'unrated') {
    return `Low confidence: set ${advice.setNumber} has no effort rating, so there is no load advice. Rate it to get some.`
  }
  if (advice.kind === 'blocked' && advice.sessionLimit) {
    const { direction, percent } = advice.sessionLimit
    return `Another step would take you more than ${percent}% ${direction === 'lighter' ? 'below' : 'above'} your first set. Keep ${name(advice.performed)} for the rest of this exercise.`
  }
  if (advice.kind === 'blocked' && advice.coarse) {
    return `Set ${advice.setNumber} was harder than your target, but one step down is too much here. Keep ${name(advice.performed)} and stop with more reps left.`
  }
  if (advice.kind === 'blocked') {
    return `Set ${advice.setNumber} was too heavy for your target. A step down is too big at this weight.`
  }
  if (advice.kind === 'keep') {
    return `No change needed after set ${advice.setNumber}. Keep ${name(advice.performed)}.`
  }
  const reps = advice.reps ? ` x ${advice.reps}` : ''
  const harder = advice.shortOfReps ? `fell short of ${repsMin} reps` : 'left fewer reps in reserve than your target'
  if (advice.kind === 'heavier' && advice.easierThanZone) {
    return `Set ${advice.setNumber} left 3 or more reps in reserve. Try ${name(advice.weight)}${reps} for the remaining sets.`
  }
  const cause = advice.kind === 'lighter' ? harder : 'went past your target'
  return `Set ${advice.setNumber} ${cause}. Try ${name(advice.weight)}${reps} for the remaining sets.`
}
