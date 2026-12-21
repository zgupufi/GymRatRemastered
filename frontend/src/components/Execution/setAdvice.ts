import type { WeightUnit } from '../../api/auth'
import type { ExerciseTarget } from '../../api/sessions'
import { displayWeight } from '../../lib/weight'
import { stepWeight, weightStep } from './setEntry'
import { earlySetLimit } from './targetExplanation'
import { isValidDraft, parseWeight, type SetDraft } from './sets'

type SetAdjustment = NonNullable<ExerciseTarget['setAdjustment']>

export type SetAdvice =
  | { kind: 'lighter' | 'heavier'; setNumber: number; weight: string; performed: string; shortOfReps: boolean }
  | { kind: 'keep'; setNumber: number; performed: string }
  | {
      kind: 'blocked'
      setNumber: number
      performed: string
      differs: boolean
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

function fittedSteps(adjustment: SetAdjustment, draft: SetDraft, weight: number, step: number): number | null {
  const repsToFailure = Number(draft.reps) + (draft.effort ?? 0)
  if (draft.effort === null || repsToFailure < 1 || repsToFailure > adjustment.maximumFittedRepsToFailure) {
    return null
  }
  const fitted = weight * oneRepMaxFactor(repsToFailure) * loadFactor(adjustment.targetRepsToFailure)
  return (fitted - weight) / step
}

function stepsToLower(adjustment: SetAdjustment, draft: SetDraft, weight: number, step: number): number {
  const fit = fittedSteps(adjustment, draft, weight, step)
  const wanted = fit === null ? 1 : Math.ceil(Math.round(-fit * 1e6) / 1e6 - 0.5)
  return Math.max(1, Math.min(wanted, wholeSteps((weight * adjustment.maximumLoadDropFraction) / step)))
}

function stepsToRaise(adjustment: SetAdjustment, draft: SetDraft, weight: number, step: number): number | null {
  const fit = fittedSteps(adjustment, draft, weight, step)
  if (fit === null || fit < 0.5 - FLOAT_TOLERANCE) {
    return null
  }
  const wanted = Math.ceil(Math.round(fit * 1e6) / 1e6 - 0.5)
  return Math.max(1, Math.min(wanted, wholeSteps((weight * adjustment.maximumLoadRaiseFraction) / step)))
}

function sessionAnchor(drafts: SetDraft[], target: ExerciseTarget, unit: WeightUnit): number {
  const first = drafts.find((draft) => draft.done)
  const lifted = first ? parseWeight(first.weight) : 0
  if (lifted > 0) {
    return lifted
  }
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
  const maximumDropFraction = adjustment.loadChangeKg / adjustment.lighterFromWeightKg
  if (verdict === 'lighter' && step > performedWeight * maximumDropFraction) {
    return { kind: 'blocked', setNumber, performed, differs }
  }
  const raises = verdict === 'heavier' ? stepsToRaise(adjustment, source, performedWeight, step) : null
  if (verdict === 'heavier' && raises === null) {
    return differs ? { kind: 'keep', setNumber, performed } : null
  }
  const direction = verdict === 'lighter' ? -1 : 1
  const anchor = sessionAnchor(drafts, target, unit)
  const room =
    anchor > 0
      ? wholeSteps(
          (direction === 1
            ? anchor * (1 + adjustment.maximumSessionChangeFraction) - performedWeight
            : performedWeight - anchor * (1 - adjustment.maximumSessionChangeFraction)) / step,
        )
      : Number.MAX_SAFE_INTEGER
  const bandIsNarrow = anchor * adjustment.maximumSessionChangeFraction < step
  const steps = Math.min(
    raises ?? stepsToLower(adjustment, source, performedWeight, step),
    bandIsNarrow ? Math.max(1, room) : room,
  )
  if (steps < 1) {
    const percent = Math.round(adjustment.maximumSessionChangeFraction * 100)
    return { kind: 'blocked', setNumber, performed, differs, sessionLimit: { direction: verdict, percent } }
  }
  const weight = stepWeight(performed, direction, step * steps, unit)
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
