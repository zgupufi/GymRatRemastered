import type { WeightUnit } from '../../api/auth'
import type { ExerciseTarget } from '../../api/sessions'
import { stepWeight, weightStep } from './setEntry'
import { earlySetLimit } from './targetExplanation'
import { isValidDraft, parseWeight, type SetDraft } from './sets'

type SetAdjustment = NonNullable<ExerciseTarget['setAdjustment']>

export type SetAdvice =
  | { kind: 'lighter' | 'heavier'; setNumber: number; weight: string; performed: string; shortOfReps: boolean }
  | { kind: 'keep'; setNumber: number; performed: string }
  | { kind: 'blocked'; setNumber: number; performed: string; differs: boolean }
  | { kind: 'unrated'; setNumber: number }

const EPLEY_REPS_DIVISOR = 30
const FLOAT_TOLERANCE = 1e-6

function oneRepMaxFactor(repsToFailure: number): number {
  return repsToFailure === 1 ? 1 : (EPLEY_REPS_DIVISOR + repsToFailure) / EPLEY_REPS_DIVISOR
}

function loadFactor(repsToFailure: number): number {
  return repsToFailure === 1 ? 1 : EPLEY_REPS_DIVISOR / (EPLEY_REPS_DIVISOR + repsToFailure)
}

function stepsToTarget(adjustment: SetAdjustment, draft: SetDraft, weight: number, step: number, direction: 1 | -1): number {
  const repsToFailure = Number(draft.reps) + (draft.effort ?? 0)
  if (draft.effort === null || repsToFailure < 1 || repsToFailure > adjustment.maximumFittedRepsToFailure) {
    return 1
  }
  const fitted = weight * oneRepMaxFactor(repsToFailure) * loadFactor(adjustment.targetRepsToFailure)
  const wanted = (direction * (fitted - weight)) / step
  const rounded = Math.ceil(Math.round(wanted * 1e6) / 1e6 - 0.5)
  const allowed = Math.floor((weight * adjustment.maximumLoadDropFraction) / step + FLOAT_TOLERANCE)
  return Math.max(1, Math.min(rounded, allowed))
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
  const maximumDropFraction = adjustment.loadChangeKg / adjustment.lighterFromWeightKg
  if (verdict === 'lighter' && step > performedWeight * maximumDropFraction) {
    return { kind: 'blocked', setNumber, performed, differs }
  }
  const direction = verdict === 'lighter' ? -1 : 1
  const weight = stepWeight(performed, direction, step * stepsToTarget(adjustment, source, performedWeight, step, direction), unit)
  const entered = drafts[next].weight
  if (weight === null || (entered !== '' && parseWeight(entered) === Number(weight))) {
    return null
  }
  return { kind: verdict, setNumber, weight, performed, shortOfReps: Number(source.reps) < target.repsMin }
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
