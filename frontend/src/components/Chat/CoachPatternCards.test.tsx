import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { sendChatMessage } from '../../api/chat'
import { ApiError } from '../../api/client'
import { applySuggestion, getPendingSuggestions, type CoachSuggestion } from '../../api/coach'
import { expectNoA11yViolations } from '../../test/a11y'
import { WeightUnit } from '../../api/auth'
import { AuthContext, type AuthApi } from '../../auth/AuthContext'
import { ChatWidget } from './ChatWidget'
import { stepLabel } from './stepLabel'

vi.mock('../../api/chat', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../../api/chat')>()),
  sendChatMessage: vi.fn(),
}))
vi.mock('../../api/coach')
vi.mock('../../lib/workoutsChanged', () => ({ announceWorkoutsChanged: vi.fn() }))

const evidence: NonNullable<CoachSuggestion['evidence']> = {
  comparableSessions: 5,
  repeatedDeclines: false,
  failureSets: 6,
  setsWithEffort: 16,
  failureWindowDays: 28,
  risingLoad: true,
  confidence: 'High',
  jointAche: false,
}

const base: CoachSuggestion = {
  id: 'c1',
  kind: 'ExerciseChange',
  workoutId: 'w1',
  workoutName: 'Legs',
  exerciseId: 'e1',
  exerciseName: 'Squat',
  targetSets: 3,
  repsMin: null,
  repsMax: null,
  weightStepKg: null,
  currentTargetSets: 4,
  currentRepsMin: 8,
  currentRepsMax: 12,
  currentWeightStepKg: 2.5,
  currentRirMin: 0,
  currentRirMax: 1,
  exercises: [],
  scheduledDays: [],
  sessionCount: 0,
  rationale: 'One set less.',
  status: 'Pending',
  basis: 'Pattern',
  pattern: 'StalledAtLimit',
  evidence,
}

async function showCard(suggestion: CoachSuggestion, name: string, unit: WeightUnit = WeightUnit.Kilograms) {
  vi.mocked(sendChatMessage).mockResolvedValue({ reply: 'Here.', workoutsChanged: false, suggestions: [suggestion] })
  vi.mocked(getPendingSuggestions).mockResolvedValue({ items: [suggestion], page: 1, pageSize: 100, totalCount: 1 })
  const user = userEvent.setup()
  render(
    <AuthContext.Provider value={{ user: { weightUnit: unit } } as AuthApi}>
      <ChatWidget owner="ana" hidden={false} />
    </AuthContext.Provider>,
  )
  await user.click(screen.getByRole('button', { name: 'Open GymRat Coach' }))
  await user.type(screen.getByRole('textbox'), 'Help{Enter}')
  return { user, card: await screen.findByRole('region', { name }) }
}

