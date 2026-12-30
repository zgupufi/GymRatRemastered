import { WeightUnit } from '../../api/auth'
import { displayWeight } from '../../lib/weight'

const POUND_STEPS = [10, 5, 2.5, 1]

export function stepAmount(stepKg: number, unit: WeightUnit): number {
  if (unit !== WeightUnit.Pounds) {
    return stepKg
  }
  const shown = displayWeight(stepKg, unit)
  return POUND_STEPS.find((step) => step <= shown) ?? 1
}

export function stepUnit(unit: WeightUnit): string {
  return unit === WeightUnit.Pounds ? 'lb' : 'kg'
}

export function stepLabel(stepKg: number, unit: WeightUnit): string {
  return `${stepAmount(stepKg, unit)} ${stepUnit(unit)}`
}
