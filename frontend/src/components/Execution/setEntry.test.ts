import { describe, expect, it } from 'vitest'
import { WeightUnit } from '../../api/auth'
import type { ExerciseTarget } from '../../api/sessions'
import { displayWeight } from '../../lib/weight'
import {
  earlierWeightFor,
  logLabel,
  resolveValues,
  stepReps,
  stepWeight,
  suggestionFor,
  warmupSets,
  weightStep,
} from './setEntry'
import { emptyDraft, toEntries, type SetDraft } from './sets'

const target: ExerciseTarget = {
  order: 1,
  exerciseId: 'e1',
  sets: 3,
  repsMin: 8,
  repsMax: 12,
  weightKg: 62.5,
  reps: 8,
  reason: 'IncreaseWeight',
  lastWeightKg: 60,
  lastReps: [12],
}

const last = { setNumber: 1, reps: 10, weightKg: 60 }

describe('suggestionFor', () => {
  it("prefers today's target over last time", () => {
    expect(suggestionFor(target, last, WeightUnit.Kilograms)).toEqual({
      weight: '62.5',
      reps: '8',
      source: "Today's target",
    })
  })

  it('falls back to last time when the target has no weight', () => {
    expect(suggestionFor({ ...target, weightKg: null }, last, WeightUnit.Kilograms)).toEqual({
      weight: '60',
      reps: '10',
      source: 'Last time',
    })
  })

  it('suggests only reps the first time', () => {
    expect(suggestionFor({ ...target, weightKg: null, reason: 'NoHistory' }, undefined, WeightUnit.Kilograms)).toEqual({
      weight: '',
      reps: '8',
      source: 'First time',
    })
  })

  it('suggests bodyweight the first time on a bodyweight exercise', () => {
    expect(
      suggestionFor({ ...target, weightKg: null, reason: 'NoHistory' }, undefined, WeightUnit.Kilograms, true),
    ).toEqual({ weight: '0', reps: '8', source: 'First time' })
  })

  it('suggests bodyweight without a target or history on a bodyweight exercise', () => {
    expect(suggestionFor(undefined, undefined, WeightUnit.Kilograms, true)).toEqual({
      weight: '0',
      reps: '',
      source: null,
    })
  })

  it('keeps the added weight from last time on a bodyweight exercise', () => {
    expect(suggestionFor(undefined, { ...last, weightKg: 10 }, WeightUnit.Kilograms, true).weight).toBe('10')
  })

  it('logs an empty bodyweight set at zero kilograms', () => {
    const values = resolveValues(emptyDraft(), suggestionFor(undefined, undefined, WeightUnit.Kilograms, true))

    expect(toEntries([{ ...emptyDraft(), ...values, reps: '8', done: true }], WeightUnit.Kilograms)).toEqual([
      { reps: 8, weightKg: 0 },
    ])
  })

  it('carries the earlier set weight the first time', () => {
    expect(
      suggestionFor({ ...target, weightKg: null, reason: 'NoHistory' }, undefined, WeightUnit.Kilograms, false, '110'),
    ).toEqual({ weight: '110', reps: '8', source: 'First time' })
  })

  it('prefills the weight just lifted when it differs from the target', () => {
    expect(suggestionFor(target, undefined, WeightUnit.Kilograms, false, '55')).toEqual({
      weight: '55',
      reps: '8',
      source: 'Last set',
    })
    expect(suggestionFor(target, undefined, WeightUnit.Kilograms, false, '90').weight).toBe('90')
  })

  it('keeps the target label when the earlier set matched the target', () => {
    expect(suggestionFor(target, undefined, WeightUnit.Kilograms, false, '62.5')).toEqual({
      weight: '62.5',
      reps: '8',
      source: "Today's target",
    })
  })

  it('ignores a carried weight far above the target', () => {
    expect(suggestionFor(target, undefined, WeightUnit.Kilograms, false, '625').weight).toBe('62.5')
  })

  it('treats a pound weight within rounding of the target as the target', () => {
    const rounded = String(displayWeight(62.5, WeightUnit.Pounds) + 0.004)
    expect(suggestionFor(target, undefined, WeightUnit.Pounds, false, rounded).source).toBe("Today's target")
  })

  it('falls back to the target without an earlier set weight', () => {
    expect(suggestionFor(target, undefined, WeightUnit.Kilograms, false, '').weight).toBe('62.5')
    expect(suggestionFor(target, undefined, WeightUnit.Kilograms).weight).toBe('62.5')
  })

  it('compares pounds in the displayed unit', () => {
    const pounds = suggestionFor(
      target,
      undefined,
      WeightUnit.Pounds,
      false,
      String(displayWeight(62.5, WeightUnit.Pounds)),
    )
    expect(pounds.source).toBe("Today's target")
    expect(suggestionFor(target, undefined, WeightUnit.Pounds, false, '120').weight).toBe('120')
  })

  it('prefers last time over the earlier set weight', () => {
    expect(suggestionFor(undefined, last, WeightUnit.Kilograms, false, '110').weight).toBe('60')
  })

  it('carries added weight from the earlier set on a bodyweight exercise', () => {
    expect(suggestionFor(undefined, undefined, WeightUnit.Kilograms, true, '10').weight).toBe('10')
  })

  it('suggests nothing without a target or history', () => {
    expect(suggestionFor(undefined, undefined, WeightUnit.Kilograms)).toEqual({ weight: '', reps: '', source: null })
  })

  it.each([
    [WeightUnit.Kilograms, 61.23],
    [WeightUnit.Pounds, 99.75],
  ])('keeps the stored weight when last time is accepted in unit %s', (unit, weightKg) => {
    const values = resolveValues(emptyDraft(), suggestionFor(undefined, { ...last, weightKg }, unit))

    expect(toEntries([{ ...emptyDraft(), ...values, done: true }], unit)[0].weightKg).toBe(weightKg)
  })
})

