import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { WeightUnit } from '../../api/auth'
import { acceptDeload, declineDeload, endDeload } from '../../api/deloads'
import {
  getActiveSession,
  getLastSession,
  getPendingRating,
  getTargets,
  saveExerciseSets,
  startSession,
  type ExerciseTarget,
} from '../../api/sessions'
import { getSplit } from '../../api/split'
import { getWorkout, getWorkoutSummaries, type Workout, type WorkoutSummary } from '../../api/workouts'
import { AuthContext, type AuthApi } from '../../auth/AuthContext'
import { ToastProvider } from '../../components/ui/Toast'
import { expectNoA11yViolations } from '../../test/a11y'
import { noPendingRating } from '../../test/pendingRating'
import { setButton } from '../../test/setButton'
import { WorkoutExecutionPage } from './WorkoutExecutionPage'

vi.mock('../../api/deloads')
vi.mock('../../api/sessions')
vi.mock('../../api/split')
vi.mock('../../api/workouts')

const push: WorkoutSummary = { id: 'w1', name: 'Push day', exerciseCount: 1, mainMuscles: ['Chest'] }

const workout: Workout = {
  id: 'w1',
  name: 'Push day',
  exercises: [
    {
      order: 1,
      targetSets: 3,
      repsMin: 8,
      repsMax: 12,
      rirMin: 1,
      rirMax: 3,
      weightStepKg: 2.5,
      exercise: {
        id: 'e1',
        name: 'Bench Press',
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
      },
    },
  ],
}

const offered: ExerciseTarget = {
  order: 1,
  exerciseId: 'e1',
  sets: 3,
  plannedSets: 3,
  repsMin: 8,
  repsMax: 12,
  weightKg: 100,
  reps: 9,
  reason: 'Stalled',
  lastWeightKg: 100,
  lastReps: [8, 8, 8],
  deloadOffer: { trigger: 'RepeatedDeclines', sets: 2, weightKg: 90, reps: 6, rirMin: 2, rirMax: 3 },
}

const deloading: ExerciseTarget = {
  ...offered,
  deloadOffer: null,
  sets: 2,
  weightKg: 90,
  reps: 6,
  reason: 'Deload',
  reasonDetails: ['LoadReduced'],
  deload: { id: 'd1', endsAt: null, startsNextSession: false, rirMin: 2, rirMax: 3 },
}

const normal: ExerciseTarget = { ...offered, deloadOffer: null }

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

async function startToday(user: ReturnType<typeof userEvent.setup>) {
  render(
    <MemoryRouter initialEntries={['/workout']}>
      <AuthContext.Provider value={authValue}>
        <ToastProvider>
          <Routes>
            <Route path="workout/:sessionId?" element={<WorkoutExecutionPage />} />
          </Routes>
        </ToastProvider>
      </AuthContext.Provider>
    </MemoryRouter>,
  )
  await user.click(await screen.findByRole('button', { name: 'Start workout' }))
  await screen.findByText('Exercise 1 of 1')
}

function banner() {
  return screen.getByRole('region', { name: "Today's target" })
}

