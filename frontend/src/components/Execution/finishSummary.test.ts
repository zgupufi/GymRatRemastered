import { describe, expect, it } from 'vitest'
import { WeightUnit } from '../../api/auth'
import type { ExerciseTarget, LastSession } from '../../api/sessions'
import { compareText, formatSet, summarize, volumeCompareText, type ExerciseResult } from './finishSummary'

const done = (weight: string, reps: string) => ({ weight, reps, done: true, effort: null })

function lastSession(sets: Record<string, { reps: number; weightKg: number }[]>): LastSession {
  return {
    sessionId: 's0',
    startedAt: '2026-01-01T10:00:00Z',
    durationSeconds: 600,
    exercises: Object.entries(sets).map(([exerciseId, list]) => ({
      exerciseId,
      sets: list.map((set, index) => ({ ...set, setNumber: index + 1 })),
    })),
  }
}

const bench = [{ id: 'a', name: 'Bench' }]
const kg = WeightUnit.Kilograms

function run(today: ReturnType<typeof done>[], last: LastSession, targets: ExerciseTarget[] = []) {
  return summarize(bench, { a: today }, kg, { last, targets })
}

describe('finishSummary', () => {
  it('leaves assisted sets out of the volume and picks the set with the least help', () => {
    const exercises = [
      { id: 'a', name: 'Assisted Pull-ups', isAssisted: true },
      { id: 'b', name: 'Row' },
    ]
    const drafts = {
      a: [done('40', '12'), done('30', '8'), done('30', '10')],
      b: [done('50', '8')],
    }

    const result = summarize(exercises, drafts, kg)

    expect(result.sets).toBe(4)
    expect(result.volumeKg).toBe(50 * 8)
    expect(result.exercises[0]).toMatchObject({ name: 'Assisted Pull-ups', best: { reps: 10, weightKg: 30 } })
  })

  it('compares assisted exercises by the help and leaves them out of last time volume', () => {
    const exercises = [
      { id: 'a', name: 'Assisted Pull-ups', isAssisted: true },
      { id: 'b', name: 'Row' },
    ]
    const last = lastSession({
      a: [
        { reps: 8, weightKg: 40 },
        { reps: 10, weightKg: 35 },
      ],
      b: [{ reps: 8, weightKg: 50 }],
    })

    const less = summarize(exercises, { a: [done('30', '8')], b: [done('50', '8')] }, kg, { last, targets: [] })
    const more = summarize(exercises, { a: [done('45', '8')], b: [done('50', '8')] }, kg, { last, targets: [] })

    expect(compareText(less.exercises[0], kg)).toBe('5 kg less help, 2 reps fewer since last time')
    expect(compareText(more.exercises[0], kg)).toBe('Last time 35 kg × 10')
    expect(less.lastVolumeKg).toBe(50 * 8)
    expect(volumeCompareText(less, kg)).toBe('Volume same as last time')
  })

  it('summarizes sets, volume, reps and the best set per exercise', () => {
    const exercises = [
      { id: 'a', name: 'Bench' },
      { id: 'b', name: 'Row' },
      { id: 'c', name: 'Skipped' },
    ]
    const drafts = {
      a: [done('60', '10'), done('80', '5'), { weight: '90', reps: '5', done: false, effort: null }],
      b: [done('50', '8')],
      c: [{ weight: '', reps: '', done: false, effort: null }],
    }

    const result = summarize(exercises, drafts, kg)

    expect(result.sets).toBe(3)
    expect(result.totalReps).toBe(23)
    expect(result.volumeKg).toBe(60 * 10 + 80 * 5 + 50 * 8)
    expect(result.lastVolumeKg).toBeNull()
    expect(result.exercises).toMatchObject([
      { id: 'a', name: 'Bench', best: { reps: 5, weightKg: 80 } },
      { id: 'b', name: 'Row', best: { reps: 8, weightKg: 50 } },
    ])
  })

  it('treats exercises without drafts as empty', () => {
    expect(summarize([{ id: 'x', name: 'X' }], {}, kg)).toMatchObject({ sets: 0, volumeKg: 0, exercises: [] })
  })

  it('names bodyweight sets without and with added weight', () => {
    const result = summarize(
      [
        { id: 'p', name: 'Pull-up', equipment: 'Bodyweight' },
        { id: 'd', name: 'Dip', equipment: 'Bodyweight' },
        { id: 'a', name: 'Bench', equipment: 'Barbell' },
      ],
      { p: [done('0', '12')], d: [done('10', '8')], a: [done('60', '8')] },
      kg,
    )

    const text = result.exercises.map((item) => formatSet(item.best!, kg, item.bodyweight))

    expect(text).toEqual(['Bodyweight × 12', 'Bodyweight + 10 kg × 8', '60 kg × 8'])
  })

  it('says how much heavier, or how many reps more, the best set was', () => {
    const last = lastSession({ a: [{ reps: 8, weightKg: 60 }] })

    expect(compareText(run([done('62.5', '8')], last).exercises[0], kg)).toBe('+2.5 kg since last time')
    expect(compareText(run([done('60', '9')], last).exercises[0], kg)).toBe('+1 rep since last time')
    expect(compareText(run([done('60', '10')], last).exercises[0], kg)).toBe('+2 reps since last time')
    expect(compareText(run([done('60', '8')], last).exercises[0], kg)).toBe('Same as last time')
    expect(compareText(run([done('57.5', '8')], last).exercises[0], kg)).toBe('Last time 60 kg × 8')
  })

  it('says when a heavier set came with fewer reps', () => {
    const last = lastSession({ a: [{ reps: 8, weightKg: 60 }] })

    expect(compareText(run([done('62.5', '6')], last).exercises[0], kg)).toBe('+2.5 kg, 2 reps fewer since last time')
    expect(compareText(run([done('62.5', '7')], last).exercises[0], kg)).toBe('+2.5 kg, 1 rep fewer since last time')
  })

  it('reads a repeated pound weight as the same, however the kilograms were rounded', () => {
    const pounds = WeightUnit.Pounds
    for (const stored of [61.25, 61.23, 61.24]) {
      const result = summarize(bench, { a: [done('135', '8')] }, pounds, {
        last: lastSession({ a: [{ reps: 8, weightKg: stored }] }),
        targets: [],
      })

      expect(compareText(result.exercises[0], pounds)).toBe('Same as last time')
    }
    const heavier = summarize(bench, { a: [done('140', '8')] }, pounds, {
      last: lastSession({ a: [{ reps: 8, weightKg: 61.23 }] }),
      targets: [],
    })
    expect(compareText(heavier.exercises[0], pounds)).toBe('+5 lbs since last time')
  })

  it('compares the total volume when the same exercises were done', () => {
    const last = lastSession({ a: [{ reps: 8, weightKg: 60 }] })

    expect(volumeCompareText(run([done('60', '10')], last), kg)).toBe('Volume +120 kg since last time')
    expect(volumeCompareText(run([done('60', '8')], last), kg)).toBe('Volume same as last time')
    expect(volumeCompareText(run([done('60', '6')], last), kg)).toBe('Volume last time 480 kg')
  })

  it('shows nothing extra for a first session', () => {
    const result = run([done('60', '8')], lastSession({}))

    expect(compareText(result.exercises[0], kg)).toBeNull()
    expect(volumeCompareText(result, kg)).toBeNull()
  })

  it('does not call a planned lighter day a step back', () => {
    const last = lastSession({ a: [{ reps: 8, weightKg: 60 }] })
    const target = { exerciseId: 'a', reason: 'Deload' } as ExerciseTarget

    const result = run([done('50', '8')], last, [target])

    expect(compareText(result.exercises[0], kg)).toBe('Last time 60 kg × 8')
    expect(volumeCompareText(result, kg)).toBeNull()
  })

  it('leaves out the volume when an exercise was not in the last session', () => {
    const result = summarize([...bench, { id: 'b', name: 'Row' }], { a: [done('60', '8')], b: [done('50', '8')] }, kg, {
      last: lastSession({ a: [{ reps: 8, weightKg: 60 }] }),
      targets: [],
    })

    expect(compareText(result.exercises[1] as ExerciseResult, kg)).toBeNull()
    expect(result.lastVolumeKg).toBeNull()
  })
})