describe('resolveValues', () => {
  it('fills only the empty fields from the suggestion', () => {
    const suggestion = suggestionFor(target, last, WeightUnit.Kilograms)

    expect(resolveValues({ ...emptyDraft(), weight: '65' }, suggestion)).toEqual({ weight: '65', reps: '8' })
  })
})

describe('weightStep', () => {
  it.each([1, 1.25, 2, 2.5, 5])('keeps %s in kilograms', (step) => {
    expect(weightStep(step, WeightUnit.Kilograms)).toBe(step)
  })

  it.each([
    [1, 2.5],
    [1.25, 2.5],
    [2, 5],
    [2.5, 5],
    [5, 10],
    [10, 22],
  ])('turns a %s kg step into %s lb', (step, pounds) => {
    expect(weightStep(step, WeightUnit.Pounds)).toBe(pounds)
  })
})

describe('stepWeight', () => {
  it.each([
    ['62.5', 1, '65'],
    ['62,5', -1, '60'],
    ['1', -1, '0'],
    ['', 1, '2.5'],
    ['.', 1, '2.5'],
    ['0.1', 1, '2.6'],
  ] as const)('steps %s in direction %s to %s', (value, direction, expected) => {
    expect(stepWeight(value, direction, 2.5, WeightUnit.Kilograms)).toBe(expected)
  })

  it('stops at zero and at the maximum weight', () => {
    expect(stepWeight('0', -1, 2.5, WeightUnit.Kilograms)).toBeNull()
    expect(stepWeight('', -1, 2.5, WeightUnit.Kilograms)).toBeNull()
    expect(stepWeight('2000', 1, 2.5, WeightUnit.Kilograms)).toBeNull()
  })
})

describe('stepReps', () => {
  it('moves by one inside the allowed range', () => {
    expect(stepReps('8', 1)).toBe('9')
    expect(stepReps('8', -1)).toBe('7')
    expect(stepReps('', 1)).toBe('1')
    expect(stepReps('1', -1)).toBeNull()
    expect(stepReps('', -1)).toBeNull()
    expect(stepReps('1000', 1)).toBeNull()
  })
})

describe('logLabel', () => {
  it.each([
    [{ weight: '', reps: '' }, false, 'Enter weight and reps to log'],
    [{ weight: '', reps: '8' }, false, 'Enter a weight to log'],
    [{ weight: '60', reps: '' }, false, 'Enter reps to log'],
    [{ weight: '60', reps: '0' }, false, 'Check the weight and reps'],
    [{ weight: '0', reps: '8' }, true, 'Log bodyweight × 8'],
    [{ weight: '62.50', reps: '08' }, true, 'Log 62.5 kg × 8'],
  ])('describes %o', (values, valid, expected) => {
    expect(logLabel(values, valid, WeightUnit.Kilograms)).toBe(expected)
  })

  it.each([
    [{ weight: '0', reps: '8' }, 'Log bodyweight × 8'],
    [{ weight: '10', reps: '9' }, 'Log bodyweight + 10 kg × 9'],
  ])('describes %o on a bodyweight exercise', (values, expected) => {
    expect(logLabel(values, true, WeightUnit.Kilograms, true)).toBe(expected)
  })
})