describe('Coach pattern cards', () => {
  it.each([
    [5, '10 lb'],
    [2.5, '5 lb'],
    [2.268, '5 lb'],
    [2, '2.5 lb'],
    [1.25, '2.5 lb'],
    [1.134, '2.5 lb'],
    [1, '1 lb'],
    [0.5, '1 lb'],
  ])('shows a step of %s kg as %s for a user in pounds', (kg, label) => {
    expect(stepLabel(kg, WeightUnit.Pounds)).toBe(label)
  })

  it('shows the exercise card step in pounds', async () => {
    const { card } = await showCard(
      { ...base, targetSets: null, currentWeightStepKg: 2.5, weightStepKg: 1.134 },
      'Suggested change for Squat · Legs',
      WeightUnit.Pounds,
    )

    expect(within(card).getByText('Step').nextElementSibling).toHaveTextContent('5 lb → 2.5 lb')
  })

  it('shows no step row for a pounds user when the current step is missing', async () => {
    const { card } = await showCard(
      { ...base, targetSets: null, currentWeightStepKg: null, weightStepKg: 1.134 },
      'Suggested change for Squat · Legs',
      WeightUnit.Pounds,
    )

    expect(within(card).queryByText('Step')).not.toBeInTheDocument()
  })

  it('shows the replacement card steps in pounds', async () => {
    const row = {
      exerciseId: 'e1',
      exerciseName: 'Bench press',
      targetSets: 4,
      previousTargetSets: null,
      repsMin: 8,
      previousRepsMin: null,
      repsMax: 12,
      previousRepsMax: null,
      weightStepKg: 1.134,
      previousWeightStepKg: 2.5,
      position: 1,
      previousPosition: null,
      change: 'Kept' as const,
    }
    const added = {
      ...row,
      exerciseId: 'e2',
      exerciseName: 'Dips',
      weightStepKg: 2.268,
      previousWeightStepKg: null,
      change: 'Added' as const,
    }
    const { card } = await showCard(
      { ...base, kind: 'ReplaceExercises', exercises: [row, added] },
      'Proposed change for Legs',
      WeightUnit.Pounds,
    )

    expect(card.textContent).toContain('Weight step from 5 →  to 2.5 lb')
    expect(card.textContent).toContain('5 lb step')
  })

  it('shows kilograms as they are', () => {
    expect(stepLabel(1.25, WeightUnit.Kilograms)).toBe('1.25 kg')
  })

  beforeEach(() => {
    vi.mocked(applySuggestion).mockResolvedValue(undefined)
  })

  afterEach(() => {
    sessionStorage.clear()
    vi.resetAllMocks()
  })

  it('shows the engine evidence and confidence above the coach rationale', async () => {
    const { card } = await showCard(base, 'Suggested change for Squat · Legs')

    expect(within(card).getByText('From your training')).toBeInTheDocument()
    expect(within(card).getByText('Stalled while your sets are hard')).toBeInTheDocument()
    expect(within(card).getByText('No clear progress over 5 comparable sessions.')).toBeInTheDocument()
    expect(within(card).getByText('6 of 16 sets with effort in the last 28 days were Max.')).toBeInTheDocument()
    expect(within(card).getByText('Your training load was up in the last 7 days.')).toBeInTheDocument()
    expect(within(card).getByText('High')).toBeInTheDocument()
    await expectNoA11yViolations()
  })

  it.each<[NonNullable<CoachSuggestion['pattern']>, Partial<typeof evidence>, string]>([
    ['StalledAtLimit', { repeatedDeclines: true }, 'Your recent sessions went down while the effort stayed high.'],
    ['Stalled', { failureSets: 1, setsWithEffort: 3 }, '1 of 3 sets with effort in the last 28 days was Max.'],
    ['DecliningAtLimit', {}, 'Your latest session was below your earlier ones.'],
    ['FrequentFailure', { failureSets: 0, risingLoad: false }, 'Often at Max effort'],
  ])('words the %s evidence', async (pattern, change, line) => {
    const { card } = await showCard(
      { ...base, pattern, evidence: { ...evidence, ...change } },
      'Suggested change for Squat · Legs',
    )

    expect(within(card).getByText(line)).toBeInTheDocument()
  })

  it('shows a raised target effort in the words of the workout editor', async () => {
    const { card } = await showCard(
      { ...base, targetSets: null, rirMin: 1, rirMax: 2, pattern: 'FrequentFailure' },
      'Suggested change for Squat · Legs',
    )

    expect(within(card).getByText('Target effort')).toBeInTheDocument()
    expect(card.querySelector('dd')?.textContent).toMatch(/1 to 0.*→.*2 to 1/)
  })

  it('shows a swap with the new exercise and applies it', async () => {
    const swap: CoachSuggestion = {
      ...base,
      kind: 'SwapExercise',
      targetSets: null,
      weightStepKg: 2,
      newExerciseId: 'e2',
      newExerciseName: 'Hack Squat',
    }
    const { card, user } = await showCard(swap, 'Suggested swap for Squat · Legs')

    expect(within(card).getByText('Hack Squat')).toBeInTheDocument()
    expect(within(card).queryByText('Step')).not.toBeInTheDocument()
    await user.click(within(card).getByRole('button', { name: 'Swap' }))

    expect(applySuggestion).toHaveBeenCalledWith('c1')
    expect(await within(card).findByText('Applied')).toBeInTheDocument()
  })

  it('shows the numbers of the offered deload', async () => {
    const deload: CoachSuggestion = {
      ...base,
      kind: 'Deload',
      targetSets: null,
      pattern: 'DeloadOffered',
      evidence: {
        ...evidence,
        deload: { trigger: 'RepeatedDeclines', sets: 2, weightKg: 90, reps: 6, rirMin: 2, rirMax: 3 },
      },
    }
    const { card } = await showCard(deload, 'Suggested deload for Squat · Legs')

    expect(within(card).getByText('2 sets × 6 at 90 kg')).toBeInTheDocument()
    expect(within(card).getByText('The app offers a deload')).toBeInTheDocument()
    expect(within(card).getByText('Your last two sessions went down while the effort stayed high.')).toBeInTheDocument()
    expect(within(card).getByText('Your saved workout does not change.')).toBeInTheDocument()
    expect(within(card).getByRole('button', { name: 'Start deload' })).toBeEnabled()
  })

  it('explains a repeated joint ache without naming a cause', async () => {
    const ache: CoachSuggestion = {
      ...base,
      kind: 'SwapExercise',
      pattern: 'RepeatedJointAche',
      evidence: { ...evidence, jointAche: true },
    }
    const { card } = await showCard(ache, 'Suggested swap for Squat · Legs')

    expect(within(card).getByText('You noted joint ache or soreness again')).toBeInTheDocument()
    expect(within(card).getByText(/a doctor or physiotherapist can/)).toBeInTheDocument()
  })

  it('marks a change without a pattern as the request of the user and quotes their message', async () => {
    const requested: CoachSuggestion = {
      ...base,
      basis: 'UserRequest',
      pattern: null,
      userMessage: 'Drop a set from my squats',
      evidence: { ...evidence, confidence: 'Low' },
    }
    const { card } = await showCard(requested, 'Suggested change for Squat · Legs')

    expect(within(card).getByText('Your request')).toBeInTheDocument()
    expect(within(card).getByText('No pattern in your logs supports this change.')).toBeInTheDocument()
    expect(within(card).getByText('Drop a set from my squats')).toBeInTheDocument()
    expect(within(card).queryByText('From your training')).not.toBeInTheDocument()
    expect(within(card).getByText('Low')).toBeInTheDocument()
  })

  it('quotes the request on a replacement card', async () => {
    const replacement: CoachSuggestion = {
      ...base,
      kind: 'ReplaceExercises',
      basis: 'UserRequest',
      pattern: null,
      evidence: null,
      userMessage: 'Swap the dips for flies',
    }
    const { card } = await showCard(replacement, 'Proposed change for Legs')

    expect(within(card).getByText('Swap the dips for flies')).toBeInTheDocument()
    expect(within(card).queryByText('No pattern in your logs supports this change.')).not.toBeInTheDocument()
  })

  it('explains that the training changed when the pattern is gone at apply time', async () => {
    vi.mocked(applySuggestion).mockRejectedValue(
      new ApiError(400, 'Outdated.', 'BLException_CoachService_SuggestionOutdated'),
    )
    const { card, user } = await showCard(base, 'Suggested change for Squat · Legs')

    await user.click(within(card).getByRole('button', { name: 'Apply' }))

    expect(await within(card).findByText('No longer available')).toBeInTheDocument()
    expect(
      within(card).getByText('Your training changed after this was suggested. Ask the coach again.'),
    ).toBeInTheDocument()
  })
})
