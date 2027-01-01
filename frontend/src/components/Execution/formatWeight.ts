import type { WeightUnit } from '../../api/auth'
import { displayWeight, unitLabel } from '../../lib/weight'

export function formatWeight(weightKg: number, unit: WeightUnit, bodyweight: boolean): string {
  const load = `${displayWeight(weightKg, unit)} ${unitLabel(unit).toLowerCase()}`
  if (weightKg === 0) {
    return 'Bodyweight'
  }
  return bodyweight ? `Bodyweight + ${load}` : load
}
