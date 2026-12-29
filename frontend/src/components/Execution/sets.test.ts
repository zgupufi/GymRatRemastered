import { describe, expect, it } from 'vitest'
import { WeightUnit } from '../../api/auth'
import {
  bestSetOf,
  draftsFromSaved,
  emptyDrafts,
  isValidDraft,
  mergeServerSets,
  parseWeight,
  previousFor,
  isAssistedExercise,
  summarize,
  toEntries,
} from './sets'

describe('sets', () => {
  it('creates the target number of empty drafts', () => {
    expect(emptyDrafts(4)).toHaveLength(4)
    expect(emptyDrafts(4)[0]).toEqual({ weight: '', reps: '', done: false, effort: null })
  })

  it('restores saved sets as completed drafts in the display unit', () => {
    const drafts = draftsFromSaved(
      2,
      [
        { setNumber: 2, reps: 6, weightKg: 45.3592, repsInReserve: null },
        { setNumber: 1, reps: 8, weightKg: 45.3592, repsInReserve: 1 },
        { setNumber: 3, reps: 5, weightKg: 45.3592 },
      ],
      WeightUnit.Pounds,
    )

    expect(drafts).toHaveLength(3)
    expect(drafts[0]).toEqual({ weight: '100', reps: '8', done: true, effort: 1 })
    expect(drafts[1]).toEqual({ weight: '100', reps: '6', done: true, effort: null })
    expect(drafts[2].done).toBe(true)
  })

  it('keeps the empty drafts when nothing was saved', () => {
    expect(draftsFromSaved(2, undefined, WeightUnit.Kilograms)).toEqual(emptyDrafts(2))
  })

  it('defaults to three sets', () => {
    expect(emptyDrafts(0)).toHaveLength(3)
  })

  it.each([
    ['', '5', false],
    ['50', '', false],
    ['50', '0', false],
    ['50', '1001', false],
    ['50', '2.5', false],
    ['62.5', '5', true],
    ['2000', '5', true],
    ['2000.5', '5', false],
    ['62.', '5', true],
    ['62,5', '5', true],
    ['.', '5', false],
    ['-5', '5', false],
    ['2001', '5', false],
    ['0', '5', true],
    ['50', '8', true],
  ])('validates weight %s and reps %s', (weight, reps, expected) => {
    expect(isValidDraft({ weight, reps, done: true, effort: null }, WeightUnit.Kilograms)).toBe(expected)
  })

  it('applies the maximum weight in pounds', () => {
    expect(isValidDraft({ weight: '4409.24', reps: '5', done: true, effort: null }, WeightUnit.Pounds)).toBe(true)
    expect(isValidDraft({ weight: '4409.5', reps: '5', done: true, effort: null }, WeightUnit.Pounds)).toBe(false)
  })

  it('keeps a decimal weight exactly when restoring saved sets', () => {
    const drafts = draftsFromSaved(1, [{ setNumber: 1, reps: 5, weightKg: 62.55 }], WeightUnit.Kilograms)
    expect(drafts[0].weight).toBe('62.55')
  })

  it('parses weights typed with a comma or a dot', () => {
    expect(parseWeight('62,5')).toBe(62.5)
    expect(parseWeight('62.5')).toBe(62.5)
  })

  it('sends decimal weights and round-trips pound halves', () => {
    const kilograms = toEntries([{ weight: '62,5', reps: '5', done: true, effort: null }], WeightUnit.Kilograms)
    expect(kilograms).toEqual([{ reps: 5, weightKg: 62.5 }])
    const pounds = toEntries([{ weight: '137.5', reps: '5', done: true, effort: null }], WeightUnit.Pounds)
    const restored = draftsFromSaved(1, [{ setNumber: 1, reps: 5, weightKg: pounds[0].weightKg }], WeightUnit.Pounds)
    expect(restored[0].weight).toBe('137.5')
  })

  it('only sends completed valid sets converted to kilograms', () => {
    const entries = toEntries(
      [
        { weight: '220', reps: '5', done: true, effort: null },
        { weight: '100', reps: '5', done: false, effort: null },
        { weight: '', reps: '5', done: true, effort: null },
      ],
      WeightUnit.Pounds,
    )

    expect(entries).toEqual([{ reps: 5, weightKg: 99.75 }])
  })

  it('finds the previous set by number', () => {
    const previous = [{ setNumber: 2, reps: 8, weightKg: 50 }]

    expect(previousFor(previous, 2)).toEqual(previous[0])
    expect(previousFor(previous, 1)).toBeUndefined()
    expect(previousFor(undefined, 1)).toBeUndefined()
  })

  it('summarizes sets, volume and the best set per exercise', () => {
    const exercises = [
      { id: 'a', name: 'Bench' },
      { id: 'b', name: 'Row' },
      { id: 'c', name: 'Skipped' },
    ]
    const drafts = {
      a: [
        { weight: '60', reps: '10', done: true, effort: null },
        { weight: '80', reps: '5', done: true, effort: null },
        { weight: '90', reps: '5', done: false, effort: null },
      ],
      b: [{ weight: '50', reps: '8', done: true, effort: null }],
      c: [{ weight: '', reps: '', done: false, effort: null }],
    }

    const result = summarize(exercises, drafts, WeightUnit.Kilograms)

    expect(result.sets).toBe(3)
    expect(result.volumeKg).toBe(60 * 10 + 80 * 5 + 50 * 8)
    expect(result.exercises).toEqual([
      { name: 'Bench', best: { reps: 5, weightKg: 80 } },
      { name: 'Row', best: { reps: 8, weightKg: 50 } },
    ])
  })

  it('leaves assisted sets out of the volume and picks the set with the least help', () => {
    const exercises = [
      { id: 'a', name: 'Assisted Pull-ups', isAssisted: true },
      { id: 'b', name: 'Row' },
    ]
    const drafts = {
      a: [
        { weight: '40', reps: '12', done: true, effort: null },
        { weight: '30', reps: '8', done: true, effort: null },
        { weight: '30', reps: '10', done: true, effort: null },
      ],
      b: [{ weight: '50', reps: '8', done: true, effort: null }],
    }

    const result = summarize(exercises, drafts, WeightUnit.Kilograms)

    expect(result.sets).toBe(4)
    expect(result.volumeKg).toBe(50 * 8)
    expect(result.exercises[0]).toEqual({ name: 'Assisted Pull-ups', best: { reps: 10, weightKg: 30 } })
  })

  it('knows the two assisted exercises even when no target has loaded', () => {
    expect(isAssistedExercise('01a17eb2-f807-7e3c-a4ac-1c1dacfa3216')).toBe(true)
    expect(isAssistedExercise('01a17eb2-f837-750f-a94b-6ecfb2d41104', undefined)).toBe(true)
    expect(isAssistedExercise('other', true)).toBe(true)
    expect(isAssistedExercise('other', null)).toBe(false)
  })

  it('treats exercises without drafts as empty', () => {
    expect(summarize([{ id: 'x', name: 'X' }], {}, WeightUnit.Kilograms)).toEqual({
      sets: 0,
      volumeKg: 0,
      exercises: [],
    })
  })

  it('picks the best set by estimated one rep max, then weight, then reps', () => {
    expect(bestSetOf([])).toBeNull()
    expect(
      bestSetOf([
        { reps: 10, weightKg: 80 },
        { reps: 5, weightKg: 100 },
      ]),
    ).toEqual({ reps: 5, weightKg: 100 })
    expect(
      bestSetOf([
        { reps: 12, weightKg: 100 },
        { reps: 3, weightKg: 100 },
      ]),
    ).toEqual({ reps: 12, weightKg: 100 })
    expect(
      bestSetOf([
        { reps: 1, weightKg: 110 },
        { reps: 10, weightKg: 80 },
      ]),
    ).toEqual({ reps: 1, weightKg: 110 })
  })

  it('scores effort-logged sets of up to 12 reps by reps plus reps in reserve and ignores the rest', () => {
    expect(
      bestSetOf([
        { reps: 20, weightKg: 80, repsInReserve: 0 },
        { reps: 6, weightKg: 80, repsInReserve: 1 },
        { reps: 5, weightKg: 100 },
      ]),
    ).toEqual({ reps: 6, weightKg: 80, repsInReserve: 1 })
    expect(
      bestSetOf([
        { reps: 5, weightKg: 100, repsInReserve: 3 },
        { reps: 5, weightKg: 100, repsInReserve: 0 },
      ]),
    ).toEqual({ reps: 5, weightKg: 100, repsInReserve: 3 })
  })

  it('falls back to reps and load, then to the heaviest set, when nothing qualifies', () => {
    expect(
      bestSetOf([
        { reps: 5, weightKg: 100 },
        { reps: 20, weightKg: 150 },
      ]),
    ).toEqual({ reps: 5, weightKg: 100 })
    expect(
      bestSetOf([
        { reps: 20, weightKg: 50 },
        { reps: 15, weightKg: 60 },
      ]),
    ).toEqual({ reps: 15, weightKg: 60 })
  })

  it('keeps the same drafts when the server shows the same weight written differently', () => {
    const drafts = [
      { weight: '60.0', reps: '8', done: true, effort: null },
      { weight: '', reps: '', done: false, effort: null },
    ]
    const merged = mergeServerSets(drafts, [{ setNumber: 1, reps: 8, weightKg: 60 }], WeightUnit.Kilograms)
    expect(merged).toBe(drafts)
  })
})
