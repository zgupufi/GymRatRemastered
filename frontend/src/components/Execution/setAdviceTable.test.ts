import { describe, expect, it } from 'vitest'
import { WeightUnit } from '../../api/auth'
import type { ExerciseTarget } from '../../api/sessions'
import table from '../../test/setAdviceTable.json'
import { setAdvice } from './setAdvice'
import { emptyDraft } from './sets'

interface Logged {
  weight: number
  reps: number
  effort: number | null
}

interface Case extends Logged {
  rules: string
  step: number
  expected: object | null
  unit?: string
  bodyweight?: boolean
  targetWeight?: number
  before?: Logged[]
}

const KILOGRAMS_PER_POUND = 0.45359237

const cases: Case[] = table.cases

function done({ weight, reps, effort }: Logged) {
  return { weight: String(weight), reps: String(reps), effort, done: true }
}

describe('the shared set advice table', () => {
  it.each(cases)('$rules: $weight $unit x $reps rated $effort', (item) => {
    const { rules, weight, step, expected, bodyweight = false, before = [] } = item
    const unit = item.unit === 'lbs' ? WeightUnit.Pounds : WeightUnit.Kilograms
    const planned = item.targetWeight ?? weight
    const row = table.rules.find((entry) => entry.id === rules)!
    const target: ExerciseTarget = {
      order: 1,
      exerciseId: 'e1',
      sets: 3,
      repsMin: row.repsMin,
      repsMax: row.repsMax,
      weightKg: unit === WeightUnit.Pounds ? planned * KILOGRAMS_PER_POUND : planned,
      reps: row.asked,
      reason: 'AddRep',
      lastWeightKg: planned,
      lastReps: [row.asked],
      setAdjustment: {
        loadChangeKg: step * table.stepsPerAdjustment,
        lighterFromWeightKg: step * table.lighterFromSteps,
        earlySetCount: table.earlySetCount,
        targetRepsToFailure: row.targetRepsToFailure,
        maximumFittedRepsToFailure: table.maximumFittedRepsToFailure,
        maximumLoadDropFraction: table.maximumLoadDropFraction,
        maximumLoadRaiseFraction: table.maximumLoadRaiseFraction,
        maximumSessionChangeFraction: table.maximumSessionChangeFraction,
        repsMin: row.repsMin,
        triggers: row.triggers,
      },
    }
    const drafts = [...before.map(done), done(item), emptyDraft()]

    const advice = setAdvice(drafts, target, String(weight), unit, bodyweight)

    if (expected === null) {
      expect(advice).toBeNull()
    } else {
      expect(advice).toMatchObject(expected)
    }
  })
})
