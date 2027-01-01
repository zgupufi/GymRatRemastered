import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react'
import { getRestSnapshot } from '../../lib/restTimer'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom'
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
  getPendingRating,
  type SessionSetEntry,
} from '../../api/sessions'
import { noPendingRating } from '../../test/pendingRating'
import { getSplit } from '../../api/split'
import { getWorkout, getWorkoutSummaries, type Workout, type WorkoutSummary } from '../../api/workouts'
import { AuthContext, type AuthApi } from '../../auth/AuthContext'
import { ToastProvider } from '../../components/ui/Toast'
import { ApiError } from '../../api/client'
import { WorkoutExecutionPage } from './WorkoutExecutionPage'
import { expectNoA11yViolations } from '../../test/a11y'
import { setButton } from '../../test/setButton'
import { listEntries } from '../../components/Execution/setOutbox'

vi.mock('../../api/sessions')
vi.mock('../../api/split')
vi.mock('../../api/workouts')

const push: WorkoutSummary = { id: 'w1', name: 'Push day', exerciseCount: 2, mainMuscles: ['Chest'] }
const legs: WorkoutSummary = { id: 'w2', name: 'Leg day', exerciseCount: 1, mainMuscles: ['Quads'] }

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
      targetSets: 0,
      repsMin: 8,
      repsMax: 12,
      rirMin: 1,
      rirMax: 3,
      weightStepKg: 2.5,
      exercise: exercise('e2', 'Cable Fly'),
    },
  ],
}

function authValue(weightUnit: WeightUnit): AuthApi {
  return {
    status: 'authenticated',
    sessionExpired: false,
    user: {
      id: 'u1',
      firstName: 'Rafael',
      lastName: null,
      email: 'r@example.com',
      weightUnit,
      defaultRestTimeSeconds: 60,
      trainingLevel: null,
    },
    login: vi.fn(),
    register: vi.fn(),
    logout: vi.fn(),
    updateSettings: vi.fn(),
  }
}

function todayDays(assigned: WorkoutSummary | null) {
  const jsDay = new Date().getDay()
  const today = jsDay === 0 ? 7 : jsDay
  return [1, 2, 3, 4, 5, 6, 7].map((day) => ({ day, workout: day === today ? assigned : null }))
}

function CurrentPath() {
  return <output data-testid="path">{useLocation().pathname}</output>
}

function renderPage(unit: WeightUnit = WeightUnit.Kilograms, path = '/workout', state?: unknown) {
  return render(
    <MemoryRouter initialEntries={[{ pathname: path, state }]}>
      <AuthContext.Provider value={authValue(unit)}>
        <ToastProvider>
          <Routes>
            <Route path="workout/:sessionId?" element={<WorkoutExecutionPage />} />
            <Route path="/" element={<h1>Home</h1>} />
            <Route path="/split" element={<h1>Split</h1>} />
            <Route path="/exercises/:id" element={<h1>Exercise details</h1>} />
          </Routes>
          <CurrentPath />
        </ToastProvider>
      </AuthContext.Provider>
    </MemoryRouter>,
  )
}

async function fillSet(user: ReturnType<typeof userEvent.setup>, set: number, weight: string, reps: string) {
  await user.type(screen.getByLabelText(`Set ${set} weight`), weight)
  await user.type(screen.getByLabelText(`Set ${set} reps`), reps)
  await user.click(setButton(set))
}

async function endWorkout(user: ReturnType<typeof userEvent.setup>) {
  await user.click(screen.getByRole('button', { name: 'End' }))
  const dialog = await screen.findByRole('dialog', { name: 'End this workout?' })
  await user.click(within(dialog).getByRole('button', { name: 'End workout' }))
}

async function startToday(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole('button', { name: 'Start workout' }))
  await screen.findByText('Exercise 1 of 2')
}

async function startFirstPullUps() {
  vi.mocked(getLastSession).mockResolvedValue({
    sessionId: null,
    startedAt: null,
    durationSeconds: null,
    exercises: [],
  })
  const pullUp = {
    ...workout.exercises[0],
    exercise: { ...exercise('e1', 'Pull-up'), equipment: 'Bodyweight' as const },
  }
  vi.mocked(getWorkout).mockResolvedValue({ ...workout, exercises: [pullUp, workout.exercises[1]] })
  const user = userEvent.setup()
  renderPage()
  await startToday(user)
  return user
}

function fakeServer() {
  const server = {
    online: true,
    open: false,
    dropAnswers: false,
    sets: {} as Record<string, SessionSetEntry[]>,
  }
  vi.mocked(startSession).mockImplementation(async () => {
    server.open = true
    return { id: 's1' }
  })
  vi.mocked(getActiveSession).mockImplementation(async () => ({
    sessionId: server.open ? 's1' : null,
    workoutId: server.open ? 'w1' : null,
    startedAt: server.open ? new Date().toISOString() : null,
    readiness: null,
    exercises: Object.entries(server.sets).map(([exerciseId, sets]) => ({
      exerciseId,
      sets: sets.map((set, index) => ({ setNumber: index + 1, ...set })),
    })),
  }))
  vi.mocked(saveExerciseSets).mockImplementation(async (_, exerciseId, sets) => {
    if (!server.online) {
      throw new ApiError(0, 'Network request failed')
    }
    server.sets[exerciseId] = sets
    if (server.dropAnswers) {
      throw new ApiError(0, 'Network request failed')
    }
  })
  return server
}