describe('WorkoutExecutionPage deload', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  afterAll(() => {
    MotionGlobalConfig.skipAnimations = false
  })

  beforeEach(() => {
    const jsDay = new Date().getDay()
    const today = jsDay === 0 ? 7 : jsDay
    vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)
    vi.mocked(getSplit).mockResolvedValue([{ day: today, workout: push }])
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
    vi.mocked(startSession).mockResolvedValue({ id: 's1' })
    vi.mocked(saveExerciseSets).mockResolvedValue(undefined)
    vi.mocked(getTargets).mockResolvedValueOnce([offered])
    vi.mocked(acceptDeload).mockResolvedValue({ id: 'd1' })
    vi.mocked(declineDeload).mockResolvedValue(undefined)
    vi.mocked(endDeload).mockResolvedValue(undefined)
  })

  afterEach(() => {
    vi.resetAllMocks()
    localStorage.clear()
  })

  it('offers a deload and switches the target and the sets when it is accepted', async () => {
    vi.mocked(getTargets).mockResolvedValue([deloading])
    const user = userEvent.setup()
    await startToday(user)

    expect(within(banner()).getByText('Your last two sessions went down while the effort stayed high.')).toBeVisible()
    expect(within(banner()).getByText('2 sets × 6 at 90 kg')).toBeInTheDocument()
    expect(screen.getByLabelText('Set 3 weight')).toBeInTheDocument()
    await expectNoA11yViolations()

    await user.click(screen.getByRole('button', { name: 'Start deload' }))

    expect(await screen.findByText('90 kg × 6 · 2 sets')).toBeInTheDocument()
    expect(acceptDeload).toHaveBeenCalledWith('w1', 'e1')
    expect(screen.queryByLabelText('Set 3 weight')).not.toBeInTheDocument()
    expect(screen.getByLabelText('Set 2 weight')).toHaveAttribute('placeholder', '90')
    expect(within(banner()).getByText('Target effort: Easy–Good · 3+ to 2 left')).toBeInTheDocument()
    expect(
      within(banner()).getByText(
        'Recovery week. Use less weight, do fewer sets and reps, and stop with more reps left.',
      ),
    ).toBeInTheDocument()
    expect(
      within(banner()).getByText(
        'For one week from your first session of this exercise. Your saved workout keeps 3 sets.',
      ),
    ).toBeInTheDocument()
    await expectNoA11yViolations()

    await user.click(screen.getByRole('button', { name: 'Do all 3 sets' }))
    expect(screen.getByLabelText('Set 3 weight')).toBeInTheDocument()
  })

  it('keeps logged sets and saves them first when the deload only starts next session', async () => {
    vi.mocked(getTargets).mockResolvedValue([
      { ...normal, deload: { id: 'd1', endsAt: null, startsNextSession: true, rirMin: null, rirMax: null } },
    ])
    const user = userEvent.setup()
    await startToday(user)
    await user.click(setButton(1))

    await user.click(screen.getByRole('button', { name: 'Start deload' }))

    expect(await screen.findByText('Your deload starts with your next session of this exercise.')).toBeInTheDocument()
    expect(screen.getByLabelText('Set 3 weight')).toBeInTheDocument()
    expect(screen.getByLabelText('Set 1 weight')).toHaveValue('100')
    expect(vi.mocked(saveExerciseSets).mock.invocationCallOrder.at(-1)).toBeLessThan(
      vi.mocked(acceptDeload).mock.invocationCallOrder[0],
    )
  })

  it('removes the offer when it is declined', async () => {
    vi.mocked(getTargets).mockResolvedValue([normal])
    const user = userEvent.setup()
    await startToday(user)

    await user.click(screen.getByRole('button', { name: 'Not now' }))

    expect(declineDeload).toHaveBeenCalledWith('w1', 'e1')
    expect(screen.queryByRole('button', { name: 'Start deload' })).not.toBeInTheDocument()
  })

  it('keeps typed values and added sets when the offer is declined', async () => {
    vi.mocked(getTargets).mockResolvedValue([normal])
    const user = userEvent.setup()
    await startToday(user)
    await user.click(screen.getByRole('button', { name: 'Add set' }))
    await user.type(screen.getByLabelText('Set 2 weight'), '95')

    await user.click(screen.getByRole('button', { name: 'Not now' }))

    await vi.waitFor(() => expect(screen.queryByRole('button', { name: 'Start deload' })).not.toBeInTheDocument())
    expect(screen.getByLabelText('Set 2 weight')).toHaveValue('95')
    expect(screen.getByLabelText('Set 4 weight')).toBeInTheDocument()
  })

  it('resets the set cards when a deload replaces a lighter week with the same set count', async () => {
    vi.mocked(getTargets).mockReset()
    vi.mocked(getTargets)
      .mockResolvedValueOnce([{ ...offered, reason: 'ReducedVolume', sets: 2 }])
      .mockResolvedValue([deloading])
    const user = userEvent.setup()
    await startToday(user)
    await user.click(screen.getByRole('button', { name: 'Do all 3 sets' }))
    await user.click(screen.getByRole('button', { name: 'Use target' }))

    await user.click(screen.getByRole('button', { name: 'Start deload' }))

    expect(await screen.findByText('90 kg × 6 · 2 sets')).toBeInTheDocument()
    expect(screen.queryByLabelText('Set 3 weight')).not.toBeInTheDocument()
    expect(screen.getByLabelText('Set 2 weight')).toHaveValue('')
    expect(screen.getByLabelText('Set 2 weight')).toHaveAttribute('placeholder', '90')
  })

  it('ends a running deload after a confirmation', async () => {
    vi.mocked(getTargets).mockReset()
    vi.mocked(getTargets).mockResolvedValueOnce([deloading]).mockResolvedValue([normal])
    const user = userEvent.setup()
    await startToday(user)

    await user.click(screen.getByRole('button', { name: 'End deload' }))
    const dialog = screen.getByRole('dialog', { name: 'End the deload?' })
    await user.click(within(dialog).getByRole('button', { name: 'End deload' }))

    expect(await screen.findByText('100 kg × 9')).toBeInTheDocument()
    expect(endDeload).toHaveBeenCalledWith('d1')
    expect(screen.getByLabelText('Set 3 weight')).toBeInTheDocument()
  })

  it('says so when the answer was saved but the targets cannot be refreshed', async () => {
    vi.mocked(getTargets).mockRejectedValue(new Error('offline'))
    const user = userEvent.setup()
    await startToday(user)

    await user.click(screen.getByRole('button', { name: 'Start deload' }))

    expect(
      await screen.findByText('Saved, but your targets could not be refreshed. Reopen the workout.'),
    ).toBeInTheDocument()
  })

  it('keeps the offer and explains when the answer cannot be saved', async () => {
    vi.mocked(getTargets).mockResolvedValue([offered])
    vi.mocked(acceptDeload).mockRejectedValue(new Error('offline'))
    const user = userEvent.setup()
    await startToday(user)

    await user.click(screen.getByRole('button', { name: 'Start deload' }))

    expect(await screen.findByText('Could not start the deload. Try again.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Start deload' })).toBeEnabled()
  })
})
