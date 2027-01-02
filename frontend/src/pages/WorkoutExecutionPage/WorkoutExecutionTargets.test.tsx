import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Exercise } from '../../api/exercises'
import { WeightUnit } from '../../api/auth'
import {
  finishSession,
  getActiveSession,
  getLastSession,
  getTargets,
  saveExerciseSets,
  startSession,
  type ExerciseTarget,
  getPendingRating,
} from '../../api/sessions'
import { noPendingRating } from '../../test/pendingRating'
import { getSplit } from '../../api/split'
import { getWorkout, getWorkoutSummaries, type Workout, type WorkoutSummary } from '../../api/workouts'
import { AuthContext, type AuthApi } from '../../auth/AuthContext'
import { ToastProvider } from '../../components/ui/Toast'
import { WorkoutExecutionPage } from './WorkoutExecutionPage'
import { expectNoA11yViolations } from '../../test/a11y'
import { loadAdjustment } from '../../test/loadAdjustment'
import { setButton } from '../../test/setButton'

vi.mock('../../api/sessions')
vi.mock('../../api/split')
vi.mock('../../api/workouts')

const push: WorkoutSummary = { id: 'w1', name: 'Push day', exerciseCount: 2, mainMuscles: ['Chest'] }

function exercise(id: string, name: string): Exercise {
  return {
    id,
    name,
    mainMuscle: 'Chest',
    secondaryMuscles: [],
    equipment: 'Barbell',
    difficulty: 'Beginner',
    movementPattern: 'Push',
    description: null,
    setup: 'Set up.',
    execution: 'Do it.',
    youtubeLink: null,
    isCustom: false,
    isArchived: false,
    note: null,
  }
}

const workout: Workout = {
  id: 'w1',
  name: 'Push day',
  exercises: [
    {
      order: 1,
      targetSets: 2,
      repsMin: 8,
      repsMax: 12,
      rirMin: 1,
      rirMax: 3,
      weightStepKg: 2.5,
      exercise: exercise('e1', 'Bench Press'),
    },
    {
      order: 2,
      targetSets: 1,
      repsMin: 8,
      repsMax: 12,
      rirMin: 1,
      rirMax: 3,
      weightStepKg: 2.5,
      exercise: exercise('e2', 'Cable Fly'),
    },
  ],
}

const benchTarget: ExerciseTarget = {
  order: 1,
  exerciseId: 'e1',
  sets: 2,
  repsMin: 8,
  repsMax: 12,
  weightKg: 62.5,
  reps: 8,
  reason: 'IncreaseWeight',
  lastWeightKg: 60,
  lastReps: [12, 12],
}

const authValue: AuthApi = {
  status: 'authenticated',
  sessionExpired: false,
  user: {
    id: 'u1',
    firstName: 'Rafael',
    lastName: null,
    email: 'r@example.com',
    weightUnit: WeightUnit.Kilograms,
    defaultRestTimeSeconds: 60,
    trainingLevel: null,
  },
  login: vi.fn(),
  register: vi.fn(),
  logout: vi.fn(),
  updateSettings: vi.fn(),
}

function todayDays() {
  const jsDay = new Date().getDay()
  const today = jsDay === 0 ? 7 : jsDay
  return [1, 2, 3, 4, 5, 6, 7].map((day) => ({ day, workout: day === today ? push : null }))
}

function renderPage(weightUnit: WeightUnit = WeightUnit.Kilograms) {
  return render(
    <MemoryRouter initialEntries={['/workout']}>
      <AuthContext.Provider value={{ ...authValue, user: authValue.user && { ...authValue.user, weightUnit } }}>
        <ToastProvider>
          <Routes>
            <Route path="workout/:sessionId?" element={<WorkoutExecutionPage />} />
          </Routes>
        </ToastProvider>
      </AuthContext.Provider>
    </MemoryRouter>,
  )
}

async function startToday(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole('button', { name: 'Start workout' }))
  await screen.findByText('Exercise 1 of 2')
}

