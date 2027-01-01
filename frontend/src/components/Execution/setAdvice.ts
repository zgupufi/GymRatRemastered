import type { WeightUnit } from '../../api/auth'
import type { ExerciseTarget } from '../../api/sessions'
import { displayWeight } from '../../lib/weight'
import { stepWeight, weightStep } from './setEntry'
import { earlySetLimit } from './targetExplanation'
import { isValidDraft, parseWeight, type SetDraft } from './sets'

type SetAdjustment = NonNullable<ExerciseTarget['setAdjustment']>

export type SetAdvice =
  | {
      kind: 'lighter' | 'heavier'
      setNumber: number
      weight: string
      performed: string
      shortOfReps: boolean
      easierThanZone: boolean
    }
  | { kind: 'keep'; setNumber: number; performed: string }
  | {
      kind: 'blocked'
      setNumber: number
      performed: string
      differs: boolean
      coarse?: boolean
      sessionLimit?: { direction: 'lighter' | 'heavier'; percent: number }
    }
  | { kind: 'unrated'; setNumber: number }

const EPLEY_REPS_DIVISOR = 30
const FLOAT_TOLERANCE = 1e-6

function oneRepMaxFactor(repsToFailure: number): number {
  return repsToFailure === 1 ? 1 : (EPLEY_REPS_DIVISOR + repsToFailure) / EPLEY_REPS_DIVISOR
}

function loadFactor(repsToFailure: number): number {
  return repsToFailure === 1 ? 1 : EPLEY_REPS_DIVISOR / (EPLEY_REPS_DIVISOR + repsToFailure)
}

function wholeSteps(value: number): number {
  return Math.floor(value + FLOAT_TOLERANCE)
}

function fitInSteps(adjustment: SetAdjustment, draft: SetDraft, weight: number, step: number): number {
  const repsToFailure = Number(draft.reps) + (draft.effort ?? 0)
  const fitted = weight * oneRepMaxFactor(repsToFailure) * loadFactor(adjustment.targetRepsToFailure)
  return (fitted - weight) / step
}

function roundHalfDown(value: number): number {
  return Math.ceil(Math.round(value * 1e6) / 1e6 - 0.5)
}

function firstWorkingWeight(drafts: SetDraft[], target: ExerciseTarget, unit: WeightUnit): number {
  const first = drafts.find((draft) => draft.done)
  const lifted = first ? parseWeight(first.weight) : 0
  if (lifted > 0) {
    return lifted
  }
  return target.weightKg !== null && target.weightKg > 0 ? displayWeight(target.weightKg, unit) : 0
}

function targetWeight(target: ExerciseTarget, unit: WeightUnit): number {
  return target.weightKg !== null && target.weightKg > 0 ? displayWeight(target.weightKg, unit) : 0
}

function verdictFor(adjustment: SetAdjustment, draft: SetDraft): 'lighter' | 'heavier' | 'keep' | null {
  const trigger = adjustment.triggers.find((item) => item.repsInReserve === draft.effort)
  if (!trigger) {
    return null
  }
  const reps = Number(draft.reps)
  if (trigger.lighterUpToReps !== null && reps <= trigger.lighterUpToReps) {
    return 'lighter'
  }
  return trigger.heavierFromReps !== null && reps >= trigger.heavierFromReps ? 'heavier' : 'keep'
}

export function setAdvice(
  drafts: SetDraft[],
  target: ExerciseTarget | undefined,
  nextWeight: string,
  unit: WeightUnit,
): SetAdvice | null {
  const next = drafts.findIndex((draft) => !draft.done)
  const source = drafts[next - 1]
  const adjustment = target?.setAdjustment
  if (!target || !adjustment || !source || source.adviceAnswered || !isValidDraft(source, unit)) {
    return null
  }
  const performedWeight = parseWeight(source.weight)
  if (performedWeight === 0) {
    return null
  }
  const setNumber = next
  if (source.effort === null) {
    return { kind: 'unrated', setNumber }
  }
  const verdict = verdictFor(adjustment, source)
  if (verdict === null) {
    return null
  }
  const performed = String(performedWeight)
  const differs = nextWeight === '' || parseWeight(nextWeight) !== performedWeight
  if (verdict === 'keep') {
    return differs ? { kind: 'keep', setNumber, performed } : null
  }
  const step = weightStep(adjustment.loadChangeKg, unit)
  const reps = Number(source.reps)
  const fit = fitInSteps(adjustment, source, performedWeight, step)
  const coarse = step > performedWeight * adjustment.maximumLoadDropFraction
  const fitsOnlyOneStep = reps > adjustment.maximumFittedRepsToFailure
  const maximumDropFraction = adjustment.loadChangeKg / adjustment.lighterFromWeightKg
  let steps: number
  if (verdict === 'lighter') {
    if (step > performedWeight * maximumDropFraction) {
      return { kind: 'blocked', setNumber, performed, differs }
    }
    if (coarse && -fit < 0.5 - FLOAT_TOLERANCE) {
      return { kind: 'blocked', setNumber, performed, differs, coarse: true }
    }
    steps = fitsOnlyOneStep
      ? 1
      : Math.max(
          1,
          Math.min(roundHalfDown(-fit), wholeSteps((performedWeight * adjustment.maximumLoadDropFraction) / step)),
        )
  } else {
    if (fit < (coarse ? 1 : 0.5) - FLOAT_TOLERANCE) {
      return differs ? { kind: 'keep', setNumber, performed } : null
    }
    steps = fitsOnlyOneStep
      ? 1
      : Math.max(
          1,
          Math.min(roundHalfDown(fit), wholeSteps((performedWeight * adjustment.maximumLoadRaiseFraction) / step)),
        )
  }
  const direction = verdict === 'lighter' ? -1 : 1
  const first = firstWorkingWeight(drafts, target, unit)
  const reference = direction === 1 ? Math.max(first, targetWeight(target, unit)) : first
  if (reference > 0) {
    const allowed = Math.max(reference * adjustment.maximumSessionChangeFraction, step)
    const room = wholeSteps(
      (direction === 1 ? reference + allowed - performedWeight : performedWeight - (reference - allowed)) / step,
    )
    steps = Math.min(steps, room)
  }
  if (steps < 1) {
    const percent = Math.round(adjustment.maximumSessionChangeFraction * 100)
    return { kind: 'blocked', setNumber, performed, differs, sessionLimit: { direction: verdict, percent } }
  }
  const weight = stepWeight(performed, direction, step * steps, unit)
  const entered = drafts[next].weight
  if (weight === null || (entered !== '' && parseWeight(entered) === Number(weight))) {
    return null
  }
  return {
    kind: verdict,
    setNumber,
    weight,
    performed,
    shortOfReps: reps < target.repsMin,
    easierThanZone: source.effort === 3 && adjustment.targetRepsToFailure - target.repsMin < 3,
  }
}

export function earlyLimitSet(drafts: SetDraft[], target: ExerciseTarget | undefined): number | null {
  const adjustment = target?.setAdjustment
  if (!adjustment) {
    return null
  }
  const index = drafts.slice(0, earlySetLimit(target, adjustment.earlySetCount, drafts.length)).findIndex((draft) => {
    const trigger = adjustment.triggers.find((item) => item.repsInReserve === draft.effort)
    return draft.done && trigger?.flagsEarlyLimit === true && verdictFor(adjustment, draft) === 'lighter'
  })
  return index === -1 ? null : index + 1
}
