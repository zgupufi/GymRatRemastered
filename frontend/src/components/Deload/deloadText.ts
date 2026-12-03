import type { WeightUnit } from '../../api/auth'
import type { ExerciseTarget } from '../../api/sessions'
import { displayWeight, unitLabel } from '../../lib/weight'
import { setCountLabel } from '../Execution/targetExplanation'

export type DeloadOffer = NonNullable<ExerciseTarget['deloadOffer']>

const OFFER_REASONS: Record<DeloadOffer['trigger'], string> = {
  StallAfterRelief: 'Progress is still flat after lighter training.',
  RepeatedDeclines: 'Your last two sessions went down while the effort stayed high.',
  DeclinesWithLowReadiness: 'Your last two sessions went down and you rated your readiness low today.',
}

export function offerReason(offer: DeloadOffer): string {
  return OFFER_REASONS[offer.trigger]
}

export function offerPrescription(offer: DeloadOffer, unit: WeightUnit): string {
  const base = `${setCountLabel(offer.sets)} × ${offer.reps}`
  if (typeof offer.weightKg !== 'number') {
    return base
  }
  return offer.weightKg === 0
    ? `${base} at bodyweight`
    : `${base} at ${displayWeight(offer.weightKg, unit)} ${unitLabel(unit).toLowerCase()}`
}
