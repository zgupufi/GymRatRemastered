import { describe, expect, it } from 'vitest'
import { WeightUnit } from '../../api/auth'
import type { ExerciseTarget } from '../../api/sessions'
import table from '../../test/setAdviceTable.json'
import { setAdvice } from './setAdvice'
import { emptyDraft } from './sets'

describe('the shared set advice table', () => {
  it.each(table.cases)(
    '$rules: $weight kg x $reps rated $effort',
    ({ rules, weight, step, reps, effort, expected }) => {
      const row = table.rules.find((item) => item.id === rules)!
      const target: ExerciseTarget = {
        order: 1,
        exerciseId: 'e1',
        sets: 3,
        repsMin: row.repsMin,
        repsMax: row.repsMax,
        weightKg: weight,
        reps: row.asked,
        reason: 'AddRep',
        lastWeightKg: weight,
        lastReps: [row.asked],
        setAdjustment: {
          loadChangeKg: step,
          lighterFromWeightKg: step * 4,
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
      const done = { weight: String(weight), reps: String(reps), effort, done: true }

      const advice = setAdvice([done, emptyDraft()], target, String(weight), WeightUnit.Kilograms)

      if (expected === null) {
        expect(advice).toBeNull()
      } else {
        expect(advice).toMatchObject(expected)
      }
    },
  )
})
