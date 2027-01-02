import { describe, expect, it } from 'vitest'
import { WeightUnit } from '../../api/auth'
import type { ExerciseTarget } from '../../api/sessions'
import { loadAdjustment } from '../../test/loadAdjustment'
import { adviceMessage } from './adviceMessage'
import { earlyLimitSet, setAdvice } from './setAdvice'
import { answerAdvice, emptyDraft, type SetDraft } from './sets'

const target: ExerciseTarget = {
  order: 1,
  exerciseId: 'e1',
  sets: 3,
  repsMin: 8,
  repsMax: 12,
  weightKg: null,
  reps: 9,
  reason: 'AddRep',
  lastWeightKg: 60,
  lastReps: [8, 8, 8],
  setAdjustment: loadAdjustment,
}

function done(weight: string, reps: string, effort: number | null): SetDraft {
  return { weight, reps, effort, done: true }
}

function advise(source: SetDraft, nextWeight = source.weight, unit: WeightUnit = WeightUnit.Kilograms) {
  return setAdvice([source, emptyDraft()], target, nextWeight, unit)
}

describe('setAdvice', () => {
  it('suggests one step less after a set that was too hard', () => {
    expect(advise(done('60', '8', 0))).toEqual({
      kind: 'lighter',
      setNumber: 1,
      weight: '57.5',
      reps: '8',
      performed: '60',
      shortOfReps: false,
      easierThanZone: false,
    })
  })

  it.each([
    ['9', 3, 10, 'left 3 or more reps in reserve'],
    ['10', 3, 11, 'went past your target'],
    ['14', 2, 10, 'went past your target'],
  ])('says why it goes heavier after %s reps rated %i', (reps, effort, targetRepsToFailure, cause) => {
    const zoned = {
      ...target,
      setAdjustment: { ...loadAdjustment, targetRepsToFailure, maximumFittedRepsToFailure: 20 },
    }
    const advice = setAdvice([done('60', reps, effort), emptyDraft()], zoned, '60', WeightUnit.Kilograms)

    expect(advice && adviceMessage(advice, 8, WeightUnit.Kilograms)).toContain(cause)
  })

  it('says when the sets fell short of the rep range', () => {
    expect(advise(done('60', '7', 1))).toMatchObject({ kind: 'lighter', shortOfReps: true })
    expect(advise(done('60', '8', 0))).toMatchObject({ kind: 'lighter', shortOfReps: false })
    expect(advise(done('60', '7', 0))).toMatchObject({ kind: 'lighter', shortOfReps: true })
  })

  it.each([
    [8, 'lighter'],
    [9, 'keep'],
    [11, 'keep'],
  ])('judges a set to failure by its reps, so %i reps at Max gives %s', (reps, kind) => {
    expect(advise(done('60', String(reps), 0), '')?.kind).toBe(kind)
  })

  it('suggests one step more after a set that was too easy', () => {
    expect(advise(done('60', '9', 3))).toMatchObject({ kind: 'heavier', weight: '62.5', performed: '60' })
  })

  it.each([
    [8, null],
    [9, 'heavier'],
  ])('needs the heavier rule reps, so %i reps gives %s', (reps, kind) => {
    expect(advise(done('60', String(reps), 3))?.kind ?? null).toBe(kind)
  })

  it('uses the last done set before the open one', () => {
    const drafts = [done('60', '8', 0), done('57.5', '9', 3), emptyDraft()]

    expect(setAdvice(drafts, target, '57.5', WeightUnit.Kilograms)).toMatchObject({
      kind: 'heavier',
      setNumber: 2,
      weight: '60',
    })
  })

  it('says nothing on target when the next set already has that weight', () => {
    expect(advise(done('60', '10', 2), '60')).toBeNull()
  })

  it('goes silent on keep when the prefill is the weight just lifted', () => {
    expect(advise(done('55', '10', 2), '55')).toBeNull()
  })

  it('still steps from the performed weight when the prefill is the performed weight', () => {
    expect(advise(done('55', '8', 0), '55')).toMatchObject({ kind: 'lighter', weight: '52.5', performed: '55' })
    expect(advise(done('55', '9', 3), '55')).toMatchObject({ kind: 'heavier', weight: '57.5', performed: '55' })
  })

  it.each(['62.5', ''])('offers to keep the weight when the next set would be "%s"', (nextWeight) => {
    expect(advise(done('60', '10', 2), nextWeight)).toEqual({ kind: 'keep', setNumber: 1, performed: '60' })
  })

  it('gives no load advice without an effort rating', () => {
    expect(advise(done('60', '10', null))).toEqual({ kind: 'unrated', setNumber: 1 })
  })

  it.each([null, 0, 3])('gives no advice at bodyweight with effort %s', (effort) => {
    expect(advise(done('0', '6', effort))).toBeNull()
  })

  it.each([
    ['10', 'lighter'],
    ['9.75', 'blocked'],
  ])('only goes lighter from the smallest load the server allows: %s kg is %s', (weight, kind) => {
    expect(advise(done(weight, '4', 0))?.kind).toBe(kind)
  })

  it('offers no raise on a load too light for the fit', () => {
    expect(advise(done('6', '8', 3))).toBeNull()
  })

  it('marks whether the next set differs when a step down is too big', () => {
    expect(advise(done('6', '6', 0), '8')).toMatchObject({ kind: 'blocked', differs: true })
    expect(advise(done('6', '6', 0), '6')).toMatchObject({ kind: 'blocked', differs: false })
  })

  it('uses the pound step of the weight buttons', () => {
    expect(advise(done('220', '7', 1), '220', WeightUnit.Pounds)).toMatchObject({ weight: '210' })
    expect(advise(done('220', '6', 1), '220', WeightUnit.Pounds)).toMatchObject({ weight: '205' })
  })

  describe('sizing the change from the set that was lifted', () => {
    const withCeiling = (maximumFittedRepsToFailure: number) => ({
      ...target,
      setAdjustment: { ...loadAdjustment, maximumFittedRepsToFailure },
    })

    function adviseWith(t: ExerciseTarget, weight: string, reps: string, effort: number) {
      return setAdvice([done(weight, reps, effort), emptyDraft()], t, weight, WeightUnit.Kilograms)
    }

    it('fits the load for the target reps and effort on the weight grid', () => {
      expect(advise(done('23', '6', 0))).toMatchObject({ kind: 'lighter', weight: '20.5' })
    })

    it('takes more than one step off a big shortfall, but never more than ten percent', () => {
      expect(advise(done('100', '4', 0))).toMatchObject({ kind: 'lighter', weight: '90' })
      expect(advise(done('60', '5', 0))).toMatchObject({ kind: 'lighter', weight: '55' })
    })

    it('takes one step when the fit is smaller than a step', () => {
      expect(advise(done('60', '7', 1))).toMatchObject({ kind: 'lighter', weight: '57.5' })
    })

    it('falls back to one step when the reps pass the ceiling', () => {
      expect(adviseWith(withCeiling(12), '100', '4', 1)).toMatchObject({ weight: '90' })
      expect(adviseWith(withCeiling(3), '100', '4', 1)).toMatchObject({ weight: '97.5' })
    })

    it('goes up by the fit, at most about five percent', () => {
      expect(adviseWith(withCeiling(13), '100', '10', 3)).toMatchObject({ kind: 'heavier', weight: '105' })
      expect(adviseWith(withCeiling(12), '100', '9', 3)).toMatchObject({ kind: 'heavier', weight: '105' })
      expect(adviseWith(withCeiling(12), '40', '9', 3)).toMatchObject({ kind: 'heavier', weight: '42.5' })
    })

    it('raises after the ceiling by one step, and offers no raise when the fit is under half a step', () => {
      expect(adviseWith(withCeiling(12), '100', '10', 3)).toMatchObject({ kind: 'heavier', weight: '105' })
      expect(adviseWith(withCeiling(9), '100', '10', 3)).toMatchObject({ kind: 'heavier', weight: '102.5' })
      expect(adviseWith(withCeiling(12), '20', '9', 3)).toBeNull()
    })

    it('keeps the weight when one coarse step is more than the set asked for', () => {
      const coarse = { ...target, setAdjustment: { ...loadAdjustment, loadChangeKg: 5, lighterFromWeightKg: 20 } }

      expect(adviseWith(coarse, '25', '8', 0)).toEqual({
        kind: 'blocked',
        setNumber: 1,
        performed: '25',
        differs: false,
        coarse: true,
      })
      expect(adviseWith(coarse, '25', '4', 0)).toMatchObject({ kind: 'lighter', weight: '20' })
      expect(adviseWith(coarse, '10', '9', 3)).toBeNull()
      expect(adviseWith(coarse, '40', '9', 3)).toBeNull()
      expect(adviseWith(coarse, '25', '13', 3)).toBeNull()
    })

    it('keeps one step of room in a session even when the step is over fifteen percent', () => {
      const machine = { ...target, setAdjustment: { ...loadAdjustment, loadChangeKg: 5, lighterFromWeightKg: 20 } }
      const drafts = [done('30', '4', 0), done('25', '4', 0), emptyDraft()]

      expect(setAdvice([done('30', '4', 0), emptyDraft()], machine, '30', WeightUnit.Kilograms)).toMatchObject({
        weight: '25',
      })
      expect(setAdvice(drafts, machine, '25', WeightUnit.Kilograms)).toMatchObject({
        kind: 'blocked',
        sessionLimit: { direction: 'lighter', percent: 15 },
      })
    })

    it('raises a light weight at most once in a session', () => {
      const light = {
        ...target,
        weightKg: 10,
        reps: 12,
        setAdjustment: { ...loadAdjustment, maximumLoadDropFraction: 0.3 },
      }
      const easy = done('10', '12', 3)

      expect(setAdvice([easy, emptyDraft()], light, '10', WeightUnit.Kilograms)).toMatchObject({ weight: '12.5' })
      expect(setAdvice([easy, done('12.5', '12', 3), emptyDraft()], light, '12.5', WeightUnit.Kilograms)).toMatchObject(
        {
          kind: 'blocked',
          sessionLimit: { direction: 'heavier' },
        },
      )
    })

    it('says so when a second failure comes after the session already dropped fifteen percent', () => {
      const drafts = [done('23', '6', 0), done('20.5', '5', 0), emptyDraft()]

      expect(setAdvice(drafts, target, '20.5', WeightUnit.Kilograms)).toEqual({
        kind: 'blocked',
        setNumber: 2,
        performed: '20.5',
        differs: false,
        sessionLimit: { direction: 'lighter', percent: 15 },
      })
    })

    it('stops advising once the session has moved fifteen percent from its first set', () => {
      const drafts = [done('100', '10', 2), done('105', '9', 3), done('110', '9', 3), done('115', '9', 3), emptyDraft()]

      expect(setAdvice(drafts, target, '115', WeightUnit.Kilograms)).toEqual({
        kind: 'blocked',
        setNumber: 4,
        performed: '115',
        differs: false,
        sessionLimit: { direction: 'heavier', percent: 15 },
      })
      expect(setAdvice(drafts.slice(0, 3).concat(emptyDraft()), target, '110', WeightUnit.Kilograms)).toMatchObject({
        weight: '115',
      })
    })
  })

  it.each([
    [1, '7.5', 'blocked'],
    [1, '9', 'blocked'],
    [1, '10', 'lighter'],
    [2, '17.5', 'blocked'],
    [2, '20', 'lighter'],
    [2.5, '17.5', 'blocked'],
    [2.5, '20', 'lighter'],
    [5, '37.5', 'blocked'],
    [5, '40', 'lighter'],
  ])('keeps a pound drop within a quarter of the load, with a %s kg step at %s lb: %s', (stepKg, weight, kind) => {
    const stepped = {
      ...target,
      setAdjustment: { ...loadAdjustment, loadChangeKg: stepKg, lighterFromWeightKg: stepKg * 4 },
    }

    expect(setAdvice([done(weight, '4', 0), emptyDraft()], stepped, weight, WeightUnit.Pounds)?.kind).toBe(kind)
  })

  it('reads a weight typed with a comma', () => {
    expect(advise(done('62,5', '8', 0), '62,5')).toMatchObject({ performed: '62.5', weight: '60' })
  })

  it('suggests nothing past the heaviest weight allowed', () => {
    expect(advise(done('2000', '10', 3))).toBeNull()
  })

  it('goes away once the open set holds the suggested weight', () => {
    const drafts = [done('60', '8', 0), { ...emptyDraft(), weight: '57.5' }]

    expect(setAdvice(drafts, target, '57.5', WeightUnit.Kilograms)).toBeNull()
  })

  it('stays while the open set holds some other weight', () => {
    const drafts = [done('60', '8', 0), { ...emptyDraft(), weight: '55' }]

    expect(setAdvice(drafts, target, '55', WeightUnit.Kilograms)?.kind).toBe('lighter')
  })

  it('stays when only the placeholder already shows the suggested weight', () => {
    expect(advise(done('62.5', '8', 0), '60')).toMatchObject({ kind: 'lighter', weight: '60' })
  })

  it('goes away once answered', () => {
    expect(advise({ ...done('60', '8', 0), adviceAnswered: true })).toBeNull()
  })

  it('says nothing without a done set before the open one, or with no open set', () => {
    expect(setAdvice([emptyDraft(), emptyDraft()], target, '60', WeightUnit.Kilograms)).toBeNull()
    expect(setAdvice([done('60', '8', 0), done('60', '8', 0)], target, '60', WeightUnit.Kilograms)).toBeNull()
  })

  it('says nothing without a target or its rules', () => {
    const drafts = [done('60', '8', 0), emptyDraft()]

    expect(setAdvice(drafts, undefined, '60', WeightUnit.Kilograms)).toBeNull()
    expect(setAdvice(drafts, { ...target, setAdjustment: null }, '60', WeightUnit.Kilograms)).toBeNull()
  })

  it('says nothing after a set that cannot be saved', () => {
    expect(advise(done('60', '', 0))).toBeNull()
  })

  it('says nothing for a rating the server sent no rule for', () => {
    const drafts = [done('60', '8', 0), emptyDraft()]
    const without = { ...target, setAdjustment: { ...loadAdjustment, triggers: [] } }

    expect(setAdvice(drafts, without, '60', WeightUnit.Kilograms)).toBeNull()
  })
})

