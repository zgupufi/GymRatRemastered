import { WeightUnit } from '../../api/auth'
import type { ExerciseTarget, SessionSet } from '../../api/sessions'
import { displayWeight, restoredWeight, toKilograms, unitLabel } from '../../lib/weight'
import { MAX_REPS, MAX_WEIGHT_KG, parseWeight, type SetDraft } from './sets'

const POUND_STEPS: Record<number, number> = { 1: 2.5, 1.25: 2.5, 2: 5, 2.5: 5, 5: 10 }

const WARMUP_FRACTION = 0.7
const RAMP_FRACTION = 0.9
const CARRY_CEILING = 1.5
const CARRY_ALLOWANCE_KG = 20
const WEIGHT_TOLERANCE = 0.01

export interface SetSuggestion {
  weight: string
  reps: string
  source: string | null
}

export interface SetValues {
  weight: string
  reps: string
}

export function plannedWeight(target: ExerciseTarget | undefined, unit: WeightUnit): number {
  return target && target.weightKg !== null && target.weightKg > 0 ? displayWeight(target.weightKg, unit) : 0
}

export function warmupSets(
  drafts: SetDraft[],
  target: ExerciseTarget | undefined,
  unit: WeightUnit,
  bodyweight = false,
): boolean[] {
  const done = drafts.filter((draft) => draft.done)
  if (target?.isAssisted) {
    return drafts.map(() => false)
  }
  const reference =
    target && target.weightKg !== null
      ? plannedWeight(target, unit)
      : Math.max(0, ...done.map((draft) => parseWeight(draft.weight)))
  let previous: number | null = null
  let working = false
  let ramping = false
  return drafts.map((draft) => {
    if (!draft.done) {
      return false
    }
    const weight = parseWeight(draft.weight)
    const heavier = previous === null || weight > previous
    const limit = reference * (ramping ? RAMP_FRACTION : WARMUP_FRACTION)
    const warmup =
      !working && heavier && weight < limit && draft.effort !== 0 && draft.effort !== 1 && !(bodyweight && weight > 0)
    ramping = warmup
    working ||= !warmup
    previous = weight
    return warmup
  })
}

export function earlierWeightFor(drafts: SetDraft[], index: number, warmups: boolean[]): string | undefined {
  const earlier = drafts[index - 1]
  return earlier?.done && !warmups[index - 1] ? earlier.weight : undefined
}

export function suggestionFor(
  target: ExerciseTarget | undefined,
  last: SessionSet | undefined,
  unit: WeightUnit,
  bodyweight = false,
  earlierWeight = '',
  heaviestPreviousKg = 0,
): SetSuggestion {
  if (target && target.weightKg !== null) {
    const targetWeight = displayWeight(target.weightKg, unit)
    const lifted = earlierWeight === '' ? NaN : parseWeight(earlierWeight)
    const ceiling =
      targetWeight > 0
        ? targetWeight * CARRY_CEILING
        : displayWeight(Math.max(CARRY_ALLOWANCE_KG, heaviestPreviousKg * CARRY_CEILING), unit)
    const carried = Number.isFinite(lifted) && Math.abs(lifted - targetWeight) > WEIGHT_TOLERANCE && lifted <= ceiling
    return {
      weight: carried ? earlierWeight : String(targetWeight),
      reps: String(target.reps),
      source: carried ? 'Last set' : "Today's target",
    }
  }
  if (last) {
    return { weight: String(restoredWeight(last.weightKg, unit)), reps: String(last.reps), source: 'Last time' }
  }
  return {
    weight: earlierWeight || (bodyweight ? '0' : ''),
    reps: target ? String(target.reps) : '',
    source: target?.reason === 'NoHistory' ? 'First time' : null,
  }
}

export function resolveValues(draft: SetDraft, suggestion: SetSuggestion): SetValues {
  return { weight: draft.weight || suggestion.weight, reps: draft.reps || suggestion.reps }
}

export function weightStep(stepKg: number, unit: WeightUnit): number {
  return unit === WeightUnit.Pounds ? (POUND_STEPS[stepKg] ?? displayWeight(stepKg, unit)) : stepKg
}

export function stepWeight(value: string, direction: 1 | -1, step: number, unit: WeightUnit): string | null {
  const parsed = parseWeight(value)
  const current = Number.isFinite(parsed) ? parsed : 0
  if (direction === -1 && current <= 0) {
    return null
  }
  const next = Math.max(0, Math.round((current + direction * step) * 100) / 100)
  return toKilograms(next, unit) > MAX_WEIGHT_KG ? null : String(next)
}

export function stepReps(value: string, direction: 1 | -1): string | null {
  const next = Math.trunc(Number(value)) + direction
  return next >= 1 && next <= MAX_REPS ? String(next) : null
}

export function logLabel(values: SetValues, valid: boolean, unit: WeightUnit, bodyweight = false): string {
  if (values.weight === '' && values.reps === '') {
    return 'Enter weight and reps to log'
  }
  if (values.weight === '') {
    return 'Enter a weight to log'
  }
  if (values.reps === '') {
    return 'Enter reps to log'
  }
  if (!valid) {
    return 'Check the weight and reps'
  }
  const weight = parseWeight(values.weight)
  const load = `${weight} ${unitLabel(unit).toLowerCase()}`
  const shown = weight === 0 ? 'bodyweight' : bodyweight ? `bodyweight + ${load}` : load
  return `Log ${shown} × ${Number(values.reps)}`
}
