import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { WeightUnit } from '../../api/auth'
import type { ExerciseTarget } from '../../api/sessions'
import { TargetBanner } from './TargetBanner'

const base: ExerciseTarget = {
  order: 1,
  exerciseId: 'e1',
  sets: 3,
  repsMin: 8,
  repsMax: 12,
  weightKg: 62.5,
  reps: 8,
  reason: 'IncreaseWeight',
  lastWeightKg: 60,
  lastReps: [12, 12, 12],
}

function banner(
  target: Partial<ExerciseTarget> = {},
  {
    unit = WeightUnit.Kilograms as WeightUnit,
    effort = { rirMin: 1, rirMax: 3 },
    onUse = vi.fn(),
    setCount = 2,
    onRestoreSets = vi.fn(),
    bodyweight = false,
  } = {},
) {
  return (
    <TargetBanner
      target={{ ...base, ...target }}
      effort={effort}
      unit={unit}
      bodyweight={bodyweight}
      setCount={setCount}
      onUse={onUse}
      onRestoreSets={onRestoreSets}
      deloadBusy={false}
      onAcceptDeload={vi.fn()}
      onDeclineDeload={vi.fn()}
      onEndDeload={vi.fn()}
    />
  )
}

const WEEK_NOTE = /^Until Tue, Dec 8, \d{1,2}:\d{2}\s[AP]M\. Your saved workout keeps 3 sets\.$/

const fewerSets: Partial<ExerciseTarget> = {
  reason: 'ReducedVolume',
  weightKg: 100,
  reps: 9,
  sets: 2,
  plannedSets: 3,
  reliefEndsAt: '2026-12-08T12:00:00Z',
}

const lighterDay: Partial<ExerciseTarget> = {
  reason: 'ReducedLoadAndVolume',
  weightKg: 97.5,
  reps: 8,
  sets: 3,
  plannedSets: 4,
  reasonDetails: ['RepeatedLimitSets', 'LoadReduced'],
}

