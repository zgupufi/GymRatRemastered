import { describe, expect, it } from 'vitest'
import { WeightUnit } from '../../api/auth'
import { forgetDrafts, forgetOtherDrafts, restoreDrafts, saveDrafts } from './draftStore'
import type { SetDraft } from './sets'

const open = (weight: string, reps: string): SetDraft => ({ weight, reps, done: false, effort: null })
const done = (weight: string, reps: string): SetDraft => ({ weight, reps, done: true, effort: null })

describe('draftStore', () => {
  it('returns the base drafts when nothing is stored', () => {
    const base = { e1: [open('', '')] }
    expect(restoreDrafts('s1', WeightUnit.Kilograms, base)).toBe(base)
  })

  it('restores typed values, effort and extra rows but keeps logged rows from the base', () => {
    saveDrafts('s1', WeightUnit.Kilograms, {
      e1: [done('1', '1'), { ...open('50', '6'), effort: 2, adviceAnswered: true }, open('55', '')],
    })

    const restored = restoreDrafts('s1', WeightUnit.Kilograms, { e1: [done('60', '8'), open('', '')] })

    expect(restored.e1).toEqual([
      done('60', '8'),
      { weight: '50', reps: '6', done: false, effort: 2, adviceAnswered: true },
      open('55', ''),
    ])
  })

  it('ignores typed weights when the unit changed', () => {
    saveDrafts('s1', WeightUnit.Kilograms, { e1: [open('50', '6')] })

    const restored = restoreDrafts('s1', WeightUnit.Pounds, { e1: [open('', '')] })

    expect(restored.e1).toEqual([open('', '6')])
  })

  it('leaves exercises that were not stored alone and forgets a workout', () => {
    saveDrafts('s1', WeightUnit.Kilograms, { e1: [open('50', '6')] })
    const other = [open('', '')]
    expect(restoreDrafts('s1', WeightUnit.Kilograms, { e2: other }).e2).toBe(other)

    forgetDrafts('s1')

    const base = { e1: [open('', '')] }
    expect(restoreDrafts('s1', WeightUnit.Kilograms, base)).toBe(base)
  })

  it('ignores damaged stored text', () => {
    localStorage.setItem('gymrat_drafts:s1', '{nope')
    const base = { e1: [open('', '')] }
    expect(restoreDrafts('s1', WeightUnit.Kilograms, base)).toBe(base)
  })

  it('keeps a row the user removed removed, but not below the logged rows', () => {
    saveDrafts('s1', WeightUnit.Kilograms, { e1: [done('1', '1'), open('50', '6'), open('', '')] })

    const restored = restoreDrafts('s1', WeightUnit.Kilograms, {
      e1: [done('60', '8'), open('', ''), open('', ''), open('', '')],
    })

    expect(restored.e1).toHaveLength(3)
  })

  it('does not stretch the list with empty stored rows when the targets ask for fewer sets', () => {
    saveDrafts('s1', WeightUnit.Kilograms, { e1: [open('', ''), open('', ''), open('', '')] })

    const restored = restoreDrafts('s1', WeightUnit.Kilograms, { e1: [open('', ''), open('', '')] })

    expect(restored.e1).toHaveLength(2)
  })

  it('removes the drafts of other workouts when it saves and when asked', () => {
    saveDrafts('old', WeightUnit.Kilograms, { e1: [open('5', '5')] })
    saveDrafts('s1', WeightUnit.Kilograms, { e1: [open('50', '6')] })
    expect(localStorage.getItem('gymrat_drafts:old')).toBeNull()
    expect(localStorage.getItem('gymrat_drafts:s1')).not.toBeNull()

    forgetOtherDrafts(null)

    expect(localStorage.getItem('gymrat_drafts:s1')).toBeNull()
  })

  it('ignores stored rows with the wrong shape', () => {
    localStorage.setItem('gymrat_drafts:s1', JSON.stringify({ unit: 0, drafts: { e1: [{ weight: 5 }] } }))
    const base = { e1: [open('', '')] }
    expect(restoreDrafts('s1', WeightUnit.Kilograms, base).e1).toEqual(base.e1)
  })
})
