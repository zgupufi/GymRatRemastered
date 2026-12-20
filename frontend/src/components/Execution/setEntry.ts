import { WeightUnit } from '../../api/auth'
import type { ExerciseTarget, SessionSet } from '../../api/sessions'
import { displayWeight, restoredWeight, toKilograms, unitLabel } from '../../lib/weight'
import { MAX_REPS, MAX_WEIGHT_KG, parseWeight, type SetDraft } from './sets'

const POUND_STEPS: Record<number, number> = { 1: 2.5, 1.25: 2.5, 2: 5, 2.5: 5, 5: 10 }

const WORKING_FRACTION = 0.6
const CARRY_CEILING = 1.5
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

export function suggestionFor(
  target: ExerciseTarget | undefined,
  last: SessionSet | undefined,
  unit: WeightUnit,
  bodyweight = false,
  earlierWeight = '',
  earlierIsFirst = true,
): SetSuggestion {
  if (target && target.weightKg !== null) {
    const targetWeight = displayWeight(target.weightKg, unit)
    const lifted = earlierWeight === '' ? NaN : parseWeight(earlierWeight)
    const carried =
      Number.isFinite(lifted) &&
      Math.abs(lifted - targetWeight) > WEIGHT_TOLERANCE &&
      lifted <= targetWeight * CARRY_CEILING &&
      (!earlierIsFirst || lifted >= targetWeight * WORKING_FRACTION)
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