describe('WorkoutExecutionPage', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  beforeEach(() => {
    vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)
    vi.mocked(getSplit).mockResolvedValue(todayDays(push))
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: null,
      workoutId: null,
      startedAt: null,
      readiness: null,
      exercises: [],
    })
    vi.mocked(getTargets).mockResolvedValue([])
    vi.mocked(getWorkoutSummaries).mockResolvedValue({ items: [push, legs], page: 1, pageSize: 100, totalCount: 2 })
    vi.mocked(getWorkout).mockResolvedValue(workout)
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: 's0',
      startedAt: null,
      durationSeconds: null,
      exercises: [{ exerciseId: 'e1', sets: [{ setNumber: 1, reps: 8, weightKg: 100 }] }],
    })
    vi.mocked(startSession).mockResolvedValue({ id: 's1' })
    vi.mocked(saveExerciseSets).mockResolvedValue(undefined)
    vi.mocked(finishSession).mockResolvedValue(undefined)
  })

  afterEach(async () => {
    cleanup()
    localStorage.clear()
    await new Promise((resolve) => setTimeout(resolve, 10))
    vi.resetAllMocks()
    vi.useRealTimers()
  })

  it("shows today's workout from the split", async () => {
    renderPage()

    expect(await screen.findByRole('heading', { level: 1, name: 'Push day' })).toBeInTheDocument()
    expect(screen.queryByText(/exercises planned/)).not.toBeInTheDocument()
  })

  it('shows the rest day state and links to the split', async () => {
    vi.mocked(getSplit).mockResolvedValue(todayDays(null))
    const user = userEvent.setup()
    renderPage()

    expect(await screen.findByRole('heading', { level: 1, name: 'Rest day' })).toBeInTheDocument()
    await user.click(screen.getByRole('link', { name: 'View split' }))

    expect(await screen.findByRole('heading', { name: 'Split' })).toBeInTheDocument()
  })

  it('picks a workout manually on a rest day', async () => {
    vi.mocked(getSplit).mockResolvedValue(todayDays(null))
    const user = userEvent.setup()
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'Start a workout' }))
    const dialog = await screen.findByRole('dialog', { name: 'Select workout' })
    await user.click(within(dialog).getByRole('button', { name: /Leg day/ }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Leg day' })).toBeInTheDocument()
  })

  it('switches the planned workout and marks the active one', async () => {
    const user = userEvent.setup()
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'Switch workout' }))
    const dialog = await screen.findByRole('dialog', { name: 'Select workout' })
    expect(within(dialog).getByRole('button', { name: /Push day/ })).toHaveAttribute('aria-current', 'true')
    await user.click(within(dialog).getByRole('button', { name: /Leg day/ }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Leg day' })).toBeInTheDocument()
  })

  it('selects the workout that Home asked for instead of today’s', async () => {
    renderPage(WeightUnit.Kilograms, '/workout', { workoutId: 'w2' })

    expect(await screen.findByRole('heading', { level: 1, name: 'Leg day' })).toBeInTheDocument()
  })

  it('tells the user when there are no workouts to pick', async () => {
    vi.mocked(getSplit).mockResolvedValue(todayDays(null))
    vi.mocked(getWorkoutSummaries).mockResolvedValue({ items: [], page: 1, pageSize: 100, totalCount: 0 })
    const user = userEvent.setup()
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'Start a workout' }))

    expect(await screen.findByText('You have no workouts yet. Create one first.')).toBeInTheDocument()
  })

  it('offers a retry when loading fails', async () => {
    vi.mocked(getSplit).mockRejectedValueOnce(new Error('offline'))
    const user = userEvent.setup()
    renderPage()

    expect(await screen.findByRole('heading', { level: 1, name: 'Could not load your workout' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Push day' })).toBeInTheDocument()
  })

  it('reports a failure to start', async () => {
    vi.mocked(startSession).mockRejectedValue(new Error('boom'))
    const user = userEvent.setup()
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'Start workout' }))

    expect(await screen.findByText('Could not start the workout. Try again.')).toBeInTheDocument()
    expect(screen.getByRole('heading', { level: 1, name: 'Push day' })).toBeInTheDocument()
  })

  it('resumes the unfinished session with its saved sets after a reload', async () => {
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: 's9',
      workoutId: 'w1',
      startedAt: new Date(Date.now() - 125_000).toISOString(),
      readiness: null,
      exercises: [{ exerciseId: 'e1', sets: [{ setNumber: 1, reps: 8, weightKg: 60, repsInReserve: 2 }] }],
    })
    const user = userEvent.setup()
    renderPage()

    expect(await screen.findByText('Exercise 1 of 2')).toBeInTheDocument()
    expect(screen.getByLabelText('Set 1 weight')).toHaveValue('60')
    expect(screen.getByLabelText('Set 1 reps')).toHaveValue(8)
    expect(screen.getByLabelText('Elapsed time')).toHaveTextContent(/^0?2:0[5-9]$/)
    expect(startSession).not.toHaveBeenCalled()

    await fillSet(user, 2, '65', '6')
    expect(screen.getByText('Exercise 2 of 2')).toBeInTheDocument()

    expect(saveExerciseSets).toHaveBeenLastCalledWith(
      's9',
      'e1',
      [
        { reps: 8, weightKg: 60, repsInReserve: 2 },
        { reps: 6, weightKg: 65 },
      ],
      undefined,
      expect.anything(),
    )
  })

  it('shows the error state instead of the start screen when the unfinished session cannot be loaded', async () => {
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: 's9',
      workoutId: 'w1',
      startedAt: new Date().toISOString(),
      readiness: null,
      exercises: [],
    })
    vi.mocked(getWorkout).mockRejectedValue(new Error('network'))
    renderPage()

    expect(await screen.findByRole('heading', { name: 'Could not load your workout' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Start workout' })).not.toBeInTheDocument()
  })

  it('shows the error state when the active session request fails', async () => {
    vi.mocked(getActiveSession).mockRejectedValue(new Error('network'))
    renderPage()

    expect(await screen.findByRole('heading', { name: 'Could not load your workout' })).toBeInTheDocument()
  })

  it('shows the start screen when the unfinished session belongs to a workout without exercises', async () => {
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: 's9',
      workoutId: 'w1',
      startedAt: new Date().toISOString(),
      readiness: null,
      exercises: [],
    })
    vi.mocked(getWorkout).mockResolvedValue({ ...workout, exercises: [] })
    renderPage()

    expect(await screen.findByRole('button', { name: 'Start workout' })).toBeInTheDocument()
  })

  it('shows the start screen when there is no unfinished session', async () => {
    renderPage()

    expect(await screen.findByRole('button', { name: 'Start workout' })).toBeInTheDocument()
  })

  it('starts the session and shows last session values as placeholders', async () => {
    const user = userEvent.setup()
    renderPage()

    await startToday(user)

    expect(startSession).toHaveBeenCalledWith('w1')
    expect(screen.getByRole('link', { name: 'Bench Press' })).toHaveAttribute('href', '/exercises/e1')
    expect(screen.getByLabelText('Set 1 weight')).toHaveAttribute('placeholder', '100')
    expect(screen.getByLabelText('Set 1 reps')).toHaveAttribute('placeholder', '8')
    expect(screen.getByLabelText('Set 2 weight')).toHaveAttribute('placeholder', '-')
    expect(screen.getByRole('progressbar', { name: 'Workout progress' })).toHaveAttribute('aria-valuenow', '0')
    expect(screen.getByLabelText('Elapsed time')).toHaveTextContent('00:00')
  })

  it('shows weights in pounds when the user prefers them', async () => {
    const user = userEvent.setup()
    renderPage(WeightUnit.Pounds)

    await startToday(user)

    expect(screen.getByLabelText('Set 1 weight')).toHaveAttribute('placeholder', '220.5')
    await fillSet(user, 1, '220', '5')
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await screen.findByText('Exercise 2 of 2')

    expect(saveExerciseSets).toHaveBeenCalledWith(
      's1',
      'e1',
      [{ reps: 5, weightKg: 99.75 }],
      undefined,
      expect.anything(),
    )
  })

  it('logs 62.5 kg typed with a dot or a comma and keeps reps whole', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await user.type(screen.getByLabelText('Set 1 reps'), '5.,')
    expect(screen.getByLabelText('Set 1 reps')).toHaveValue(5)
    await user.clear(screen.getByLabelText('Set 1 reps'))
    await fillSet(user, 1, '62.5', '5')
    await fillSet(user, 2, '62,5', '5')
    expect(screen.getByText('Exercise 2 of 2')).toBeInTheDocument()

    expect(saveExerciseSets).toHaveBeenCalledWith(
      's1',
      'e1',
      [
        { reps: 5, weightKg: 62.5 },
        { reps: 5, weightKg: 62.5 },
      ],
      undefined,
      expect.anything(),
    )
  })

  it('disables logging while a typed value is invalid and can undo a set', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    const check = setButton(1)
    await user.type(screen.getByLabelText('Set 1 reps'), '0')
    expect(check).toBeDisabled()
    expect(check).toHaveAccessibleName('Check the weight and reps')
    await user.clear(screen.getByLabelText('Set 1 reps'))
    await user.type(screen.getByLabelText('Set 1 weight'), '60')
    await user.type(screen.getByLabelText('Set 1 reps'), '8')
    expect(check).toBeEnabled()

    await user.click(check)
    expect(screen.getByRole('button', { name: 'Undo set 1' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.getByRole('button', { name: 'Undo set 1' })).toHaveFocus()
    await user.click(screen.getByRole('button', { name: 'Undo set 1' }))
    expect(setButton(1)).toBeEnabled()
    expect(setButton(1)).toHaveFocus()
  })

  it('logs last session values with one tap', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    expect(within(screen.getByRole('group', { name: 'Set 1' })).getByText('Last time')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Log 100 kg × 8' }))

    expect(saveExerciseSets).toHaveBeenCalledWith(
      's1',
      'e1',
      [{ reps: 8, weightKg: 100 }],
      undefined,
      expect.anything(),
    )
    expect(screen.getByLabelText('Set 1 weight')).toHaveValue('100')
    expect(screen.getByLabelText('Set 1 reps')).toHaveValue(8)
  })

  it('keeps logging disabled without a suggestion until a weight is chosen', async () => {
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: null,
      startedAt: null,
      durationSeconds: null,
      exercises: [],
    })
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    expect(screen.getByRole('button', { name: 'Enter weight and reps to log' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Decrease set 1 weight by 2.5 kg' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Decrease set 1 reps' })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Increase set 1 reps' }))
    expect(screen.getByRole('button', { name: 'Enter a weight to log' })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Increase set 1 weight by 2.5 kg' }))

    await user.click(screen.getByRole('button', { name: 'Log 2.5 kg × 1' }))

    expect(saveExerciseSets).toHaveBeenCalledWith(
      's1',
      'e1',
      [{ reps: 1, weightKg: 2.5 }],
      undefined,
      expect.anything(),
    )
    expect(screen.getByLabelText('Set 2 weight')).toHaveAttribute('placeholder', '2.5')
  })

  it('logs a bodyweight set without a weight', async () => {
    const user = await startFirstPullUps()

    expect(screen.getByLabelText('Set 1 weight')).toHaveValue('')
    expect(screen.getByText('kg added')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Increase set 1 reps' }))
    await user.click(screen.getByRole('button', { name: 'Log bodyweight × 1' }))

    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [{ reps: 1, weightKg: 0 }], undefined, expect.anything())
  })

  it('logs added weight on a bodyweight exercise', async () => {
    const user = await startFirstPullUps()

    await user.click(screen.getByRole('button', { name: 'Increase set 1 reps' }))
    await user.click(screen.getByRole('button', { name: 'Increase set 1 weight by 2.5 kg' }))
    await user.click(screen.getByRole('button', { name: 'Log bodyweight + 2.5 kg × 1' }))

    expect(saveExerciseSets).toHaveBeenCalledWith(
      's1',
      'e1',
      [{ reps: 1, weightKg: 2.5 }],
      undefined,
      expect.anything(),
    )
  })

  it('steps the weight in pounds', async () => {
    const user = userEvent.setup()
    renderPage(WeightUnit.Pounds)
    await startToday(user)

    await user.click(screen.getByRole('button', { name: 'Increase set 1 weight by 5 lbs' }))

    expect(screen.getByLabelText('Set 1 weight')).toHaveValue('225.5')
    expect(screen.getByRole('button', { name: 'Log 225.5 lbs × 8' })).toBeEnabled()
  })

  it('runs the rest timer after a set with extend, reduce and skip', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await fillSet(user, 1, '60', '8')

    const timer = await screen.findByRole('timer', { name: 'Rest timer' })
    expect(timer).toHaveTextContent('01:00')
    await user.click(within(timer).getByRole('button', { name: '+30s' }))
    expect(timer).toHaveTextContent('01:30')
    await user.click(within(timer).getByRole('button', { name: '−10s' }))
    expect(timer).toHaveTextContent('01:20')
    await user.click(within(timer).getByRole('button', { name: 'Skip' }))
    await waitFor(() => expect(screen.queryByRole('timer', { name: 'Rest timer' })).not.toBeInTheDocument())
  })

  it('ticks the stopwatch and the rest countdown', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')

    act(() => {
      vi.advanceTimersByTime(5000)
    })

    expect(screen.getByLabelText('Elapsed time')).toHaveTextContent(/00:0[5-9]/)
    expect(screen.getByRole('timer', { name: 'Rest timer' })).toHaveTextContent(/00:5[0-5]/)
  })

  it('shows rest over when the rest ends and lets the sound be muted', async () => {
    localStorage.clear()
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    renderPage()
    await startToday(user)

    const sound = screen.getByRole('button', { name: 'Rest sound' })
    expect(sound).toHaveAttribute('aria-pressed', 'true')
    await user.click(sound)
    expect(sound).toHaveAttribute('aria-pressed', 'false')
    expect(localStorage.getItem('gymrat.restSound')).toBe('off')
    await fillSet(user, 1, '60', '8')
    await screen.findByRole('timer', { name: 'Rest timer' })

    act(() => {
      vi.advanceTimersByTime(61_000)
    })

    expect(screen.getByRole('timer', { name: 'Rest timer' })).toHaveTextContent('Rest over')
    await user.click(screen.getByRole('button', { name: 'Dismiss' }))
    await waitFor(() => expect(screen.queryByRole('timer', { name: 'Rest timer' })).not.toBeInTheDocument())
    localStorage.clear()
  })

  it('vibrates when a set is completed and not when it is undone or other buttons are pressed', async () => {
    localStorage.clear()
    const vibrate = vi.fn().mockReturnValue(true)
    Object.defineProperty(navigator, 'vibrate', { value: vibrate, configurable: true })
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    expect(vibrate).toHaveBeenCalledExactlyOnceWith(30)
    vibrate.mockClear()

    await user.click(screen.getByRole('button', { name: 'Rest sound' }))
    await user.click(screen.getByRole('button', { name: 'Undo set 1' }))

    expect(vibrate).not.toHaveBeenCalled()
    Reflect.deleteProperty(navigator, 'vibrate')
  })

  it('saves completed sets and moves between exercises', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')

    await user.click(screen.getByRole('button', { name: 'Next' }))

    await screen.findByText('Exercise 2 of 2')
    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [{ reps: 8, weightKg: 60 }], undefined, expect.anything())
    expect(screen.getAllByLabelText(/Set \d weight/)).toHaveLength(3)
    expect(screen.getByRole('progressbar')).toHaveAttribute('aria-valuenow', '1')

    await user.click(screen.getByRole('button', { name: 'Previous' }))

    await screen.findByText('Exercise 1 of 2')
    expect(screen.getByLabelText('Set 1 weight')).toHaveValue('60')
    expect(saveExerciseSets).toHaveBeenCalledTimes(1)
  })

  it('saves a set as soon as it is ticked and again when it is undone', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await fillSet(user, 1, '60', '8')
    await waitFor(() =>
      expect(saveExerciseSets).toHaveBeenLastCalledWith(
        's1',
        'e1',
        [{ reps: 8, weightKg: 60 }],
        undefined,
        expect.anything(),
      ),
    )

    await user.click(screen.getByRole('button', { name: 'Undo set 1' }))
    await waitFor(() => expect(saveExerciseSets).toHaveBeenLastCalledWith('s1', 'e1', [], undefined, expect.anything()))
    expect(saveExerciseSets).toHaveBeenCalledTimes(2)
  })

  it('does not finish an empty session when the running workout is left', async () => {
    const user = userEvent.setup()
    const view = renderPage()
    await startToday(user)

    view.unmount()
    await new Promise((resolve) => setTimeout(resolve, 20))

    expect(finishSession).not.toHaveBeenCalled()
  })

  it('lets a pending set save complete after leaving without finishing the session', async () => {
    let completeSave!: () => void
    const pendingSave = new Promise<void>((resolve) => {
      completeSave = resolve
    })
    vi.mocked(saveExerciseSets).mockReturnValueOnce(pendingSave)
    const user = userEvent.setup()
    const view = renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    expect(saveExerciseSets).toHaveBeenCalledExactlyOnceWith(
      's1',
      'e1',
      [{ reps: 8, weightKg: 60 }],
      undefined,
      expect.anything(),
    )

    view.unmount()
    await act(async () => {
      completeSave()
      await pendingSave
    })
    await new Promise((resolve) => setTimeout(resolve, 20))

    expect(finishSession).not.toHaveBeenCalled()
  })

  it('waits for a pending set save before reloading the session', async () => {
    let completeSave!: () => void
    vi.mocked(saveExerciseSets).mockReturnValueOnce(
      new Promise<void>((resolve) => {
        completeSave = resolve
      }),
    )
    const user = userEvent.setup()
    const first = renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    first.unmount()
    vi.mocked(getActiveSession).mockClear()
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: 's1',
      workoutId: 'w1',
      startedAt: new Date().toISOString(),
      readiness: null,
      exercises: [{ exerciseId: 'e1', sets: [{ setNumber: 1, reps: 8, weightKg: 60 }] }],
    })

    renderPage()
    await act(() => new Promise((resolve) => setTimeout(resolve, 20)))
    expect(getActiveSession).not.toHaveBeenCalled()
    await act(async () => completeSave())

    expect(await screen.findByRole('button', { name: 'Undo set 1' })).toBeInTheDocument()
    expect(getActiveSession).toHaveBeenCalledTimes(1)
  })

  it('reloads the session after a pending set save fails', async () => {
    let failSave!: (reason: Error) => void
    vi.mocked(saveExerciseSets).mockReturnValueOnce(
      new Promise<void>((_, reject) => {
        failSave = reject
      }),
    )
    const user = userEvent.setup()
    const first = renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    first.unmount()

    vi.mocked(getActiveSession).mockClear()

    renderPage()
    await act(() => new Promise((resolve) => setTimeout(resolve, 20)))
    expect(getActiveSession).not.toHaveBeenCalled()
    await act(async () => failSave(new Error('boom')))

    expect(await screen.findByRole('button', { name: 'Start workout' })).toBeInTheDocument()
  })

  it('offers a retry instead of loading a stale session when a pending save takes too long', async () => {
    let completeSave!: () => void
    vi.mocked(saveExerciseSets).mockReturnValueOnce(
      new Promise<void>((resolve) => {
        completeSave = resolve
      }),
    )
    const user = userEvent.setup()
    const first = renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    first.unmount()
    vi.mocked(getActiveSession).mockClear()
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: 's1',
      workoutId: 'w1',
      startedAt: new Date().toISOString(),
      readiness: null,
      exercises: [{ exerciseId: 'e1', sets: [{ setNumber: 1, reps: 8, weightKg: 60 }] }],
    })
    vi.useFakeTimers()

    renderPage()
    await act(() => vi.advanceTimersByTimeAsync(10_000))

    expect(screen.getByRole('heading', { name: 'Could not load your workout' })).toBeInTheDocument()
    expect(getActiveSession).not.toHaveBeenCalled()
    vi.useRealTimers()
    await act(async () => completeSave())
    await user.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByRole('button', { name: 'Undo set 1' })).toBeInTheDocument()
    expect(getActiveSession).toHaveBeenCalledTimes(1)
  })

  it('does not reload the session until a finish in progress is done', async () => {
    let completeFinish!: () => void
    vi.mocked(finishSession).mockReturnValueOnce(
      new Promise<void>((resolve) => {
        completeFinish = resolve
      }),
    )
    const user = userEvent.setup()
    const first = renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await endWorkout(user)
    await waitFor(() => expect(finishSession).toHaveBeenCalledTimes(1))
    first.unmount()
    vi.mocked(getActiveSession).mockClear()

    renderPage()
    await act(() => new Promise((resolve) => setTimeout(resolve, 20)))
    expect(getActiveSession).not.toHaveBeenCalled()
    await act(async () => completeFinish())

    expect(await screen.findByRole('button', { name: 'Start workout' })).toBeInTheDocument()
    expect(getActiveSession).toHaveBeenCalledTimes(1)
  })

  it('holds the screen lock while the workout runs and lets it go when the workout is finished', async () => {
    const sentinel = Object.assign(new EventTarget(), { release: vi.fn(() => Promise.resolve()) })
    const request = vi.fn(() => Promise.resolve(sentinel))
    Object.defineProperty(navigator, 'wakeLock', { value: { request }, configurable: true })
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await waitFor(() => expect(request).toHaveBeenCalledWith('screen'))
    expect(sentinel.release).not.toHaveBeenCalled()
    await fillSet(user, 1, '60', '8')

    await endWorkout(user)

    await waitFor(() => expect(sentinel.release).toHaveBeenCalledTimes(1))
    Reflect.deleteProperty(navigator, 'wakeLock')
  })

  it('keeps focus where the user is typing after a set tapped during a failed finish', async () => {
    let failFinish!: (reason: Error) => void
    vi.mocked(finishSession).mockReturnValueOnce(
      new Promise<void>((_, reject) => {
        failFinish = reject
      }),
    )
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await endWorkout(user)
    await waitFor(() => expect(finishSession).toHaveBeenCalledTimes(1))

    await user.click(setButton(1))
    await act(async () => failFinish(new Error('boom')))
    await user.type(screen.getByLabelText('Set 2 weight'), '60')

    expect(screen.getByLabelText('Set 2 weight')).toHaveFocus()
    expect(screen.getByLabelText('Set 2 weight')).toHaveValue('60')
  })

  it('keeps Next neutral while sets are open and highlights it once all are done', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    vi.mocked(getWorkout).mockResolvedValue({ ...workout, exercises: [workout.exercises[0]] })
    renderPage()
    await user.click(await screen.findByRole('button', { name: 'Start workout' }))
    await screen.findByText('Exercise 1 of 1')

    const finish = screen.getByRole('button', { name: 'Finish' })
    await fillSet(user, 1, '60', '8')
    expect(finish).toHaveClass('button--secondary')
    await fillSet(user, 2, '60', '8')

    expect(finish).toHaveClass('button--primary')
  })

  it('announces values changed with the steppers but not typed ones', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await user.type(screen.getByLabelText('Set 1 weight'), '60')
    expect(screen.queryByText(/^Set 1 weight /)).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Increase set 1 weight by 2.5 kg' }))
    expect(screen.getByText('Set 1 weight 62.5 kg')).toHaveAttribute('aria-live', 'polite')
    await user.click(screen.getByRole('button', { name: 'Increase set 1 reps' }))

    expect(screen.getByText('Set 1 reps 9')).toHaveAttribute('aria-live', 'polite')
  })

  it('ignores set changes while finishing and accepts them again if finishing fails', async () => {
    let failFinish!: (reason: Error) => void
    vi.mocked(finishSession).mockReturnValueOnce(
      new Promise<void>((_, reject) => {
        failFinish = reject
      }),
    )
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await endWorkout(user)
    await waitFor(() => expect(finishSession).toHaveBeenCalledTimes(1))
    vi.mocked(saveExerciseSets).mockClear()
    const rating = within(screen.getByRole('group', { name: 'Effort for set 1' })).getByRole('button', { name: 'Good' })

    await user.click(rating)
    await user.click(screen.getByRole('button', { name: 'Undo set 1' }))

    expect(rating).toHaveAttribute('aria-pressed', 'false')
    expect(screen.getByRole('button', { name: 'Undo set 1' })).toBeInTheDocument()
    await act(async () => failFinish(new Error('boom')))
    expect(saveExerciseSets).not.toHaveBeenCalled()

    await user.click(rating)

    expect(screen.getByRole('button', { name: 'Effort: Good, set 1' })).toHaveTextContent('Effort: Good')
    await waitFor(() =>
      expect(saveExerciseSets).toHaveBeenCalledExactlyOnceWith(
        's1',
        'e1',
        [{ reps: 8, weightKg: 60, repsInReserve: 2 }],
        undefined,
        expect.anything(),
      ),
    )
  })

  it('saves an effort rating given to the last set after going back', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await fillSet(user, 2, '60', '7')
    expect(screen.getByText('Exercise 2 of 2')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Previous' }))
    await user.click(
      within(screen.getByRole('group', { name: 'Effort for set 2' })).getByRole('button', { name: 'Good' }),
    )

    expect(screen.getByText('Exercise 1 of 2')).toBeInTheDocument()
    await waitFor(() =>
      expect(saveExerciseSets).toHaveBeenLastCalledWith(
        's1',
        'e1',
        [
          { reps: 8, weightKg: 60 },
          { reps: 7, weightKg: 60, repsInReserve: 2 },
        ],
        undefined,
        expect.anything(),
      ),
    )
  })

  it('changes exercise at once and sends the next save after the save still in progress', async () => {
    let completeSave!: () => void
    vi.mocked(saveExerciseSets).mockReturnValueOnce(
      new Promise<void>((resolve) => {
        completeSave = resolve
      }),
    )
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')

    await user.click(screen.getByRole('button', { name: 'Next' }))
    expect(screen.getByText('Exercise 2 of 2')).toBeInTheDocument()
    await fillSet(user, 1, '20', '12')
    expect(saveExerciseSets).toHaveBeenCalledTimes(1)
    await act(async () => completeSave())

    await waitFor(() => expect(saveExerciseSets).toHaveBeenCalledTimes(2))
    expect(saveExerciseSets).toHaveBeenLastCalledWith(
      's1',
      'e2',
      [{ reps: 12, weightKg: 20 }],
      undefined,
      expect.anything(),
    )
  })
  it('leaves the workout active when opening exercise details after saving a set', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    expect(saveExerciseSets).toHaveBeenCalledExactlyOnceWith(
      's1',
      'e1',
      [{ reps: 8, weightKg: 60 }],
      undefined,
      expect.anything(),
    )

    await user.click(screen.getByRole('link', { name: 'Bench Press' }))
    expect(await screen.findByRole('heading', { name: 'Exercise details' })).toBeInTheDocument()
    await new Promise((resolve) => setTimeout(resolve, 20))

    expect(finishSession).not.toHaveBeenCalled()
  })

  it('does not finish the session twice when it is ended normally', async () => {
    const user = userEvent.setup()
    const view = renderPage()
    await startToday(user)
    await endWorkout(user)
    await screen.findByRole('heading', { level: 1, name: 'Workout finished' })

    view.unmount()
    await new Promise((resolve) => setTimeout(resolve, 20))

    expect(finishSession).toHaveBeenCalledTimes(1)
  })

  it('warns before the page is closed only while sets are waiting', async () => {
    const server = fakeServer()
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    const quiet = new Event('beforeunload', { cancelable: true })
    window.dispatchEvent(quiet)
    expect(quiet.defaultPrevented).toBe(false)

    server.online = false
    await fillSet(user, 1, '60', '8')
    const waiting = new Event('beforeunload', { cancelable: true })
    window.dispatchEvent(waiting)

    expect(waiting.defaultPrevented).toBe(true)
  })

  it.each(['SessionAlreadyFinished', 'SessionNotFound'])(
    'leaves the workout when finishing answers %s',
    async (code) => {
      vi.mocked(finishSession).mockRejectedValue(new ApiError(409, 'Over', `BLException_SessionsService_${code}`))
      const user = userEvent.setup()
      renderPage()
      await startToday(user)
      await fillSet(user, 1, '60', '8')

      await endWorkout(user)

      expect(await screen.findByRole('heading', { level: 1, name: 'Home' })).toBeInTheDocument()
      expect(screen.getByText('This workout was already finished. Check your history.')).toBeInTheDocument()
    },
  )

  it('says the workout is over when a save finds the session finished', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    vi.mocked(saveExerciseSets).mockRejectedValue(
      new ApiError(409, 'Over', 'BLException_SessionsService_SessionAlreadyFinished'),
    )

    await fillSet(user, 2, '60', '7')

    expect(
      await screen.findByText('This workout was ended on another device. Your sets are being added to it.'),
    ).toBeInTheDocument()
    expect(screen.getByRole('heading', { level: 1, name: 'Home' })).toBeInTheDocument()
  })
  it('moves on when saving fails and sends the unsaved sets again when finishing', async () => {
    vi.mocked(saveExerciseSets).mockRejectedValue(new Error('boom'))
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')

    await user.click(screen.getByRole('button', { name: 'Next' }))

    expect(screen.getByText('Exercise 2 of 2')).toBeInTheDocument()
    expect(await screen.findByText('1 set not sent yet. They are kept on this phone.')).toBeInTheDocument()

    vi.mocked(saveExerciseSets).mockReset()
    vi.mocked(saveExerciseSets).mockResolvedValue(undefined)
    await fillSet(user, 1, '20', '12')
    await user.click(screen.getByRole('button', { name: /Finish/ }))
    await user.click(await screen.findByRole('button', { name: 'Finish anyway' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Workout finished' })).toBeInTheDocument()
    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [{ reps: 8, weightKg: 60 }], undefined, expect.anything())
    expect(saveExerciseSets).toHaveBeenLastCalledWith(
      's1',
      'e2',
      [{ reps: 12, weightKg: 20 }],
      undefined,
      expect.anything(),
    )
    expect(finishSession).toHaveBeenCalledWith('s1')
  })
  it('advances at once after the last set of an exercise', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await fillSet(user, 2, '60', '7')

    expect(screen.getByText('Exercise 2 of 2')).toBeInTheDocument()
    expect(saveExerciseSets).toHaveBeenCalledWith(
      's1',
      'e1',
      [
        { reps: 8, weightKg: 60 },
        { reps: 7, weightKg: 60 },
      ],
      undefined,
      expect.anything(),
    )
  })

  it('advances at once and reports a failure to save in the background', async () => {
    vi.mocked(saveExerciseSets).mockRejectedValue(new Error('boom'))
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await fillSet(user, 2, '60', '7')

    expect(screen.getByText('Exercise 2 of 2')).toBeInTheDocument()
    expect(await screen.findByText('2 sets not sent yet. They are kept on this phone.')).toBeInTheDocument()
  })
  it('sends unsaved sets again when moving to another exercise', async () => {
    vi.mocked(saveExerciseSets).mockRejectedValue(new Error('boom'))
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await screen.findByText('1 set not sent yet. They are kept on this phone.')

    vi.mocked(saveExerciseSets).mockReset()
    vi.mocked(saveExerciseSets).mockResolvedValue(undefined)
    await user.click(screen.getByRole('button', { name: 'Previous' }))

    expect(screen.getByText('Exercise 1 of 2')).toBeInTheDocument()
    await waitFor(() =>
      expect(saveExerciseSets).toHaveBeenCalledWith(
        's1',
        'e1',
        [{ reps: 8, weightKg: 60 }],
        undefined,
        expect.anything(),
      ),
    )
    await waitFor(() =>
      expect(screen.queryByText('1 set not sent yet. They are kept on this phone.')).not.toBeInTheDocument(),
    )
  })
  it('goes Home at once on minimize while a save of an earlier exercise is still in progress', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    vi.mocked(saveExerciseSets).mockReturnValueOnce(new Promise<void>(() => undefined))
    await fillSet(user, 1, '60', '8')
    await user.click(screen.getByRole('button', { name: 'Next' }))

    await user.click(screen.getByRole('button', { name: 'Minimize workout' }))

    expect(await screen.findByRole('heading', { name: 'Home' })).toBeInTheDocument()
  })
  it('goes Home at once on minimize and keeps sets that still cannot be sent', async () => {
    vi.mocked(saveExerciseSets).mockRejectedValue(new Error('boom'))
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await screen.findByText('1 set not sent yet. They are kept on this phone.')

    await user.click(screen.getByRole('button', { name: 'Minimize workout' }))

    expect(await screen.findByRole('heading', { name: 'Home' })).toBeInTheDocument()
    expect(listEntries().map((entry) => entry.sets)).toEqual([[{ reps: 8, weightKg: 60 }]])
  })
  it('does not auto advance past the last exercise', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await screen.findByText('Exercise 2 of 2')
    for (const set of [1, 2, 3]) {
      await fillSet(user, set, '20', '12')
    }

    expect(screen.getByText('Exercise 2 of 2')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Finish/ })).toBeInTheDocument()
  })

  it('shows bodyweight sets by name and the total reps when there is no volume', async () => {
    const user = await startFirstPullUps()
    await user.type(screen.getByLabelText('Set 1 reps'), '12')
    await user.click(setButton(1))
    await endWorkout(user)

    const list = await screen.findByRole('list', { name: 'Best set per exercise' })
    expect(list).toHaveTextContent('Pull-upBodyweight × 12')
    expect(screen.queryByText('Volume')).not.toBeInTheDocument()
    expect(screen.getByText('Reps').nextElementSibling).toHaveTextContent('12')
    expect(screen.getByRole('link', { name: 'Pull-up' })).toHaveAttribute('href', '/progress?exercise=e1')
  })

  it('finishes the workout from the last exercise', async () => {
    const vibrate = vi.fn().mockReturnValue(true)
    Object.defineProperty(navigator, 'vibrate', { value: vibrate, configurable: true })
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await screen.findByText('Exercise 2 of 2')
    await fillSet(user, 1, '20', '12')

    vibrate.mockClear()

    await user.click(screen.getByRole('button', { name: /Finish/ }))
    await user.click(await screen.findByRole('button', { name: 'Finish anyway' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Workout finished' })).toBeInTheDocument()
    expect(vibrate).toHaveBeenCalledExactlyOnceWith([100, 80, 100, 80, 300])
    Reflect.deleteProperty(navigator, 'vibrate')
    expect(screen.getByText('Push day')).toBeInTheDocument()
    expect(screen.getByRole('list', { name: 'Best set per exercise' })).toHaveTextContent('Cable Fly20 kg × 12')
    expect(saveExerciseSets).toHaveBeenCalledWith(
      's1',
      'e2',
      [{ reps: 12, weightKg: 20 }],
      undefined,
      expect.anything(),
    )
    expect(finishSession).toHaveBeenCalledWith('s1')
    expect(screen.queryByRole('timer')).not.toBeInTheDocument()

    await user.click(screen.getByRole('link', { name: 'Done' }))
    expect(await screen.findByRole('heading', { name: 'Home' })).toBeInTheDocument()
  })

  it('offers to rate the session that was just finished', async () => {
    vi.mocked(getPendingRating).mockResolvedValue({
      sessionId: 's1',
      workoutName: 'Push day',
      finishedAt: new Date().toISOString(),
      recordedDurationSeconds: 3600,
      durationNeedsCheck: false,
      isDue: false,
      exercises: [],
    })
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')

    await endWorkout(user)

    expect(await screen.findByRole('heading', { name: 'How hard was the whole session?' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Done' })).toBeInTheDocument()
    await expectNoA11yViolations()
  })

  it('stops the workout early', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')

    await endWorkout(user)

    expect(await screen.findByRole('heading', { level: 1, name: 'Workout finished' })).toBeInTheDocument()
    expect(saveExerciseSets).toHaveBeenCalledWith('s1', 'e1', [{ reps: 8, weightKg: 60 }], undefined, expect.anything())
  })

  it('stays on the workout when finishing fails', async () => {
    vi.mocked(finishSession).mockRejectedValue(new Error('boom'))
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await endWorkout(user)

    expect(await screen.findByText('Could not finish the workout. Try again.')).toBeInTheDocument()
    expect(screen.getByText('Exercise 1 of 2')).toBeInTheDocument()
  })

  it('only lets sets be completed in order so saved set numbers match', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.type(screen.getByLabelText('Set 2 weight'), '60')
    await user.type(screen.getByLabelText('Set 2 reps'), '8')

    expect(setButton(2)).toBeDisabled()

    await fillSet(user, 1, '60', '8')
    expect(setButton(2)).toBeEnabled()
    await new Promise((resolve) => setTimeout(resolve, 450))
    await user.click(setButton(2))
    await user.click(screen.getByRole('button', { name: 'Previous' }))

    expect(screen.getByRole('button', { name: 'Undo set 1' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Undo set 2' })).toBeEnabled()
  })

  it('lets the last set be undone after going back', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await fillSet(user, 2, '60', '7')
    await user.click(screen.getByRole('button', { name: 'Previous' }))

    await user.click(screen.getByRole('button', { name: 'Undo set 2' }))

    expect(screen.getByText('Exercise 1 of 2')).toBeInTheDocument()
    expect(setButton(2)).toBeEnabled()
    await waitFor(() =>
      expect(saveExerciseSets).toHaveBeenLastCalledWith(
        's1',
        'e1',
        [{ reps: 8, weightKg: 60 }],
        undefined,
        expect.anything(),
      ),
    )
  })

  it('asks before ending and keeps going when asked to', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')

    await user.click(screen.getByRole('button', { name: 'End' }))

    const dialog = await screen.findByRole('dialog', { name: 'End this workout?' })
    expect(dialog).toHaveTextContent('1 of 2 exercises started')
    await user.click(within(dialog).getByRole('button', { name: 'Keep going' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(finishSession).not.toHaveBeenCalled()
    expect(screen.getByText('Exercise 1 of 2')).toBeInTheDocument()
  })

  it('keeps the rest running after minimizing', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await screen.findByRole('timer', { name: 'Rest timer' })

    await user.click(screen.getByRole('button', { name: 'Minimize workout' }))
    await screen.findByRole('heading', { name: 'Home' })
    expect(getRestSnapshot().remaining).not.toBeNull()
  })

  it('leaves no rest timer after Finish', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await screen.findByRole('timer', { name: 'Rest timer' })

    await endWorkout(user)

    await waitFor(() => expect(finishSession).toHaveBeenCalled())
    expect(getRestSnapshot().remaining).toBeNull()
    expect(getRestSnapshot().finishedAt).toBeNull()
  })

  it('minimizes to home without ending the workout', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')

    await user.click(screen.getByRole('button', { name: 'Minimize workout' }))

    expect(await screen.findByRole('heading', { name: 'Home' })).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await waitFor(() =>
      expect(saveExerciseSets).toHaveBeenLastCalledWith(
        's1',
        'e1',
        [{ reps: 8, weightKg: 60 }],
        undefined,
        expect.anything(),
      ),
    )
    expect(finishSession).not.toHaveBeenCalled()
  })

  it('puts the session id in the address and removes it after finishing', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await waitFor(() => expect(screen.getByTestId('path')).toHaveTextContent(/^\/workout\/s1$/))

    await endWorkout(user)

    await screen.findByRole('heading', { name: 'Workout finished' })
    await waitFor(() => expect(screen.getByTestId('path')).toHaveTextContent(/^\/workout$/))
  })

  it('drops a session id that is no longer open from the address', async () => {
    renderPage(WeightUnit.Kilograms, '/workout/old')

    await screen.findByRole('button', { name: 'Start workout' })

    await waitFor(() => expect(screen.getByTestId('path')).toHaveTextContent(/^\/workout$/))
  })

  it.each([
    ['follows the open exercise when the workout was reordered', ['e2', 'e1'], 'Cable Fly', 'Exercise 1 of 2'],
    [
      'falls back to the first unfinished exercise when the open one was removed',
      ['e1'],
      'Bench Press',
      'Exercise 1 of 1',
    ],
  ])('%s', async (_, order, name, position) => {
    const user = userEvent.setup()
    const first = renderPage()
    await startToday(user)
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await screen.findByText('Exercise 2 of 2')
    first.unmount()
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: 's1',
      workoutId: 'w1',
      startedAt: new Date().toISOString(),
      readiness: null,
      exercises: [],
    })
    vi.mocked(getWorkout).mockResolvedValue({
      ...workout,
      exercises: order.map((id, index) => ({
        ...workout.exercises.find((entry) => entry.exercise.id === id)!,
        order: index + 1,
      })),
    })

    renderPage(WeightUnit.Kilograms, '/workout/s1')

    expect(await screen.findByText(position)).toBeInTheDocument()
    expect(screen.getByRole('link', { name })).toBeInTheDocument()
  })

  it('returns to the exercise that was open when the workout was left', async () => {
    const user = userEvent.setup()
    const first = renderPage()
    await startToday(user)
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await screen.findByText('Exercise 2 of 2')
    first.unmount()
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: 's1',
      workoutId: 'w1',
      startedAt: new Date().toISOString(),
      readiness: null,
      exercises: [],
    })

    renderPage(WeightUnit.Kilograms, '/workout/s1')

    expect(await screen.findByText('Exercise 2 of 2')).toBeInTheDocument()
  })

  it('links the finish summary to progress', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await endWorkout(user)
    await screen.findByRole('heading', { level: 1, name: 'Workout finished' })

    expect(screen.getByRole('link', { name: 'View progress' })).toHaveAttribute('href', '/progress')
  })

  it('works without a previous session', async () => {
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: null,
      startedAt: null,
      durationSeconds: null,
      exercises: [],
    })
    const user = userEvent.setup()
    renderPage()

    await startToday(user)

    expect(screen.getByLabelText('Set 1 weight')).toHaveAttribute('placeholder', '-')
  })

  it.each([
    ['online', 'button', 'Minimize workout'],
    ['offline', 'button', 'Minimize workout'],
    ['offline', 'link', 'Bench Press'],
  ])('keeps a set logged %s after leaving with the %s "%s"', async (connection, role, name) => {
    const server = fakeServer()
    const user = userEvent.setup()
    const first = renderPage()
    await startToday(user)
    server.online = connection === 'online'
    await fillSet(user, 1, '60', '8')
    await user.click(screen.getByRole(role, { name }))
    await waitFor(() => expect(screen.queryByText('Exercise 1 of 2')).not.toBeInTheDocument())
    first.unmount()

    server.online = true
    renderPage()

    expect(await screen.findByText('Exercise 1 of 2')).toBeInTheDocument()
    await waitFor(() => expect(server.sets.e1).toEqual([{ reps: 8, weightKg: 60 }]))
    expect(screen.getByRole('button', { name: 'Undo set 1' })).toBeInTheDocument()
  })

  it('shows a stored set again when the workout opens without a connection', async () => {
    const server = fakeServer()
    const user = userEvent.setup()
    const first = renderPage()
    await startToday(user)
    server.online = false
    await fillSet(user, 1, '60', '8')
    await user.click(screen.getByRole('button', { name: 'Minimize workout' }))
    first.unmount()

    renderPage()

    expect(await screen.findByText('Exercise 1 of 2')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Undo set 1' })).toBeInTheDocument()
    expect(screen.getByLabelText('Set 1 weight')).toHaveValue('60')
    expect(server.sets.e1).toBeUndefined()
  })

  it('does not send sets again when only moving between exercises', async () => {
    const server = fakeServer()
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await waitFor(() => expect(server.sets.e1).toHaveLength(1))
    server.sets.e1 = [
      { reps: 8, weightKg: 60 },
      { reps: 7, weightKg: 60 },
      { reps: 6, weightKg: 60 },
    ]

    await user.click(screen.getByRole('button', { name: 'Next' }))
    await user.click(screen.getByRole('button', { name: 'Previous' }))
    await user.click(screen.getByRole('button', { name: 'Minimize workout' }))

    expect(saveExerciseSets).toHaveBeenCalledTimes(1)
    expect(server.sets.e1).toHaveLength(3)
  })

  it('keeps saying that sets are not sent for longer than a toast lasts, until they are sent', async () => {
    const server = fakeServer()
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    server.online = false
    await fillSet(user, 1, '60', '8')

    expect(await screen.findByText('1 set not sent yet. They are kept on this phone.')).toBeInTheDocument()
    await new Promise((resolve) => setTimeout(resolve, 3200))
    expect(screen.getByText('1 set not sent yet. They are kept on this phone.')).toBeInTheDocument()
    expect(screen.queryByText('Could not save your sets. They will be sent again.')).not.toBeInTheDocument()

    server.online = true
    await user.click(screen.getByRole('button', { name: 'Next' }))

    await waitFor(() =>
      expect(screen.queryByText('1 set not sent yet. They are kept on this phone.')).not.toBeInTheDocument(),
    )
    expect(server.sets.e1).toEqual([{ reps: 8, weightKg: 60 }])
  }, 15_000)

  it('does not show a status line while sets are sent normally', async () => {
    fakeServer()
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await fillSet(user, 1, '60', '8')

    expect(screen.queryByText(/not sent yet/)).not.toBeInTheDocument()
  })

  it('removes a set from the server after Undo even when the answer to its first save was lost', async () => {
    const server = fakeServer()
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    server.dropAnswers = true
    await fillSet(user, 1, '60', '8')
    await waitFor(() => expect(server.sets.e1).toHaveLength(1))

    server.dropAnswers = false
    await user.click(screen.getByRole('button', { name: 'Undo set 1' }))

    await waitFor(() => expect(server.sets.e1).toEqual([]))
  })

  it('keeps a set of an exercise the server refuses while the others are still sent', async () => {
    const server = fakeServer()
    vi.mocked(saveExerciseSets).mockImplementation(async (_, exerciseId, sets) => {
      if (exerciseId === 'e1') {
        throw new ApiError(400, 'This exercise was removed.', 'BLException_Other')
      }
      server.sets[exerciseId] = sets
    })
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await fillSet(user, 1, '20', '12')

    await waitFor(() => expect(server.sets.e2).toEqual([{ reps: 12, weightKg: 20 }]))
    expect(await screen.findByText('1 set could not be saved. They are kept on this phone.')).toBeInTheDocument()
  })

  it('does not finish the workout when Next is tapped twice on the second to last exercise', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await user.dblClick(screen.getByRole('button', { name: 'Next' }))

    expect(await screen.findByRole('dialog', { name: 'Finish workout?' })).toBeInTheDocument()
    expect(finishSession).not.toHaveBeenCalled()
  })

  it('asks once before finishing with sets not logged, and can be dismissed', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await user.click(screen.getByRole('button', { name: /Finish/ }))

    const dialog = await screen.findByRole('dialog', { name: 'Finish workout?' })
    expect(within(dialog).getByText('4 sets are not logged yet.')).toBeInTheDocument()
    await user.click(within(dialog).getByRole('button', { name: 'Keep going' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(finishSession).not.toHaveBeenCalled()
    expect(screen.getByText('Exercise 2 of 2')).toBeInTheDocument()
  })

  it('says "1 set is" when a single set is open', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await fillSet(user, 2, '60', '7')
    for (const set of [1, 2]) {
      await fillSet(user, set, '20', '12')
    }

    await user.click(screen.getByRole('button', { name: /Finish/ }))

    expect(await screen.findByText('1 set is not logged yet.')).toBeInTheDocument()
  })

  it('finishes at once when every set is logged', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await fillSet(user, 2, '60', '7')
    for (const set of [1, 2, 3]) {
      await fillSet(user, set, '20', '12')
    }

    await user.click(screen.getByRole('button', { name: /Finish/ }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Workout finished' })).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('logs only one set when the Log button is tapped twice at once', async () => {
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: 's0',
      startedAt: null,
      durationSeconds: null,
      exercises: [
        {
          exerciseId: 'e1',
          sets: [
            { setNumber: 1, reps: 8, weightKg: 100 },
            { setNumber: 2, reps: 8, weightKg: 100 },
          ],
        },
      ],
    })
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')

    await user.click(setButton(2))

    expect(screen.queryByRole('button', { name: 'Undo set 2' })).not.toBeInTheDocument()
    expect(saveExerciseSets).toHaveBeenCalledTimes(1)
  })

  it('logs the next set after the guard time', async () => {
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: 's0',
      startedAt: null,
      durationSeconds: null,
      exercises: [
        {
          exerciseId: 'e1',
          sets: [
            { setNumber: 1, reps: 8, weightKg: 100 },
            { setNumber: 2, reps: 8, weightKg: 100 },
          ],
        },
      ],
    })
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await new Promise((resolve) => setTimeout(resolve, 450))

    await user.click(setButton(2))

    await waitFor(() => expect(saveExerciseSets).toHaveBeenCalledTimes(2))
    expect(screen.getByText('Exercise 2 of 2')).toBeInTheDocument()
  })

  it('logs the next set at once when a value was changed in between', async () => {
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: 's0',
      startedAt: null,
      durationSeconds: null,
      exercises: [
        {
          exerciseId: 'e1',
          sets: [
            { setNumber: 1, reps: 8, weightKg: 100 },
            { setNumber: 2, reps: 8, weightKg: 100 },
          ],
        },
      ],
    })
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')

    await user.click(screen.getByRole('button', { name: 'Increase set 2 reps' }))
    await user.click(setButton(2))

    await waitFor(() => expect(saveExerciseSets).toHaveBeenCalledTimes(2))
    expect(screen.getByText('Exercise 2 of 2')).toBeInTheDocument()
  })

  it('undoes a set right after logging it', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')

    await user.click(screen.getByRole('button', { name: 'Undo set 1' }))

    expect(screen.queryByRole('button', { name: 'Undo set 1' })).not.toBeInTheDocument()
  })

  it('shows the sets already logged on another device when Start finds the same open session', async () => {
    const server = fakeServer()
    server.sets.e1 = [{ reps: 8, weightKg: 60 }]
    const user = userEvent.setup()
    renderPage()

    await startToday(user)

    expect(screen.getByRole('button', { name: 'Undo set 1' })).toBeInTheDocument()
    expect(screen.getByLabelText('Set 1 weight')).toHaveValue('60')
  })

  it('reads the targets and the last session only after the start request has answered', async () => {
    let answerStart!: (value: { id: string }) => void
    vi.mocked(startSession).mockReturnValue(
      new Promise((resolve) => {
        answerStart = resolve
      }),
    )
    const user = userEvent.setup()
    renderPage()
    await user.click(await screen.findByRole('button', { name: 'Start workout' }))

    await new Promise((resolve) => setTimeout(resolve, 30))
    expect(getTargets).not.toHaveBeenCalled()
    expect(getLastSession).not.toHaveBeenCalled()

    await act(async () => answerStart({ id: 's1' }))

    expect(await screen.findByText('Exercise 1 of 2')).toBeInTheDocument()
    expect(getTargets).toHaveBeenCalled()
  })

  it('offers to add exercises instead of starting an empty workout', async () => {
    vi.mocked(getSplit).mockResolvedValue(todayDays({ ...push, exerciseCount: 0 }))
    renderPage()

    expect(await screen.findByRole('link', { name: 'Add exercises first' })).toHaveAttribute('href', '/workouts')
    expect(screen.queryByRole('button', { name: 'Start workout' })).not.toBeInTheDocument()
  })

  it('does not start a workout that turns out to have no exercises', async () => {
    vi.mocked(getWorkout).mockResolvedValue({ ...workout, exercises: [] })
    const user = userEvent.setup()
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'Start workout' }))

    expect(await screen.findByText('Add exercises to this workout first.')).toBeInTheDocument()
    expect(startSession).not.toHaveBeenCalled()
  })

  describe('an open workout screen', () => {
    function becomeVisible() {
      return act(async () => document.dispatchEvent(new Event('visibilitychange')))
    }

    it('shows sets logged on another device when the page becomes visible, and keeps typed values', async () => {
      const server = fakeServer()
      const user = userEvent.setup()
      renderPage()
      await startToday(user)
      await user.type(screen.getByLabelText('Set 1 weight'), '70')
      server.sets.e1 = [{ reps: 8, weightKg: 60 }]

      await becomeVisible()

      expect(await screen.findByRole('button', { name: 'Undo set 1' })).toBeInTheDocument()
      expect(screen.getByText('Exercise 1 of 2')).toBeInTheDocument()
      expect(screen.getByLabelText('Set 2 weight')).toHaveValue('70')
    })

    it('does not replace a set that still waits to be sent', async () => {
      const server = fakeServer()
      const user = userEvent.setup()
      renderPage()
      await startToday(user)
      server.online = false
      await fillSet(user, 1, '60', '8')
      server.sets.e1 = [
        { reps: 5, weightKg: 40 },
        { reps: 5, weightKg: 40 },
      ]

      await becomeVisible()

      expect(screen.getByLabelText('Set 1 weight')).toHaveValue('60')
      expect(screen.queryByRole('button', { name: 'Undo set 2' })).not.toBeInTheDocument()
    })

    it('changes nothing when the session cannot be read', async () => {
      fakeServer()
      const user = userEvent.setup()
      renderPage()
      await startToday(user)
      await fillSet(user, 1, '60', '8')
      vi.mocked(getActiveSession).mockRejectedValue(new ApiError(0, 'Network request failed'))

      await becomeVisible()

      expect(screen.getByRole('button', { name: 'Undo set 1' })).toBeInTheDocument()
      expect(screen.getByText('Exercise 1 of 2')).toBeInTheDocument()
    })

    it('leaves the workout when it was ended elsewhere', async () => {
      const server = fakeServer()
      const user = userEvent.setup()
      renderPage()
      await startToday(user)
      server.open = false

      await becomeVisible()

      expect(await screen.findByRole('heading', { level: 1, name: 'Home' })).toBeInTheDocument()
    })

    it('refreshes when another tab changes the stored sets', async () => {
      const server = fakeServer()
      const user = userEvent.setup()
      renderPage()
      await startToday(user)
      server.sets.e1 = [{ reps: 8, weightKg: 60 }]

      await act(async () => window.dispatchEvent(new StorageEvent('storage', { key: 'gymrat_sets:s1:e1' })))

      expect(await screen.findByRole('button', { name: 'Undo set 1' })).toBeInTheDocument()
    })

    it('ignores an answer that arrives after the user logged a set', async () => {
      const server = fakeServer()
      const user = userEvent.setup()
      renderPage()
      await startToday(user)
      let release!: () => void
      vi.mocked(getActiveSession).mockImplementationOnce(
        () =>
          new Promise((resolve) => {
            release = () =>
              resolve({
                sessionId: 's1',
                workoutId: 'w1',
                startedAt: null,
                readiness: null,
                exercises: [],
              })
          }),
      )
      await becomeVisible()
      await fillSet(user, 1, '60', '8')
      expect(server.sets.e1).toBeDefined()

      await act(async () => release())

      expect(screen.getByLabelText('Set 1 weight')).toHaveValue('60')
      expect(screen.getByRole('button', { name: 'Undo set 1' })).toBeInTheDocument()
    })
  })
  it('does not finish while sets wait for a connection and says so', async () => {
    const server = fakeServer()
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    server.online = false
    await fillSet(user, 1, '60', '8')

    await user.click(screen.getByRole('button', { name: 'Next' }))
    await user.click(screen.getByRole('button', { name: /Finish/ }))
    await user.click(await screen.findByRole('button', { name: 'Finish anyway' }))

    expect(
      await screen.findByText(
        'Your sets are not sent yet. They are kept on this phone. Finish when they have been sent.',
      ),
    ).toBeInTheDocument()
    expect(finishSession).not.toHaveBeenCalled()
    expect(listEntries()).toHaveLength(1)
  })

  it('finishes through a dialog when the server refused the sets of one exercise', async () => {
    const server = fakeServer()
    vi.mocked(saveExerciseSets).mockImplementation(async (_, exerciseId, sets) => {
      if (exerciseId === 'e1') {
        throw new ApiError(400, 'This exercise was removed.', 'BLException_Other')
      }
      server.sets[exerciseId] = sets
    })
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await fillSet(user, 1, '20', '12')

    await user.click(screen.getByRole('button', { name: /Finish/ }))
    await user.click(await screen.findByRole('button', { name: 'Finish anyway' }))
    const dialog = await screen.findByRole('dialog', { name: 'Some sets could not be saved' })
    expect(finishSession).not.toHaveBeenCalled()
    await user.click(within(dialog).getByRole('button', { name: 'Finish without these sets' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Workout finished' })).toBeInTheDocument()
    expect(server.sets.e2).toEqual([{ reps: 12, weightKg: 20 }])
    expect(listEntries()).toHaveLength(1)
  })

  it('shows the summary when the answer to Finish was lost and the next try finds it finished', async () => {
    vi.mocked(finishSession)
      .mockRejectedValueOnce(new ApiError(0, 'Network request failed'))
      .mockRejectedValueOnce(new ApiError(400, 'Finished', 'BLException_SessionsService_SessionAlreadyFinished'))
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await fillSet(user, 1, '60', '8')

    await user.click(screen.getByRole('button', { name: 'Next' }))
    await user.click(screen.getByRole('button', { name: /Finish/ }))
    await user.click(await screen.findByRole('button', { name: 'Finish anyway' }))
    expect(await screen.findByText('Could not finish the workout. Try again.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Finish/ }))
    await user.click(await screen.findByRole('button', { name: 'Finish anyway' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Workout finished' })).toBeInTheDocument()
  })

  it('offers to load the targets again when they could not be loaded', async () => {
    vi.mocked(getTargets).mockRejectedValueOnce(new ApiError(0, 'Network request failed'))
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    expect(await screen.findByText('Targets could not be loaded.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Try again' }))

    await waitFor(() => expect(screen.queryByText('Targets could not be loaded.')).not.toBeInTheDocument())
    expect(getTargets).toHaveBeenCalledTimes(2)
  })
  it('scrolls to the top and focuses the exercise name when the exercise changes, not when it opens', async () => {
    const scrollTo = vi.fn()
    Object.defineProperty(window, 'scrollTo', { value: scrollTo, configurable: true })
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    expect(scrollTo).not.toHaveBeenCalled()

    await user.click(screen.getByRole('button', { name: 'Next' }))

    await screen.findByText('Exercise 2 of 2')
    expect(scrollTo).toHaveBeenCalledWith({ top: 0 })
    expect(screen.getByRole('heading', { level: 2, name: 'Cable Fly' })).toHaveFocus()
  })

  it('counts logged sets in the progress bar and names the clock', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    const bar = screen.getByRole('progressbar', { name: 'Workout progress' })
    expect(bar).toHaveAttribute('aria-valuenow', '0')
    const total = Number(bar.getAttribute('aria-valuemax'))
    expect(total).toBeGreaterThan(1)

    await fillSet(user, 1, '60', '8')

    expect(bar).toHaveAttribute('aria-valuenow', '1')
    expect(bar).toHaveAttribute('aria-valuetext', `1 of ${total} sets logged`)
    expect(screen.getByRole('timer', { name: 'Elapsed time' })).toBeInTheDocument()
  })

  it('keeps typed values of open sets when the workout is opened again', async () => {
    const server = fakeServer()
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.type(screen.getByLabelText('Set 1 weight'), '42.5')
    await user.type(screen.getByLabelText('Set 1 reps'), '9')
    expect(server.open).toBe(true)
    cleanup()

    renderPage()

    expect(await screen.findByLabelText('Set 1 weight')).toHaveValue('42.5')
    expect(screen.getByLabelText('Set 1 reps')).toHaveValue(9)
  })
  it('asks which sets to keep when another device logged different sets, and can keep this phone', async () => {
    const server = fakeServer()
    vi.mocked(saveExerciseSets).mockImplementation(async (_, exerciseId, sets, __, previous) => {
      const stored = server.sets[exerciseId] ?? []
      if (JSON.stringify(stored) !== JSON.stringify(previous ?? [])) {
        throw new ApiError(400, 'Changed', 'BLException_SessionsService_SetsChanged')
      }
      server.sets[exerciseId] = sets
    })
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    server.sets.e1 = [{ reps: 5, weightKg: 80 }]

    await fillSet(user, 1, '60', '8')

    const dialog = await screen.findByRole('dialog', { name: 'Bench Press was logged on two devices' })
    expect(within(dialog).getByRole('region', { name: 'This phone' })).toHaveTextContent('60 kg × 8')
    expect(within(dialog).getByRole('region', { name: 'Other device' })).toHaveTextContent('80 kg × 5')
    await user.click(within(dialog).getByRole('button', { name: 'Close' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(screen.getByText(/1 set need your decision/)).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Review' }))
    await user.click(await screen.findByRole('button', { name: "Keep this phone's sets" }))

    await waitFor(() => expect(server.sets.e1).toEqual([{ reps: 8, weightKg: 60 }]))
  })

  it('takes the other sets when asked to', async () => {
    const server = fakeServer()
    vi.mocked(saveExerciseSets).mockRejectedValue(
      new ApiError(400, 'Changed', 'BLException_SessionsService_SetsChanged'),
    )
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    server.sets.e1 = [{ reps: 5, weightKg: 80 }]

    await fillSet(user, 1, '60', '8')
    await user.click(await screen.findByRole('button', { name: 'Use the other sets' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(listEntries()).toEqual([])
    await waitFor(() => expect(screen.getByLabelText('Set 1 weight')).toHaveValue('80'))
  })
  it('sends Finish with an open conflict to the conflict dialog', async () => {
    const server = fakeServer()
    vi.mocked(saveExerciseSets).mockRejectedValue(
      new ApiError(400, 'Changed', 'BLException_SessionsService_SetsChanged'),
    )
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    server.sets.e1 = [{ reps: 5, weightKg: 80 }]
    await fillSet(user, 1, '60', '8')
    const dialog = await screen.findByRole('dialog', { name: 'Bench Press was logged on two devices' })
    await user.click(within(dialog).getByRole('button', { name: 'Close' }))

    await user.click(screen.getByRole('button', { name: 'Next' }))
    await user.click(screen.getByRole('button', { name: /Finish/ }))
    await user.click(await screen.findByRole('button', { name: 'Finish anyway' }))

    expect(await screen.findByRole('dialog', { name: 'Bench Press was logged on two devices' })).toBeInTheDocument()
    expect(finishSession).not.toHaveBeenCalled()
  })
})

describe('WorkoutExecutionPage picker', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  beforeEach(() => {
    vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)
    vi.mocked(getActiveSession).mockResolvedValue({
      sessionId: null,
      workoutId: null,
      startedAt: null,
      readiness: null,
      exercises: [],
    })
    vi.mocked(getSplit).mockResolvedValue(todayDays(push))
    vi.mocked(getTargets).mockResolvedValue([])
    vi.mocked(getWorkoutSummaries).mockResolvedValue({ items: [push, legs], page: 1, pageSize: 100, totalCount: 2 })
  })

  afterEach(() => {
    vi.resetAllMocks()
  })

  it('closes the picker without changing the workout', async () => {
    const user = userEvent.setup()
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'Switch workout' }))
    await screen.findByRole('dialog', { name: 'Select workout' })
    await user.keyboard('{Escape}')

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(screen.getByRole('heading', { level: 1, name: 'Push day' })).toBeInTheDocument()
  })

  it('has no accessibility violations', async () => {
    renderPage()
    await screen.findByRole('heading', { level: 1, name: 'Push day' })

    await expectNoA11yViolations()
  })
})