describe('TargetBanner', () => {
  it('does not crash on an unexpected reason or missing last reps', () => {
    render(banner({ reason: 0, lastReps: undefined } as unknown as Partial<ExerciseTarget>))

    expect(screen.getByText('Add a rep')).toBeInTheDocument()
    expect(screen.getByText('Last time 60 kg ×')).toBeInTheDocument()
  })

  it('shows a new weight with last time and uses the target', async () => {
    const onUse = vi.fn()
    render(banner({}, { onUse }))

    expect(screen.getByText('New weight')).toBeInTheDocument()
    expect(screen.getByText('62.5 kg × 8')).toBeInTheDocument()
    expect(screen.getByText('Last time 60 kg × 12, 12, 12')).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Use target' }))
    expect(onUse).toHaveBeenCalledTimes(1)
  })

  it('asks for a weight the first time without a use button or a confidence level', () => {
    render(banner({ weightKg: null, reason: 'NoHistory', lastWeightKg: null, lastReps: [], confidence: null }))

    expect(screen.getByText('First time')).toBeInTheDocument()
    expect(screen.getByText('Pick a weight, aim for 8–12')).toBeInTheDocument()
    expect(screen.getByText('Target effort: Easy–Hard · 3+ to 1 left')).toBeInTheDocument()
    expect(
      screen.getByText('No logged sets yet. Pick a weight you can do in this range at the target effort.'),
    ).toBeInTheDocument()
    expect(screen.getByText('Rate each set after you log it. Later targets use your effort.')).toBeInTheDocument()
    expect(screen.queryByText(/confidence/i)).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Use target' })).not.toBeInTheDocument()
  })

  it('shows added weight on a bodyweight exercise', () => {
    render(
      banner({ reason: 'AddRep', weightKg: 10, lastWeightKg: 10, reps: 9, lastReps: [8, 8, 8] }, { bodyweight: true }),
    )

    expect(screen.getByText('Bodyweight + 10 kg × 9')).toBeInTheDocument()
    expect(screen.getByText('Last time Bodyweight + 10 kg × 8, 8, 8')).toBeInTheDocument()
  })

  it('does not ask for a weight the first time on a bodyweight exercise', () => {
    render(
      banner(
        { weightKg: null, reason: 'NoHistory', lastWeightKg: null, lastReps: [], confidence: null },
        { bodyweight: true },
      ),
    )

    expect(screen.getByText('Bodyweight, aim for 8–12')).toBeInTheDocument()
    expect(
      screen.getByText('No logged sets yet. Do reps in this range at the target effort. Extra weight is optional.'),
    ).toBeInTheDocument()
    expect(screen.queryByText(/Pick a weight/)).not.toBeInTheDocument()
  })

  it('shows the target effort and why the weight goes up', () => {
    const { rerender } = render(banner({ reasonDetails: ['TopOfRangeReached'] }))

    expect(screen.getByText('Your working sets reached 12 reps, so the weight goes up.')).toBeInTheDocument()

    rerender(
      banner({
        reason: 'IncreaseWeight',
        weightKg: 62.5,
        reps: 6,
        repsMin: 6,
        repsMax: 8,
        reasonDetails: ['TopOfRangeReached'],
      }),
    )

    expect(screen.getByText('Your working sets reached 8 reps, so the weight goes up.')).toBeInTheDocument()

    rerender(banner({ reasonDetails: ['EasierThanTargetEffort'] }, { effort: { rirMin: 2, rirMax: 2 } }))

    expect(screen.getByText('Target effort: Good · 2 left')).toBeInTheDocument()
    expect(
      screen.getByText('Your sets felt easier than your target effort, so the weight goes up.'),
    ).toBeInTheDocument()

    rerender(banner())

    expect(screen.getByText('The weight goes up.')).toBeInTheDocument()
  })

  it('asks for ratings after a long flat run without them', () => {
    render(
      banner({
        reason: 'AddRep',
        weightKg: 60,
        reps: 11,
        lastReps: [10, 10, 10],
        reasonDetails: ['FlatWithoutEffort'],
      }),
    )

    expect(
      screen.getByText(
        /Same weight\. Build up to 12 reps.*The same for several sessions\. Rate your sets, so the app can tell a plateau from sets that are too easy\./,
      ),
    ).toBeInTheDocument()
  })

  it('explains an added rep, also when lighter sets keep the weight', () => {
    const { rerender } = render(banner({ reason: 'AddRep', weightKg: 60, reps: 10, lastReps: [9, 9, 8] }))

    expect(
      screen.getByText('Same weight. Build up to 12 reps, or go heavier sooner if your sets feel easy.'),
    ).toBeInTheDocument()

    rerender(banner({ reason: 'AddRep', weightKg: 60, reps: 7, repsMin: 6, repsMax: 8, lastReps: [6, 6, 6] }))

    expect(
      screen.getByText('Same weight. Build up to 8 reps, or go heavier sooner if your sets feel easy.'),
    ).toBeInTheDocument()

    rerender(banner({ reason: 'AddRep', weightKg: 60, reps: 12 }))

    expect(screen.getByText('Same weight for now, because some lighter sets were a struggle.')).toBeInTheDocument()

    rerender(banner({ reason: 'AddRep', weightKg: 0, lastWeightKg: 0, reps: 11, lastReps: [11, 10, 9] }))

    expect(screen.getByText('Bodyweight × 11')).toBeInTheDocument()
    expect(screen.getByText('Aim for one more rep than your typical set.')).toBeInTheDocument()
  })

  it('says less help for an assisted exercise', () => {
    render(
      banner({
        reason: 'IncreaseWeight',
        weightKg: 35,
        lastWeightKg: 40,
        reps: 8,
        lastReps: [12, 12, 12],
        reasonDetails: ['TopOfRangeReached'],
        isAssisted: true,
      }),
    )

    expect(screen.getByText('All your sets reached the top of the range, so you get less help.')).toBeInTheDocument()
  })

  it('explains a first time in a rep range', () => {
    render(
      banner({
        reason: 'Hold',
        weightKg: 92.5,
        lastWeightKg: 100,
        reps: 8,
        lastReps: [5, 5, 5],
        reasonDetails: ['NewRepRange'],
      }),
    )

    expect(
      screen.getByText('First time in this rep range. The weight comes from your recent sets.'),
    ).toBeInTheDocument()
  })

  it('holds the weight and explains the big jump', () => {
    render(
      banner({
        reason: 'Hold',
        weightKg: 10,
        lastWeightKg: 10,
        reps: 16,
        lastReps: [16, 16, 16],
        reasonDetails: ['StepTooLarge'],
      }),
    )

    expect(
      screen.getByText('The next weight is a big jump. Keep this weight and these reps for now.'),
    ).toBeInTheDocument()
  })

  it('explains the big jump when the trend is stalled', () => {
    render(
      banner({
        reason: 'Stalled',
        weightKg: 10,
        lastWeightKg: 10,
        reps: 13,
        lastReps: [12, 12, 12],
        reasonDetails: ['StepTooLarge'],
      }),
    )

    expect(screen.getByText(/The next weight is a big jump. Add reps first./)).toBeInTheDocument()
  })

  it('explains that the next weight is a big jump', () => {
    render(
      banner({
        reason: 'AddRep',
        weightKg: 10,
        lastWeightKg: 10,
        reps: 13,
        lastReps: [12, 12, 12],
        reasonDetails: ['StepTooLarge'],
      }),
    )

    expect(screen.getByText('The next weight is a big jump. Add reps first.')).toBeInTheDocument()
  })

  it('welcomes you back after a long break', () => {
    render(
      banner({
        reason: 'Hold',
        weightKg: 90,
        lastWeightKg: 100,
        reps: 8,
        lastReps: [12, 12, 12],
        confidence: 'Low',
        confidenceReasons: ['LongBreak'],
      }),
    )

    expect(screen.getByText('Welcome back. Start lighter and build up again.')).toBeInTheDocument()
  })

  it.each([
    [
      ['RepsBelowRange', 'HarderThanTargetEffort'],
      'Not every set reached 8 reps. Hold this weight until you get 8 reps in every set.',
    ],
    [
      ['HarderThanTargetEffort', 'RepeatedLimitSets'],
      'Your sets felt harder than your target effort. Keep this weight until it feels easier.',
    ],
    [['RepeatedLimitSets'], 'More than one recent set was at your limit. Keep this weight until it feels easier.'],
    [[], 'Keep this weight until it feels easier.'],
  ] as const)('gives the cause of a hold for %j', (details, text) => {
    render(banner({ reason: 'Hold', reasonDetails: [...details] }))

    expect(screen.getByText(text)).toBeInTheDocument()
  })

  it('asks for the rep target in every set on a bodyweight hold', () => {
    render(banner({ reason: 'Hold', weightKg: 0, lastWeightKg: 0, reasonDetails: ['RepsBelowRange'] }))

    expect(
      screen.getByText('Not every set reached 8 reps. Repeat these reps until you get 8 reps in every set.'),
    ).toBeInTheDocument()
  })

  it('never says to keep the weight when a hold or stall lowers it, in pounds', () => {
    const lighter: Partial<ExerciseTarget> = {
      reason: 'Hold',
      weightKg: 95,
      lastWeightKg: 100,
      lastReps: [7, 7, 6],
      reasonDetails: ['RepsBelowRange', 'LoadReduced'],
    }
    const { rerender } = render(banner(lighter, { unit: WeightUnit.Pounds }))

    expect(screen.getByText('209.5 lbs × 8')).toBeInTheDocument()
    expect(screen.getByText('Last time 220.5 lbs × 7, 7, 6')).toBeInTheDocument()
    expect(
      screen.getByText('Not every set reached 8 reps. Use the lighter weight and build back up.'),
    ).toBeInTheDocument()
    expect(screen.queryByText(/same weight|keep this weight/i)).not.toBeInTheDocument()

    rerender(banner({ ...lighter, reason: 'Stalled' }, { unit: WeightUnit.Pounds }))

    expect(
      screen.getByText(
        'No clear progress over your recent sessions. Use the lighter weight and build back up. Open the coach after your workout for a plan.',
      ),
    ).toBeInTheDocument()
  })

  it('tells a stalled bodyweight exercise to repeat its reps', () => {
    render(
      banner({
        reason: 'Stalled',
        weightKg: 0,
        lastWeightKg: 0,
        reps: 10,
        reasonDetails: ['RepeatedLimitSets'],
      }),
    )

    expect(screen.getByText('Stalled')).toBeInTheDocument()
    expect(
      screen.getByText(
        'No clear progress over your recent sessions. Do fewer reps and stop with some left. Open the coach after your workout for a plan.',
      ),
    ).toBeInTheDocument()
  })

  it('gives no hold advice when a stalled target asks for more reps', () => {
    render(banner({ reason: 'Stalled', weightKg: 0, lastWeightKg: 0, reps: 11, reasonDetails: [] }))

    expect(
      screen.getByText('No clear progress over your recent sessions. Open the coach after your workout for a plan.'),
    ).toBeInTheDocument()
  })

  it.each([
    ['High', 3, [], ['Based on several consistent sessions with effort ratings.']],
    [
      'Low',
      1,
      ['FewSessions', 'EffortDataNotUsed'],
      ['Based on only a few sessions.', 'Rate your sets so targets can use your effort.'],
    ],
    [
      'Low',
      1,
      ['EffortDataNotUsed', 'LowerBoundOnly'],
      ['Based on weight and reps only.', 'Rate a set Good, Hard or Max when it feels that way.'],
    ],
    [
      'Medium',
      2,
      ['LimitedSessions', 'SparseEffortData'],
      ['Many recent sessions have no effort ratings.', 'Rate your sets so targets can use your effort.'],
    ],
    ['Medium', 2, ['LimitedSessions'], ['More logged sessions will make this firmer.']],
    [
      'Medium',
      2,
      ['NoHighQualitySets'],
      [
        'No recent set of 3–10 reps was rated Good, Hard or Max.',
        'Rate a set Good, Hard or Max when it feels that way.',
      ],
    ],
    ['Low', 1, ['EffortDataNotUsed', 'RepsTooHighForEffort'], ['Estimates above 12 reps are rough.']],
    [
      'Medium',
      2,
      ['InconsistentSessions'],
      ['Your recent sessions differ a lot.', 'Rate your sets so targets can use your effort.'],
    ],
  ] as const)('shows %s confidence with %i bars for %j', (confidence, bars, reasons, lines) => {
    const { container } = render(banner({ confidence, confidenceReasons: [...reasons] }))

    expect(screen.getByText(`${confidence} confidence`)).toBeInTheDocument()
    expect(container.querySelectorAll('.target-banner__meter i.is-on')).toHaveLength(bars)
    const shown = container.querySelectorAll('.target-banner__footer p:not(.target-banner__confidence)')
    expect([...shown].map((line) => line.textContent)).toEqual(lines)
  })

  it('shows no confidence level for bodyweight', () => {
    render(banner({ reason: 'AddRep', weightKg: 0, confidence: 'Low', confidenceReasons: ['NoEstimate'] }))

    expect(
      screen.getByText('Bodyweight targets follow your reps, so there is no confidence level.'),
    ).toBeInTheDocument()
    expect(screen.getByText('Rating your sets shows when to hold.')).toBeInTheDocument()
    expect(screen.queryByText('Low confidence')).not.toBeInTheDocument()
  })

  it('suggests fewer sets with the end of the lighter week and restores all sets', async () => {
    const onRestoreSets = vi.fn()
    render(banner(fewerSets, { onRestoreSets }))

    expect(screen.getByText('Fewer sets')).toBeInTheDocument()
    expect(screen.getByText('100 kg × 9 · 2 sets')).toBeInTheDocument()
    expect(
      screen.getByText('No clear progress over several sessions of hard sets. Keep the weight and do fewer sets.'),
    ).toBeInTheDocument()
    expect(screen.getByText(WEEK_NOTE)).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Do all 3 sets' }))

    expect(onRestoreSets).toHaveBeenCalledWith(3)
    expect(screen.getByText(WEEK_NOTE)).toHaveFocus()
  })

  it('says a lighter week starts with this session until one has been logged', () => {
    render(banner({ ...fewerSets, reliefEndsAt: null }))

    expect(screen.getByText('For one week from this session. Your saved workout keeps 3 sets.')).toBeInTheDocument()
  })

  it('keeps fewer sets at a lighter weight when the week already holds a lower load', () => {
    render(banner({ ...fewerSets, weightKg: 97.5, reasonDetails: ['LoadReduced'] }))

    expect(
      screen.getByText(
        'No clear progress over several sessions of hard sets. Use the lighter weight and do fewer sets.',
      ),
    ).toBeInTheDocument()
  })

  it('hides the restore button once all planned sets are on screen', () => {
    render(banner(fewerSets, { setCount: 3 }))

    expect(screen.queryByRole('button', { name: /Do all/ })).not.toBeInTheDocument()
  })

  it('explains a lighter day for the next session only', () => {
    render(banner(lighterDay, { setCount: 3 }))

    expect(screen.getByText('Lighter day')).toBeInTheDocument()
    expect(screen.getByText('97.5 kg × 8 · 3 sets')).toBeInTheDocument()
    expect(
      screen.getByText(
        'You reached your limit more than once in each of your last two sessions. Use less weight and fewer sets.',
      ),
    ).toBeInTheDocument()
    expect(
      screen.getByText('For your next session of this exercise only. Your saved workout keeps 4 sets.'),
    ).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Do all 4 sets' })).toBeInTheDocument()
  })

  it('only cuts sets on a bodyweight lighter day', () => {
    render(banner({ ...lighterDay, weightKg: 0, sets: 1, plannedSets: 2, reasonDetails: ['RepeatedLimitSets'] }))

    expect(screen.getByText('Bodyweight × 8 · 1 set')).toBeInTheDocument()
    expect(
      screen.getByText('You reached your limit more than once in each of your last two sessions. Do fewer sets.'),
    ).toBeInTheDocument()
  })

  it('only cuts the weight when one set is planned', () => {
    render(banner({ ...lighterDay, sets: 1, plannedSets: 1 }, { setCount: 1 }))

    expect(screen.getByText('97.5 kg × 8')).toBeInTheDocument()
    expect(
      screen.getByText('You reached your limit more than once in each of your last two sessions. Use less weight.'),
    ).toBeInTheDocument()
    expect(screen.getByText('For your next session of this exercise only.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Do all/ })).not.toBeInTheDocument()
  })
})

describe('TargetBanner readiness and fatigue', () => {
  const held: Partial<ExerciseTarget> = {
    reason: 'Hold',
    weightKg: 100,
    reps: 12,
    reasonDetails: [],
    modifiers: ['ReadinessHeldWeight', 'ReadinessRaisedEffort'],
    adjustedRirMin: 2,
    adjustedRirMax: 3,
  }

  it('explains a held weight jump and shows the raised target effort', () => {
    render(banner(held))

    expect(screen.getByText('Adjusted for low readiness')).toBeInTheDocument()
    expect(screen.getByText('The weight does not go up today.')).toBeInTheDocument()
    expect(screen.getByText('Stop with more reps left.')).toBeInTheDocument()
    expect(screen.getByText('Target effort: Easy–Good · 3+ to 2 left')).toBeInTheDocument()
    expect(screen.queryByText(/Keep this weight/)).not.toBeInTheDocument()
  })

  it('explains a held extra rep', () => {
    render(banner({ ...held, modifiers: ['ReadinessHeldReps'], adjustedRirMin: null, adjustedRirMax: null }))

    expect(screen.getByText('No extra rep today.')).toBeInTheDocument()
    expect(screen.queryByText('Stop with more reps left.')).not.toBeInTheDocument()
  })

  it.each(['IncreaseWeight', 'AddRep'] as const)('says that a strong trend keeps the step up on %s', (reason) => {
    render(
      banner({
        reason,
        modifiers: ['ReadinessKeptStep', 'ReadinessRaisedEffort'],
        adjustedRirMin: 2,
        adjustedRirMax: 3,
      }),
    )

    expect(screen.getByText('The next step still fits today, so it stays.')).toBeInTheDocument()
    expect(screen.getByText('Stop with more reps left.')).toBeInTheDocument()
  })

  it('does not claim a strong trend when only the effort was raised', () => {
    render(banner({ reason: 'AddRep', modifiers: ['ReadinessRaisedEffort'], adjustedRirMin: 2, adjustedRirMax: 3 }))

    expect(screen.getByText('Stop with more reps left.')).toBeInTheDocument()
    expect(screen.queryByText(/step up stays/)).not.toBeInTheDocument()
  })

  it('keeps the hold explanation when only the effort was raised', () => {
    render(
      banner({
        ...held,
        reasonDetails: ['RepsBelowRange'],
        modifiers: ['ReadinessRaisedEffort'],
      }),
    )

    expect(screen.getByText(/Not every set reached 8 reps/)).toBeInTheDocument()
    expect(screen.queryByText(/step up stays/)).not.toBeInTheDocument()
  })

  it('shows recent fatigue as context of a stall', () => {
    render(banner({ reason: 'Stalled', modifiers: ['RisingLoad', 'RepeatedFailures'] }))

    expect(screen.getByText('Recent fatigue')).toBeInTheDocument()
    expect(screen.getByText('Your training load this week is well above your usual week.')).toBeInTheDocument()
    expect(screen.getByText('You reached your limit on this exercise several times lately.')).toBeInTheDocument()
    expect(screen.getByText('Target effort: Easy–Hard · 3+ to 1 left')).toBeInTheDocument()
  })

  it('says the weight stays while the exercise keeps hurting', () => {
    render(banner({ reason: 'Hold', modifiers: ['JointAcheHeldWeight'] }))

    expect(screen.getByText('Joint ache')).toBeInTheDocument()
    expect(screen.getByText('The weight stays while this exercise keeps hurting.')).toBeInTheDocument()
  })

  it('shows no adjustment without modifiers', () => {
    render(banner({ modifiers: [] }))

    expect(screen.queryByText(/Adjusted for|Recent fatigue/)).not.toBeInTheDocument()
  })

  it('explains the low readiness deload offer', () => {
    render(
      banner({
        reason: 'Hold',
        deloadOffer: { trigger: 'DeclinesWithLowReadiness', sets: 2, weightKg: 90, reps: 6, rirMin: 2, rirMax: 3 },
      }),
    )

    expect(
      screen.getByText('Your last two sessions went down and you rated your readiness low today.'),
    ).toBeInTheDocument()
  })
})