describe('warm-ups and the reps at the new weight', () => {
  const kilograms = WeightUnit.Kilograms
  const planned = { ...target, weightKg: 60 }

  it.each([
    ['40', '5', 3],
    ['20', '10', 3],
    ['40', '5', null],
  ])('gives no advice after a warm-up of %s kg x %s rated %s', (weight, reps, effort) => {
    expect(setAdvice([done(weight, reps, effort), emptyDraft()], planned, '60', kilograms)).toBeNull()
  })

  it('says nothing through a ramp and advises from the first set at the target', () => {
    const heavy = { ...target, weightKg: 100, reps: 9 }
    const ramp = [done('40', '9', 3), done('60', '9', 3), done('80', '9', 3)]

    expect(setAdvice([...ramp, emptyDraft()], heavy, '100', kilograms)).toBeNull()
    expect(setAdvice([...ramp, done('100', '9', 3), emptyDraft()], heavy, '100', kilograms)).toMatchObject({
      kind: 'heavier',
      setNumber: 4,
      weight: '105',
    })
  })

  it('counts the second of two equal sets after a warm-up as working', () => {
    const drafts = [done('40', '9', 3), done('50', '9', 3), done('50', '9', 3), emptyDraft()]

    expect(setAdvice(drafts.slice(0, 2).concat(emptyDraft()), planned, '60', kilograms)).toBeNull()
    expect(setAdvice(drafts, planned, '50', kilograms)).toMatchObject({ kind: 'heavier', setNumber: 3 })
  })

  it('advises a lighter weight when a light first set was rated Max', () => {
    expect(setAdvice([done('40', '3', 0), emptyDraft()], planned, '60', kilograms)).toMatchObject({ kind: 'lighter' })
  })

  it('measures the session limit from the first working set', () => {
    const drafts = [done('40', '5', 3), done('60', '9', 3), emptyDraft()]

    expect(setAdvice(drafts, planned, '60', kilograms)).toMatchObject({ kind: 'heavier', weight: '62.5' })
  })

  it.each([
    [9, '9', '8'],
    [12, '12', '11'],
  ])('asks for fewer reps at the heavier weight after %i easy reps', (asked, reps, next) => {
    expect(setAdvice([done('60', reps, 3), emptyDraft()], { ...planned, reps: asked }, '60', kilograms)).toMatchObject({
      weight: '62.5',
      reps: next,
    })
  })

  it('never asks for more reps than the target or fewer than the range', () => {
    expect(advise(done('60', '8', 0))).toMatchObject({ kind: 'lighter', reps: '8' })
  })
})