describe('WorkoutExecutionPage targets and effort', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  beforeEach(() => {
    vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)
    vi.mocked(getSplit).mockResolvedValue(todayDays())
    vi.mocked(getWorkoutSummaries).mockResolvedValue({ items: [push], page: 1, pageSize: 100, totalCount: 1 })
    vi.mocked(getWorkout).mockResolvedValue(workout)
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: null,
      startedAt: null,
      durationSeconds: null,
      exercises: [],
    })
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: null,
      workoutId: null,
      startedAt: null,
      readiness: null,
      exercises: [],
    })
    vi.mocked(getTargets).mockResolvedValue([benchTarget])
    vi.mocked(startSession).mockResolvedValue({ id: 's1' })
    vi.mocked(saveExerciseSets).mockResolvedValue(undefined)
    vi.mocked(finishSession).mockResolvedValue(undefined)
  })

  afterEach(() => {
    vi.resetAllMocks()
  })

  it('shows the target, fills it, records effort and an extra set, and sends the served target', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    const banner = screen.getByRole('region', { name: "Today's target" })
    expect(within(banner).getByText('62.5 kg × 8')).toBeInTheDocument()
    expect(within(banner).getByText('Target effort: Easy–Hard · 3+ to 1 left')).toBeInTheDocument()
    expect(screen.getByLabelText('Set 1 weight')).toHaveAttribute('placeholder', '62.5')

    await user.click(within(banner).getByRole('button', { name: 'Use target' }))
    expect(screen.getByLabelText('Set 2 weight')).toHaveValue('62.5')
    expect(screen.getByLabelText('Set 2 reps')).toHaveValue(8)

    await user.click(setButton(1))
    await user.click(
      within(screen.getByRole('group', { name: 'Effort for set 1' })).getByRole('button', { name: 'Hard' }),
    )
    await user.click(screen.getByRole('button', { name: 'Add set' }))
    expect(screen.getByLabelText('Set 3 weight')).toHaveValue('62.5')
    await user.click(screen.getByRole('button', { name: 'Remove last' }))
    expect(screen.queryByLabelText('Set 3 weight')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Add set' }))

    await user.click(screen.getByRole('button', { name: 'Next' }))

    await screen.findByText('Exercise 2 of 2')
    expect(saveExerciseSets).toHaveBeenCalledWith(
      's1',
      'e1',
      [{ reps: 8, weightKg: 62.5, repsInReserve: 1 }],
      {
        weightKg: 62.5,
        reps: 8,
        reason: 'IncreaseWeight',
      },
      expect.anything(),
    )
    expect(screen.queryByRole('region', { name: "Today's target" })).not.toBeInTheDocument()
  })

  it('starts with the suggested set count, restores the planned sets and sends the served reason', async () => {
    vi.mocked(getTargets).mockResolvedValue([
      { ...benchTarget, reason: 'ReducedVolume', sets: 1, plannedSets: 2, reliefEndsAt: '2026-12-08T12:00:00Z' },
    ])
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    expect(screen.getByText('62.5 kg × 8 · 1 set')).toBeInTheDocument()
    expect(screen.queryByLabelText('Set 2 weight')).not.toBeInTheDocument()
    await expectNoA11yViolations()

    await user.click(screen.getByRole('button', { name: 'Do all 2 sets' }))

    expect(screen.getByLabelText('Set 2 weight')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Do all 2 sets' })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Log 62.5 kg × 8' }))

    expect(saveExerciseSets).toHaveBeenCalledWith(
      's1',
      'e1',
      [{ reps: 8, weightKg: 62.5 }],
      {
        weightKg: 62.5,
        reps: 8,
        reason: 'ReducedVolume',
      },
      expect.anything(),
    )
  })

  it('keeps the suggested set count when a session is resumed', async () => {
    vi.mocked(getTargets).mockResolvedValue([
      { ...benchTarget, reason: 'ReducedLoadAndVolume', sets: 1, plannedSets: 2 },
    ])
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: 's1',
      workoutId: 'w1',
      startedAt: new Date().toISOString(),
      readiness: null,
      exercises: [],
    })
    render(
      <MemoryRouter initialEntries={['/workout/s1']}>
        <AuthContext.Provider value={authValue}>
          <ToastProvider>
            <Routes>
              <Route path="workout/:sessionId?" element={<WorkoutExecutionPage />} />
            </Routes>
          </ToastProvider>
        </AuthContext.Provider>
      </MemoryRouter>,
    )

    expect(await screen.findByLabelText('Set 1 weight')).toBeInTheDocument()
    expect(screen.queryByLabelText('Set 2 weight')).not.toBeInTheDocument()
  })

  it('logs a set that matches the target with one tap', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await user.click(screen.getByRole('button', { name: 'Log 62.5 kg × 8' }))

    expect(saveExerciseSets).toHaveBeenCalledWith(
      's1',
      'e1',
      [{ reps: 8, weightKg: 62.5 }],
      {
        weightKg: 62.5,
        reps: 8,
        reason: 'IncreaseWeight',
      },
      expect.anything(),
    )
    expect(screen.getByRole('group', { name: 'Set 2' })).toBeInTheDocument()
    expect(screen.queryByRole('group', { name: 'Set 1' })).not.toBeInTheDocument()
  })

  it('moves the weight by the exercise step and the reps by one', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await user.click(screen.getByRole('button', { name: 'Increase set 1 weight by 2.5 kg' }))
    expect(screen.getByLabelText('Set 1 weight')).toHaveValue('65')
    await user.click(screen.getByRole('button', { name: 'Decrease set 1 reps' }))
    expect(screen.getByLabelText('Set 1 reps')).toHaveValue(7)
    await user.click(screen.getByRole('button', { name: 'Increase set 1 reps' }))
    await user.click(screen.getByRole('button', { name: 'Decrease set 1 weight by 2.5 kg' }))
    await user.click(screen.getByRole('button', { name: 'Decrease set 1 weight by 2.5 kg' }))

    await user.click(screen.getByRole('button', { name: 'Log 60 kg × 8' }))

    expect(saveExerciseSets).toHaveBeenCalledWith(
      's1',
      'e1',
      [{ reps: 8, weightKg: 60 }],
      expect.anything(),
      expect.anything(),
    )
  })

  it('moves the weight by the step learned for the exercise', async () => {
    vi.mocked(getTargets).mockResolvedValue([{ ...benchTarget, weightKg: 110, weightStepKg: 5 }])
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await user.click(screen.getByRole('button', { name: 'Decrease set 1 weight by 5 kg' }))

    expect(screen.getByLabelText('Set 1 weight')).toHaveValue('105')
  })

  it('carries the weight of the first set to the next one the first time', async () => {
    vi.mocked(getTargets).mockResolvedValue([
      { ...benchTarget, weightKg: null, reason: 'NoHistory', lastWeightKg: null, lastReps: [] },
    ])
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await user.type(screen.getByLabelText('Set 1 weight'), '110')
    await user.click(screen.getByRole('button', { name: 'Log 110 kg × 8' }))

    expect(screen.getByLabelText('Set 2 weight')).toHaveAttribute('placeholder', '110')
    expect(screen.getByRole('button', { name: 'Log 110 kg × 8' })).toBeInTheDocument()
  })

  it('toggles an effort off again and disables remove once the last set is done', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await user.type(screen.getByLabelText('Set 1 weight'), '60')
    await user.type(screen.getByLabelText('Set 1 reps'), '8')
    await user.click(setButton(1))
    const effort = within(screen.getByRole('group', { name: 'Effort for set 1' }))
    await user.click(effort.getByRole('button', { name: 'Max' }))
    await user.click(screen.getByRole('button', { name: 'Effort: Max, set 1' }))
    const reopened = within(screen.getByRole('group', { name: 'Effort for set 1' }))
    expect(reopened.getByRole('button', { name: 'Max' })).toHaveAttribute('aria-pressed', 'true')
    await user.click(reopened.getByRole('button', { name: 'Max' }))
    expect(
      within(screen.getByRole('group', { name: 'Effort for set 1' })).getByRole('button', { name: 'Max' }),
    ).toHaveAttribute('aria-pressed', 'false')

    await user.click(screen.getByRole('button', { name: 'Remove last' }))
    expect(screen.getByRole('button', { name: 'Remove last' })).toBeDisabled()
  })

  it('saves an effort picked before completing a set and an effort changed afterwards', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await user.type(screen.getByLabelText('Set 1 weight'), '60')
    await user.type(screen.getByLabelText('Set 1 reps'), '8')
    await user.click(
      within(screen.getByRole('group', { name: 'Effort for set 1' })).getByRole('button', { name: 'Good' }),
    )
    await user.click(setButton(1))

    await vi.waitFor(() =>
      expect(saveExerciseSets).toHaveBeenLastCalledWith(
        's1',
        'e1',
        [{ reps: 8, weightKg: 60, repsInReserve: 2 }],
        {
          weightKg: 62.5,
          reps: 8,
          reason: 'IncreaseWeight',
        },
        expect.anything(),
      ),
    )

    await user.click(screen.getByRole('button', { name: 'Effort: Good, set 1' }))
    await user.click(
      within(screen.getByRole('group', { name: 'Effort for set 1' })).getByRole('button', { name: 'Max' }),
    )

    await vi.waitFor(() =>
      expect(saveExerciseSets).toHaveBeenLastCalledWith(
        's1',
        'e1',
        [{ reps: 8, weightKg: 60, repsInReserve: 0 }],
        expect.anything(),
        expect.anything(),
      ),
    )
  })

  it('starts without targets when they cannot be loaded', async () => {
    vi.mocked(getTargets).mockRejectedValue(new Error('boom'))
    const user = userEvent.setup()
    renderPage()

    await startToday(user)

    expect(screen.queryByRole('region', { name: "Today's target" })).not.toBeInTheDocument()
    expect(screen.getByLabelText('Set 1 weight')).toHaveAttribute('placeholder', '-')
  })

  async function logAtLimit(user: ReturnType<typeof userEvent.setup>) {
    vi.mocked(getTargets).mockResolvedValue([{ ...benchTarget, setAdjustment: loadAdjustment }])
    renderPage()
    await startToday(user)
    await user.click(
      within(screen.getByRole('group', { name: 'Effort for set 1' })).getByRole('button', { name: 'Max' }),
    )
    await user.click(setButton(1))
  }

  const advice = () => screen.queryByRole('group', { name: 'Load advice' })

  it('suggests a lighter load on the next set and applies it only on a tap, without touching done sets', async () => {
    const user = userEvent.setup()
    await logAtLimit(user)

    expect(advice()).toHaveTextContent(
      'Set 1 left fewer reps in reserve than your target. Try 60 kg x 8 for the remaining sets.',
    )
    expect(screen.getByLabelText('Set 2 weight')).toHaveValue('')
    expect(screen.getByText(/You reached your limit early, on set 1\./)).toBeInTheDocument()
    await expectNoA11yViolations()
    const saves = vi.mocked(saveExerciseSets).mock.calls.length

    await user.click(screen.getByRole('button', { name: 'Use 60 kg' }))

    expect(screen.getByLabelText('Set 2 weight')).toHaveValue('60')
    expect(screen.getByLabelText('Set 1 weight')).toHaveValue('62.5')
    expect(advice()).not.toBeInTheDocument()
    expect(setButton(2)).toHaveFocus()
    expect(saveExerciseSets).toHaveBeenCalledTimes(saves)

    await user.click(setButton(2))

    await vi.waitFor(() =>
      expect(saveExerciseSets).toHaveBeenLastCalledWith(
        's1',
        'e1',
        [
          { reps: 8, weightKg: 62.5, repsInReserve: 0 },
          { reps: 8, weightKg: 60 },
        ],
        expect.anything(),
        expect.anything(),
      ),
    )
  })

  it('keeps the lifted weight on Keep and asks again when the effort changes', async () => {
    const user = userEvent.setup()
    await logAtLimit(user)

    await user.click(screen.getByRole('button', { name: 'Keep 62.5 kg' }))

    expect(screen.getByLabelText('Set 2 weight')).toHaveValue('62.5')
    expect(advice()).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Effort: Max, set 1' }))
    const effort = within(screen.getByRole('group', { name: 'Effort for set 1' }))
    await user.click(effort.getByRole('button', { name: 'Max' }))

    expect(advice()).toHaveTextContent('Low confidence: set 1 has no effort rating')
    expect(screen.queryByText(/You reached your limit early/)).not.toBeInTheDocument()

    await user.click(effort.getByRole('button', { name: 'Max' }))

    expect(screen.getByRole('button', { name: 'Use 60 kg' })).toBeInTheDocument()
  })

  it('asks again after a set is undone and logged again', async () => {
    const user = userEvent.setup()
    await logAtLimit(user)
    await user.click(screen.getByRole('button', { name: 'Keep 62.5 kg' }))

    await user.click(screen.getByRole('button', { name: 'Undo set 1' }))
    expect(advice()).not.toBeInTheDocument()
    expect(screen.queryByText(/You reached your limit early/)).not.toBeInTheDocument()
    await user.click(setButton(1))

    expect(advice()).toBeInTheDocument()
  })

  it('works out the advice and the early limit again from the saved sets on resume', async () => {
    vi.mocked(getTargets).mockResolvedValue([{ ...benchTarget, setAdjustment: loadAdjustment }])
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: 's1',
      workoutId: 'w1',
      startedAt: new Date().toISOString(),
      readiness: null,
      exercises: [{ exerciseId: 'e1', sets: [{ setNumber: 1, reps: 7, weightKg: 62.5, repsInReserve: 0 }] }],
    })

    renderPage()

    expect(await screen.findByRole('group', { name: 'Load advice' })).toHaveTextContent(
      'Set 1 fell short of 8 reps. Try 57.5 kg x 8 for the remaining sets.',
    )
    expect(screen.getByText(/You reached your limit early, on set 1\./)).toBeInTheDocument()
    expect(saveExerciseSets).not.toHaveBeenCalled()
  })

  async function logRated(
    user: ReturnType<typeof userEvent.setup>,
    { weight, reps, effort, unit = 'kg' }: { weight: string; reps: string; effort: string; unit?: string },
  ) {
    await user.type(screen.getByRole('textbox', { name: 'Set 1 weight' }), weight)
    await user.type(screen.getByRole('spinbutton', { name: 'Set 1 reps' }), reps)
    await user.click(
      within(screen.getByRole('group', { name: 'Effort for set 1' })).getByRole('button', { name: effort }),
    )
    await user.click(screen.getByRole('button', { name: `Log ${weight} ${unit} × ${reps}` }))
  }

  async function startWithRules(user: ReturnType<typeof userEvent.setup>, unit: WeightUnit = WeightUnit.Kilograms) {
    vi.mocked(getTargets).mockResolvedValue([{ ...benchTarget, setAdjustment: loadAdjustment }])
    renderPage(unit)
    await startToday(user)
  }

  const announcement = () => screen.getByRole('status', { name: 'Load advice announcement' })

  it('prefills the lifted weight after a set at a different weight, with no keep advice', async () => {
    const user = userEvent.setup()
    await startWithRules(user)

    await logRated(user, { weight: '55', reps: '10', effort: 'Good' })

    expect(advice()).not.toBeInTheDocument()
    expect(screen.getByRole('textbox', { name: 'Set 2 weight' })).toHaveAttribute('placeholder', '55')
  })

  it('shows no keep advice when the placeholder already holds the lifted weight', async () => {
    const user = userEvent.setup()
    await startWithRules(user)

    await logRated(user, { weight: '62.5', reps: '10', effort: 'Good' })

    expect(screen.getByRole('group', { name: 'Set 2' })).toBeInTheDocument()
    expect(advice()).not.toBeInTheDocument()
  })

  it('suggests and fills a heavier load after an easy set', async () => {
    const user = userEvent.setup()
    await startWithRules(user)

    await logRated(user, { weight: '60', reps: '9', effort: 'Easy' })

    expect(advice()).toHaveTextContent('Set 1 left 3 or more reps in reserve. Try 62.5 kg x 8 for the remaining sets.')
    expect(announcement()).toHaveTextContent('Try 62.5 kg x 8')

    await user.click(screen.getByRole('button', { name: 'Use 62.5 kg' }))

    expect(screen.getByRole('textbox', { name: 'Set 2 weight' })).toHaveValue('62.5')
  })

  it('explains a step down that is too big and offers the lifted weight when the next set differs', async () => {
    const user = userEvent.setup()
    vi.mocked(getTargets).mockResolvedValue([{ ...benchTarget, weightKg: 3.5, setAdjustment: loadAdjustment }])
    renderPage()
    await startToday(user)

    await logRated(user, { weight: '6', reps: '6', effort: 'Max' })

    expect(advice()).toHaveTextContent('Set 1 was too heavy for your target. A step down is too big at this weight.')
    expect(announcement()).toHaveTextContent('A step down is too big at this weight.')
    expect(within(advice() as HTMLElement).getAllByRole('button')).toHaveLength(1)

    await user.click(screen.getByRole('button', { name: 'Use 6 kg' }))

    expect(screen.getByRole('textbox', { name: 'Set 2 weight' })).toHaveValue('6')
  })

  it('shows no button for a step down that is too big when the next set has the same weight', async () => {
    vi.mocked(getTargets).mockResolvedValue([{ ...benchTarget, weightKg: 6, setAdjustment: loadAdjustment }])
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await logRated(user, { weight: '6', reps: '6', effort: 'Max' })

    expect(advice()).toHaveTextContent('A step down is too big at this weight.')
    expect(within(advice() as HTMLElement).queryByRole('button')).not.toBeInTheDocument()
  })

  it('gives the advice in pounds with the pound step', async () => {
    const user = userEvent.setup()
    await startWithRules(user, WeightUnit.Pounds)

    await logRated(user, { weight: '135', reps: '8', effort: 'Max', unit: 'lbs' })

    expect(advice()).toHaveTextContent(
      'Set 1 left fewer reps in reserve than your target. Try 130 lbs x 8 for the remaining sets.',
    )
    expect(screen.getByRole('button', { name: 'Keep 135 lbs' })).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Use 130 lbs' }))

    expect(screen.getByRole('textbox', { name: 'Set 2 weight' })).toHaveValue('130')
  })

  it('has no accessibility violations', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await expectNoA11yViolations()
  })
})