describe('warmupSets', () => {
  const heavy: ExerciseTarget = { ...target, weightKg: 100 }
  const done = (weight: string): SetDraft => ({ weight, reps: '5', effort: 3, done: true })
  const flags = (weights: string[], against: ExerciseTarget | undefined = heavy) =>
    warmupSets([...weights.map(done), emptyDraft()], against, WeightUnit.Kilograms)

  it.each([
    [['40'], [true, false]],
    [
      ['40', '50', '60', '100'],
      [true, true, true, false, false],
    ],
    [
      ['40', '40'],
      [true, false, false],
    ],
    [
      ['100', '40'],
      [false, false, false],
    ],
    [['70'], [false, false]],
    [
      ['40', '60', '80', '100'],
      [true, true, true, false, false],
    ],
    [
      ['40', '90'],
      [true, false, false],
    ],
  ])('marks the light sets before the first working set of %j', (weights, expected) => {
    expect(flags(weights)).toEqual(expected)
  })

  it.each([0, 1])('counts a light set rated %i as working', (effort) => {
    const drafts: SetDraft[] = [{ weight: '40', reps: '3', effort, done: true }, emptyDraft()]

    expect(warmupSets(drafts, heavy, WeightUnit.Kilograms)).toEqual([false, false])
    expect(warmupSets([done('40'), { ...done('80'), effort }, emptyDraft()], heavy, WeightUnit.Kilograms)).toEqual([
      true,
      false,
      false,
    ])
  })

  it('compares with the heaviest set when the target has no weight', () => {
    expect(flags(['20', '60'], { ...target, weightKg: null })).toEqual([true, false, false])
    expect(flags(['20'], { ...target, weightKg: null })).toEqual([false, false])
  })

  it('shows the target after a warm-up and carries a working set', () => {
    const drafts = [done('40'), emptyDraft()]
    const warmups = warmupSets(drafts, heavy, WeightUnit.Kilograms)

    expect(earlierWeightFor(drafts, 1, warmups)).toBeUndefined()
    expect(earlierWeightFor([done('95'), emptyDraft()], 1, [false, false])).toBe('95')
  })
})

describe('weight added to a bodyweight exercise', () => {
  const plain = { ...target, weightKg: 0 }

  it('carries the added weight to the next set', () => {
    expect(suggestionFor(plain, undefined, WeightUnit.Kilograms, true, '10')).toMatchObject({
      weight: '10',
      source: 'Last set',
    })
  })

  it('does not carry a typing mistake far above the added weight', () => {
    expect(suggestionFor(plain, undefined, WeightUnit.Kilograms, true, '100')).toMatchObject({
      weight: '0',
      source: "Today's target",
    })
    expect(suggestionFor(plain, undefined, WeightUnit.Kilograms, true, '20').weight).toBe('20')
    expect(suggestionFor(plain, undefined, WeightUnit.Kilograms, true, '60', 40).weight).toBe('60')
    expect(suggestionFor(plain, undefined, WeightUnit.Pounds, true, '44').weight).toBe('44')
  })

  it('treats no set as a warm-up when the target is bodyweight', () => {
    const drafts: SetDraft[] = [
      { weight: '0', reps: '8', effort: 2, done: true },
      { weight: '10', reps: '8', effort: 2, done: true },
    ]

    expect(warmupSets(drafts, plain, WeightUnit.Kilograms)).toEqual([false, false])
    expect(warmupSets(drafts, plain, WeightUnit.Kilograms, true)).toEqual([false, false])
  })

  it('treats only a set without plates as a warm-up before plated sets of a bodyweight exercise', () => {
    const plated = { ...target, weightKg: 10 }
    const set = (weight: string): SetDraft => ({ weight, reps: '8', effort: 3, done: true })

    expect(warmupSets([set('0')], plated, WeightUnit.Kilograms, true)).toEqual([true])
    expect(warmupSets([set('5')], plated, WeightUnit.Kilograms, true)).toEqual([false])
  })

  it('treats no set of an assisted exercise as a warm-up', () => {
    const drafts: SetDraft[] = [{ weight: '20', reps: '8', effort: 2, done: true }]

    expect(warmupSets(drafts, { ...target, weightKg: 40, isAssisted: true }, WeightUnit.Kilograms)).toEqual([false])
  })
})