describe('bodyweight and assisted exercises', () => {
  const plated = {
    ...target,
    weightKg: 1,
    setAdjustment: { ...loadAdjustment, loadChangeKg: 1.25, lighterFromWeightKg: 5 },
  }

  function advisePlated(weight: string, effort: number, reps = '6') {
    return setAdvice([done(weight, reps, effort), emptyDraft()], plated, weight, WeightUnit.Kilograms, true)
  }

  it.each([
    ['4', 0, '6', '2.75', 'lighter'],
    ['1', 0, '6', '0', 'lighter'],
    ['10', 3, '12', '11.25', 'heavier'],
  ])('moves %s kg of added weight by one step', (weight, effort, reps, next, kind) => {
    expect(advisePlated(weight, effort, reps)).toMatchObject({ kind, weight: next })
  })

  it('names the added weight', () => {
    const advice = advisePlated('1', 0)

    expect(advice && adviceMessage(advice, 8, WeightUnit.Kilograms, true)).toContain('Try no added weight for')
  })

  it('gives no weight advice for a set without plates', () => {
    expect(advisePlated('0', 0)).toBeNull()
  })

  it('says nothing after a hard set of an assisted exercise', () => {
    const assisted = { ...target, isAssisted: true, setAdjustment: null }

    expect(setAdvice([done('40', '8', 0), emptyDraft()], assisted, '40', WeightUnit.Kilograms)).toBeNull()
  })
})

describe('earlyLimitSet', () => {
  it('flags the first early set that reached the limit and was too hard', () => {
    const drafts = [done('60', '10', 2), done('60', '7', 0), emptyDraft()]

    expect(earlyLimitSet(drafts, target)).toBe(2)
  })

  it('ignores the last planned set and sets added after it', () => {
    const drafts = [done('60', '10', 2), done('60', '10', 2), done('60', '7', 0), done('60', '7', 0)]

    expect(earlyLimitSet(drafts, target)).toBeNull()
  })

  it('follows the sets on screen when fewer sets were suggested', () => {
    const lighter: ExerciseTarget = { ...target, reason: 'ReducedVolume', sets: 2, plannedSets: 3 }
    const drafts = [done('60', '10', 2), done('60', '7', 0)]

    expect(earlyLimitSet(drafts, lighter)).toBeNull()
    expect(earlyLimitSet([...drafts, emptyDraft()], lighter)).toBe(2)
  })

  it('ignores a set that is not done', () => {
    expect(earlyLimitSet([{ ...done('60', '7', 0), done: false }], target)).toBeNull()
  })

  it('ignores a limit set that went past the rep range', () => {
    expect(earlyLimitSet([done('60', '13', 0), emptyDraft()], target)).toBeNull()
  })

  it('ignores a hard set whose rating does not flag', () => {
    expect(earlyLimitSet([done('60', '6', 1), emptyDraft()], target)).toBeNull()
  })

  it('flags bodyweight sets too', () => {
    expect(earlyLimitSet([done('0', '6', 0), emptyDraft()], target)).toBe(1)
  })

  it('stays after later sets and after an answer', () => {
    const drafts = [{ ...done('60', '7', 0), adviceAnswered: true }, done('57.5', '10', 2), emptyDraft()]

    expect(earlyLimitSet(drafts, target)).toBe(1)
  })

  it('needs the rules', () => {
    expect(earlyLimitSet([done('60', '7', 0)], undefined)).toBeNull()
  })
})

describe('answerAdvice', () => {
  it('fills every open set, marks the source and leaves done sets alone', () => {
    const drafts = [done('60', '8', 0), done('60', '8', 0), emptyDraft(), { ...emptyDraft(), reps: '8' }]

    expect(answerAdvice(drafts, 1, '57.5')).toEqual([
      done('60', '8', 0),
      { ...done('60', '8', 0), adviceAnswered: true },
      { ...emptyDraft(), weight: '57.5' },
      { ...emptyDraft(), reps: '8', weight: '57.5' },
    ])
  })

  it('writes the new reps over reps typed ahead in a later open set', () => {
    const drafts = [done('60', '9', 3), emptyDraft(), { ...emptyDraft(), reps: '12' }]

    expect(answerAdvice(drafts, 0, '62.5', '8')[2]).toMatchObject({ weight: '62.5', reps: '8' })
  })

  it('fills the reps for the new weight and leaves them on Keep', () => {
    const drafts = [done('60', '9', 3), emptyDraft()]

    expect(answerAdvice(drafts, 0, '62.5', '8')[1]).toMatchObject({ weight: '62.5', reps: '8' })
    expect(answerAdvice(drafts, 0, '60')[1]).toMatchObject({ weight: '60', reps: '' })
  })
})
