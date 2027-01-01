import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { MemoryRouter, Outlet, Route, Routes } from 'react-router-dom'
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Exercise } from '../../api/exercises'
import { WeightUnit } from '../../api/auth'
import { endDeload, getDeloads } from '../../api/deloads'
import { ApiError, setAccessToken } from '../../api/client'
import { getLastSession, getTargets, getPendingRating } from '../../api/sessions'
import { noPendingRating } from '../../test/pendingRating'
import { getSplit } from '../../api/split'
import { getUserProfile, type UserProfile } from '../../api/users'
import { getWorkout, getWorkoutSummaries, type Workout, type WorkoutSummary } from '../../api/workouts'
import { AuthProvider } from '../../auth/AuthProvider'
import { givenRestorableSession } from '../../test/sessionFixture'
import { ActiveWorkoutContext, type ActiveWorkoutState } from '../../components/ActiveWorkout/ActiveWorkoutContext'
import { AppNav } from '../../components/layout/AppNav'
import { ToastProvider } from '../../components/ui/Toast'
import { HomePage } from '../HomePage'
import { expectNoA11yViolations } from '../../test/a11y'
import { announceWorkoutsChanged } from '../../lib/workoutsChanged'

vi.mock('../../api/deloads')
vi.mock('../../api/users')
vi.mock('../../api/split')
vi.mock('../../api/sessions')
vi.mock('../../api/workouts')

const push: WorkoutSummary = { id: 'w1', name: 'Push day', exerciseCount: 2, mainMuscles: ['Chest'] }
const pull: WorkoutSummary = { id: 'w2', name: 'Pull day', exerciseCount: 1, mainMuscles: ['Back'] }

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

const pushDetails: Workout = {
  id: 'w1',
  name: 'Push day',
  exercises: [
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
    {
      order: 1,
      targetSets: 3,
      repsMin: 8,
      repsMax: 12,
      rirMin: 1,
      rirMax: 3,
      weightStepKg: 2.5,
      exercise: exercise('e1', 'Bench Press'),
    },
  ],
}

function todayNumber() {
  const jsDay = new Date().getDay()
  return jsDay === 0 ? 7 : jsDay
}

function splitWith(assignments: Record<number, WorkoutSummary>) {
  return [1, 2, 3, 4, 5, 6, 7].map((day) => ({ day, workout: assignments[day] ?? null }))
}

function otherDay() {
  return (todayNumber() % 7) + 1
}

function mockWorkouts(total: number) {
  vi.mocked(getWorkoutSummaries).mockResolvedValue({
    items: total > 0 ? [push] : [],
    page: 1,
    pageSize: 1,
    totalCount: total,
  })
}

const PROFILE: UserProfile = {
  id: 'u1',
  firstName: 'Rafael',
  lastName: 'Foica',
  email: 'rafael@example.com',
  weightUnit: WeightUnit.Kilograms,
  defaultRestTimeSeconds: 90,
  trainingLevel: null,
}

function renderHome(activeWorkout: ActiveWorkoutState = { status: 'none' }) {
  givenRestorableSession()
  return render(
    <MemoryRouter initialEntries={['/']}>
      <AuthProvider>
        <ToastProvider>
          <ActiveWorkoutContext.Provider value={activeWorkout}>
            <Routes>
              <Route
                element={
                  <>
                    <AppNav />
                    <Outlet />
                  </>
                }
              >
                <Route index element={<HomePage />} />
                <Route path="workouts" element={<h1>Workouts page</h1>} />
                <Route path="workout/:sessionId?" element={<h1>Execution page</h1>} />
              </Route>
            </Routes>
          </ActiveWorkoutContext.Provider>
        </ToastProvider>
      </AuthProvider>
    </MemoryRouter>,
  )
}

describe('DashboardPage', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  afterAll(() => {
    MotionGlobalConfig.skipAnimations = false
  })

  beforeEach(() => {
    vi.mocked(getDeloads).mockResolvedValue({ items: [], page: 1, pageSize: 100, totalCount: 0 })
    vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)
    vi.mocked(getUserProfile).mockResolvedValue(PROFILE)
    mockWorkouts(0)
    vi.mocked(getSplit).mockResolvedValue(splitWith({}))
    vi.mocked(getWorkout).mockResolvedValue(pushDetails)
    vi.mocked(getTargets).mockResolvedValue([])
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: null,
      startedAt: null,
      durationSeconds: null,
      exercises: [],
    })
  })

  afterEach(() => {
    cleanup()
    localStorage.clear()
    setAccessToken(null)
    vi.resetAllMocks()
  })

  it('lists a deload and recounts the running workout when it is ended', async () => {
    vi.mocked(getDeloads).mockResolvedValue({
      items: [{ id: 'd1', exerciseId: 'e1', exerciseName: 'Bench Press', trigger: 'RepeatedDeclines', endsAt: null }],
      page: 1,
      pageSize: 100,
      totalCount: 1,
    })
    vi.mocked(endDeload).mockResolvedValue(undefined)
    const user = userEvent.setup()
    renderHome({
      status: 'active',
      sessionId: 's1',
      workout: pushDetails,
      startedAt: Date.now(),
      exercises: [],
    } as unknown as ActiveWorkoutState)

    await user.click(await screen.findByRole('button', { name: 'End deload for Bench Press' }, { timeout: 5000 }))
    const before = vi.mocked(getTargets).mock.calls.length
    await user.click(screen.getByRole('button', { name: 'End deload' }))

    expect(endDeload).toHaveBeenCalledWith('d1')
    await waitFor(() => expect(vi.mocked(getTargets).mock.calls.length).toBeGreaterThan(before))
  })

  it('has no accessibility violations', async () => {
    mockWorkouts(2)
    vi.mocked(getSplit).mockResolvedValue(splitWith({ [todayNumber()]: push }))
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: 's1',
      startedAt: '2026-11-04T10:00:00Z',
      durationSeconds: 100,
      exercises: [],
    })
    renderHome()
    await screen.findByRole('heading', { level: 1, name: 'Push day' })

    await expectNoA11yViolations()
  })

  it('shows the workout in progress instead of the plan', async () => {
    mockWorkouts(2)
    vi.mocked(getSplit).mockResolvedValue(splitWith({ [todayNumber()]: push }))
    renderHome({
      status: 'active',
      sessionId: 's1',
      startedAt: Date.now() - 761_000,
      workout: pushDetails,
      exercises: [{ exerciseId: 'e2', sets: [{ setNumber: 1, reps: 10, weightKg: 20 }] }],
    })

    expect(await screen.findByRole('heading', { level: 1, name: 'Push day' })).toBeInTheDocument()
    expect(screen.getByText('Workout in progress')).toBeInTheDocument()
    expect(screen.getByText(/1 of 4 sets logged/)).toHaveTextContent(/12:4\d/)
    const items = within(screen.getByRole('list', { name: 'Exercises in this workout' })).getAllByRole('listitem')
    expect(items[0]).toHaveTextContent('Bench Press0 of 3 sets')
    expect(items[1]).toHaveTextContent('Cable Fly1 of 1 set')
    expect(screen.getByRole('link', { name: 'Resume workout' })).toHaveAttribute('href', '/workout/s1')
    expect(screen.queryByRole('link', { name: /Start workout/ })).not.toBeInTheDocument()
    await expectNoA11yViolations()
  })

  it('counts the suggested sets of a lighter session in the workout in progress', async () => {
    vi.mocked(getTargets).mockResolvedValue([
      {
        order: 1,
        exerciseId: 'e1',
        sets: 2,
        plannedSets: 3,
        repsMin: 8,
        repsMax: 12,
        weightKg: 100,
        reps: 9,
        reason: 'ReducedVolume',
        lastWeightKg: 100,
        lastReps: [9, 9, 9],
      },
    ])
    renderHome({
      status: 'active',
      sessionId: 's1',
      startedAt: Date.now(),
      workout: pushDetails,
      exercises: [
        {
          exerciseId: 'e1',
          sets: [
            { setNumber: 1, reps: 9, weightKg: 100 },
            { setNumber: 2, reps: 9, weightKg: 100 },
          ],
        },
      ],
    })

    expect(await screen.findByText(/2 of 3 sets logged/)).toBeInTheDocument()
    const items = within(screen.getByRole('list', { name: 'Exercises in this workout' })).getAllByRole('listitem')
    expect(items[0]).toHaveTextContent('Bench Press2 of 2 sets')
  })

  it('matches the targets of the workout in progress by exercise and not by position', async () => {
    vi.mocked(getTargets).mockResolvedValue([
      {
        order: 2,
        exerciseId: 'e1',
        sets: 2,
        plannedSets: 3,
        repsMin: 8,
        repsMax: 12,
        weightKg: 100,
        reps: 9,
        reason: 'ReducedVolume',
        lastWeightKg: 100,
        lastReps: [9, 9, 9],
      },
    ])
    renderHome({
      status: 'active',
      sessionId: 's1',
      startedAt: Date.now(),
      workout: pushDetails,
      exercises: [{ exerciseId: 'e1', sets: [{ setNumber: 1, reps: 9, weightKg: 100 }] }],
    })

    expect(await screen.findByText(/1 of 3 sets logged/)).toBeInTheDocument()
  })

  it('loads the targets of the workout in progress again after a rating or an ache is corrected', async () => {
    vi.mocked(getTargets).mockResolvedValue([])
    renderHome({
      status: 'active',
      sessionId: 's1',
      startedAt: Date.now(),
      workout: pushDetails,
      exercises: [],
    })
    await waitFor(() => expect(getTargets).toHaveBeenCalledTimes(1))

    act(() => announceWorkoutsChanged())

    await waitFor(() => expect(getTargets).toHaveBeenCalledTimes(2))
  })

  it('shows the new day’s workout when the app is opened again the next day', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    try {
      vi.setSystemTime(new Date('2026-12-28T20:00:00'))
      mockWorkouts(2)
      vi.mocked(getSplit).mockResolvedValue(splitWith({ 1: push, 2: pull }))
      vi.mocked(getWorkout).mockImplementation(async (id) =>
        id === 'w1' ? pushDetails : { ...pushDetails, id: 'w2', name: 'Pull day' },
      )
      renderHome()
      expect(await screen.findByRole('heading', { level: 1, name: 'Push day' })).toBeInTheDocument()
      expect(screen.getByText('Monday')).toBeInTheDocument()

      vi.setSystemTime(new Date('2026-12-29T07:00:00'))
      act(() => {
        document.dispatchEvent(new Event('visibilitychange'))
      })

      expect(await screen.findByRole('heading', { level: 1, name: 'Pull day' })).toBeInTheDocument()
      expect(screen.getByText('Tuesday')).toBeInTheDocument()
    } finally {
      vi.useRealTimers()
    }
  })

  it('shows the error state when the reload fails on a new day', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    try {
      vi.setSystemTime(new Date('2026-12-28T20:00:00'))
      mockWorkouts(2)
      vi.mocked(getSplit).mockResolvedValue(splitWith({ 1: push }))
      renderHome()
      await screen.findByRole('heading', { level: 1, name: 'Push day' })
      vi.mocked(getSplit).mockRejectedValue(new ApiError(500, 'Boom'))

      vi.setSystemTime(new Date('2026-12-29T07:00:00'))
      act(() => {
        document.dispatchEvent(new Event('visibilitychange'))
      })

      expect(await screen.findByText('Could not load your day')).toBeInTheDocument()
      expect(screen.queryByRole('heading', { level: 1, name: 'Push day' })).not.toBeInTheDocument()
    } finally {
      vi.useRealTimers()
    }
  })

  it('refreshes a page that stays open past midnight', async () => {
    vi.useFakeTimers({ toFake: ['Date', 'setTimeout', 'clearTimeout'] })
    try {
      vi.setSystemTime(new Date('2026-12-28T23:59:00'))
      mockWorkouts(2)
      vi.mocked(getSplit).mockResolvedValue(splitWith({ 1: push, 2: pull }))
      vi.mocked(getWorkout).mockImplementation(async (id) =>
        id === 'w1' ? pushDetails : { ...pushDetails, id: 'w2', name: 'Pull day' },
      )
      renderHome()
      await vi.waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Push day' })).toBeInTheDocument())

      await act(async () => {
        await vi.advanceTimersByTimeAsync(61_000)
      })

      await vi.waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Pull day' })).toBeInTheDocument())
    } finally {
      vi.useRealTimers()
    }
  })

  it('keeps the workout in progress on screen while its targets load again', async () => {
    vi.mocked(getTargets).mockResolvedValue([])
    renderHome({
      status: 'active',
      sessionId: 's1',
      startedAt: Date.now(),
      workout: pushDetails,
      exercises: [],
    })
    const heading = await screen.findByRole('heading', { level: 1, name: 'Push day' })
    await waitFor(() => expect(getTargets).toHaveBeenCalledTimes(1))

    act(() => announceWorkoutsChanged())
    await waitFor(() => expect(getTargets).toHaveBeenCalledTimes(2))

    expect(screen.getByRole('heading', { level: 1, name: 'Push day' })).toBe(heading)
  })

  it('does not load the plan while a workout is in progress', async () => {
    vi.mocked(getTargets).mockResolvedValue([])
    renderHome({ status: 'active', sessionId: 's1', startedAt: Date.now(), workout: pushDetails, exercises: [] })
    await screen.findByRole('heading', { level: 1, name: 'Push day' })

    act(() => announceWorkoutsChanged())
    await waitFor(() => expect(getTargets).toHaveBeenCalledTimes(2))

    expect(getSplit).not.toHaveBeenCalled()
  })

  it('does not reload when the page becomes visible on the same day', async () => {
    mockWorkouts(2)
    vi.mocked(getSplit).mockResolvedValue(splitWith({ [todayNumber()]: push }))
    renderHome()
    await screen.findByRole('heading', { level: 1, name: 'Push day' })

    act(() => {
      document.dispatchEvent(new Event('visibilitychange'))
    })

    expect(getSplit).toHaveBeenCalledTimes(1)
  })

  it('replaces the first-workout guide when the coach creates a workout', async () => {
    renderHome()
    expect(await screen.findByRole('heading', { level: 1, name: 'Let’s set up your first week' })).toBeInTheDocument()
    mockWorkouts(2)
    vi.mocked(getSplit).mockResolvedValue(splitWith({ [todayNumber()]: push }))

    act(() => announceWorkoutsChanged())

    expect(await screen.findByRole('heading', { level: 1, name: 'Push day' })).toBeInTheDocument()
  })

  it('keeps the loaded plan when a reload in the background fails on the same day', async () => {
    mockWorkouts(2)
    vi.mocked(getSplit).mockResolvedValue(splitWith({ [todayNumber()]: push }))
    renderHome()
    await screen.findByRole('heading', { level: 1, name: 'Push day' })
    vi.mocked(getSplit).mockRejectedValue(new ApiError(500, 'Boom'))

    act(() => announceWorkoutsChanged())

    await waitFor(() => expect(getSplit).toHaveBeenCalledTimes(2))
    expect(screen.getByRole('heading', { level: 1, name: 'Push day' })).toBeInTheDocument()
    expect(screen.queryByText('Could not load your day')).not.toBeInTheDocument()
  })

  it('waits to know about an open workout before offering to start one', async () => {
    mockWorkouts(2)
    vi.mocked(getSplit).mockResolvedValue(splitWith({ [todayNumber()]: push }))
    renderHome({ status: 'loading' })
    await waitFor(() => expect(getWorkout).toHaveBeenCalled())

    expect(screen.getByText('Loading your day…')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: /Start workout/ })).not.toBeInTheDocument()
  })

  it('guides a new account through setting up the first week', async () => {
    renderHome()

    expect(await screen.findByRole('heading', { level: 1, name: 'Let’s set up your first week' })).toBeInTheDocument()
    expect(screen.getByText('Welcome, Rafael')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Create your first workout' })).toHaveAttribute('href', '/workouts')
  })

  it('shows today’s workout with its exercises in order', async () => {
    mockWorkouts(2)
    vi.mocked(getSplit).mockResolvedValue(splitWith({ [todayNumber()]: push }))
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: 's1',
      startedAt: '2026-11-04T10:00:00Z',
      durationSeconds: 100,
      exercises: [],
    })
    renderHome()

    expect(await screen.findByRole('heading', { level: 1, name: 'Push day' })).toBeInTheDocument()
    const items = within(screen.getByRole('list', { name: 'Exercises in today’s workout' })).getAllByRole('listitem')
    expect(items[0]).toHaveTextContent('Bench Press3 sets')
    expect(items[1]).toHaveTextContent('Cable Fly1 set')
    expect(screen.getByRole('link', { name: /Start workout/ })).toHaveAttribute('href', '/workout')
    expect(screen.getByText(/Last session:/)).toBeInTheDocument()
  })

  it('still shows today’s workout when the last session cannot be loaded', async () => {
    mockWorkouts(2)
    vi.mocked(getSplit).mockResolvedValue(splitWith({ [todayNumber()]: push }))
    vi.mocked(getLastSession).mockRejectedValue(new ApiError(500, 'Boom'))
    renderHome()

    expect(await screen.findByRole('heading', { level: 1, name: 'Push day' })).toBeInTheDocument()
    expect(screen.queryByText(/Last session:/)).not.toBeInTheDocument()
  })

  it('omits the last session line before the first session', async () => {
    mockWorkouts(2)
    vi.mocked(getSplit).mockResolvedValue(splitWith({ [todayNumber()]: push }))
    renderHome()

    await screen.findByRole('heading', { level: 1, name: 'Push day' })

    expect(screen.queryByText(/Last session:/)).not.toBeInTheDocument()
  })

  it('shows the next scheduled workout on a rest day', async () => {
    mockWorkouts(2)
    vi.mocked(getSplit).mockResolvedValue(splitWith({ [otherDay()]: pull }))
    renderHome()

    expect(await screen.findByRole('heading', { level: 1, name: 'Rest day' })).toBeInTheDocument()
    expect(screen.getByText(/Pull day/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Start a workout anyway' })).toHaveAttribute('href', '/workout')
    expect(screen.queryByRole('link', { name: 'Plan your week' })).not.toBeInTheDocument()
  })

  it('shows the setup steps with step 1 ticked and a Start link when workouts exist but no day is planned', async () => {
    mockWorkouts(2)
    renderHome()

    expect(await screen.findByRole('heading', { level: 1, name: 'Your first week' })).toBeInTheDocument()
    expect(screen.queryByText('Rest day')).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Start Push day' })).toHaveAttribute('href', '/workout')
    expect(screen.getByRole('link', { name: 'Plan your week' })).toHaveAttribute('href', '/split')
    expect(screen.getByText('Done')).toBeInTheDocument()
    expect(getWorkoutSummaries).toHaveBeenCalledWith(
      expect.objectContaining({ sortBy: 'CreatedAt', direction: 'Descending' }),
      expect.anything(),
    )
  })

  it('does not greet someone who already trained as a new user', async () => {
    mockWorkouts(2)
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: 's1',
      startedAt: '2026-11-04T10:00:00Z',
      durationSeconds: 100,
      exercises: [],
    })
    renderHome()

    expect(await screen.findByRole('heading', { level: 1, name: 'Start a workout' })).toBeInTheDocument()
    expect(screen.queryByText(/Welcome/)).not.toBeInTheDocument()
    expect(screen.getAllByText('Done')).toHaveLength(2)
    await expectNoA11yViolations()
  })

  it('offers Add exercises for an empty workout instead of Start', async () => {
    vi.mocked(getWorkoutSummaries).mockResolvedValue({
      items: [{ id: 'w9', name: 'Empty day', exerciseCount: 0, mainMuscles: [] }],
      page: 1,
      pageSize: 5,
      totalCount: 1,
    })
    renderHome()

    await screen.findByRole('heading', { level: 1, name: 'Your first week' })
    expect(screen.queryByRole('link', { name: 'Start Empty day' })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Add exercises' })).toHaveAttribute('href', '/workouts')
  })

  it('still says Rest day on a rest day in a planned week', async () => {
    mockWorkouts(2)
    vi.mocked(getSplit).mockResolvedValue(splitWith({ [otherDay()]: push }))
    renderHome()

    expect(await screen.findByRole('heading', { level: 1, name: 'Rest day' })).toBeInTheDocument()
  })

  describe('after today’s workout', () => {
    const now = new Date('2026-12-30T12:00:00')

    function givenSession(startedAt: string) {
      mockWorkouts(2)
      vi.mocked(getSplit).mockResolvedValue(splitWith({ [todayNumber()]: push, [otherDay()]: push }))
      vi.mocked(getLastSession).mockResolvedValue({
        sessionId: 's1',
        startedAt,
        durationSeconds: 3120,
        exercises: [
          {
            exerciseId: 'e1',
            sets: [
              { setNumber: 1, reps: 10, weightKg: 60 },
              { setNumber: 2, reps: 8, weightKg: 60 },
            ],
          },
        ],
      })
    }

    beforeEach(() => {
      vi.useFakeTimers({ toFake: ['Date'] })
      vi.setSystemTime(now)
    })

    afterEach(() => {
      vi.useRealTimers()
    })

    it('shows Done today with the totals and Train again for a session that started today', async () => {
      givenSession(new Date('2026-12-30T08:00:00').toISOString())
      renderHome()

      expect(await screen.findByRole('heading', { level: 1, name: 'Done today' })).toBeInTheDocument()
      expect(screen.getByText('Length').nextSibling).toHaveTextContent('52 min')
      expect(screen.getByText('Sets').nextSibling).toHaveTextContent('2')
      expect(screen.getByText('Volume').nextSibling).toHaveTextContent('1,080 kg')
      expect(screen.getByText('Next up')).toBeInTheDocument()
      expect(screen.queryByText(/tomorrow/i)).not.toBeInTheDocument()
      expect(screen.getByRole('link', { name: 'Train again' })).toHaveAttribute('href', '/workout')
    })

    it('says next when the only planned day is today’s weekday', async () => {
      givenSession(new Date('2026-12-30T08:00:00').toISOString())
      vi.mocked(getSplit).mockResolvedValue(splitWith({ [todayNumber()]: push }))
      renderHome()

      expect(await screen.findByText('Next Wednesday · Push day')).toBeInTheDocument()
    })

    it.each([
      [4515, '1 h 15 min'],
      [14400, null],
    ])('shows the length of a session of %i seconds as %s', async (durationSeconds, text) => {
      givenSession(new Date('2026-12-30T06:00:00').toISOString())
      vi.mocked(getLastSession).mockResolvedValue({
        sessionId: 's1',
        startedAt: new Date('2026-12-30T06:00:00').toISOString(),
        durationSeconds,
        exercises: [],
      })
      renderHome()

      await screen.findByRole('heading', { level: 1, name: 'Done today' })
      if (text) {
        expect(screen.getByText('Length').nextSibling).toHaveTextContent(text)
      } else {
        expect(screen.queryByText('Length')).not.toBeInTheDocument()
      }
    })

    it('shows Start workout for a session of yesterday', async () => {
      givenSession(new Date('2026-12-29T08:00:00').toISOString())
      renderHome()

      expect(await screen.findByRole('link', { name: /Start workout/ })).toBeInTheDocument()
      expect(screen.queryByText('Done today')).not.toBeInTheDocument()
    })

    it('shows Start workout for a session that started yesterday at 23:50', async () => {
      givenSession(new Date('2026-12-29T23:50:00').toISOString())
      renderHome()

      expect(await screen.findByRole('link', { name: /Start workout/ })).toBeInTheDocument()
      expect(screen.queryByText('Done today')).not.toBeInTheDocument()
    })
  })

  it('offers a retry when the day cannot be loaded', async () => {
    vi.mocked(getSplit).mockRejectedValueOnce(new ApiError(500, 'Boom'))
    renderHome()

    expect(await screen.findByRole('heading', { level: 1, name: 'Could not load your day' })).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByRole('heading', { level: 1, name: 'Let’s set up your first week' })).toBeInTheDocument()
  })

  it('links to the main areas', async () => {
    renderHome()
    await screen.findByRole('heading', { level: 1 })

    const jump = within(screen.getByRole('region', { name: 'Jump to' }))
    expect(jump.getByRole('link', { name: 'Workouts' })).toHaveAttribute('href', '/workouts')
    expect(jump.getByRole('link', { name: 'Split' })).toHaveAttribute('href', '/split')
    expect(jump.getByRole('link', { name: 'Progress' })).toHaveAttribute('href', '/progress')
    expect(jump.getByRole('link', { name: 'Library' })).toHaveAttribute('href', '/exercises')
  })

  it('navigates when a link is clicked', async () => {
    renderHome()

    await userEvent.click(
      within(await screen.findByRole('region', { name: 'Jump to' })).getByRole('link', { name: 'Workouts' }),
    )

    expect(await screen.findByRole('heading', { name: 'Workouts page' })).toBeInTheDocument()
  })

  it('keeps the guide hidden until the How to use button is pressed', async () => {
    renderHome()
    await screen.findByRole('heading', { level: 1 })

    expect(screen.queryByText('Build a workout')).not.toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'How to use' }))

    const dialog = await screen.findByRole('dialog', { name: 'How to use GymRat' })
    expect(dialog).toBeInTheDocument()
    expect(screen.getAllByRole('heading', { level: 4 })).toHaveLength(4)

    await userEvent.click(screen.getByRole('button', { name: 'Close' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })
})

describe('HomePage', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  afterAll(() => {
    MotionGlobalConfig.skipAnimations = false
  })

  afterEach(() => {
    cleanup()
    localStorage.clear()
    setAccessToken(null)
    vi.resetAllMocks()
  })

  it('shows the landing page to guests', () => {
    render(
      <MemoryRouter>
        <AuthProvider>
          <HomePage />
        </AuthProvider>
      </MemoryRouter>,
    )

    expect(screen.getByRole('heading', { level: 1, name: /Log workouts/ })).toBeInTheDocument()
  })

  it('shows a spinner while the session is being restored', () => {
    vi.mocked(getUserProfile).mockReturnValue(new Promise(() => undefined))
    givenRestorableSession()
    render(
      <MemoryRouter>
        <AuthProvider>
          <HomePage />
        </AuthProvider>
      </MemoryRouter>,
    )

    expect(screen.getByRole('status')).toBeInTheDocument()
  })
})

describe('Settings entry point', () => {
  afterEach(() => {
    cleanup()
    localStorage.clear()
    setAccessToken(null)
    vi.resetAllMocks()
  })

  it('links the header Settings button to the settings page', async () => {
    vi.mocked(getUserProfile).mockResolvedValue(PROFILE)
    vi.mocked(getWorkoutSummaries).mockResolvedValue({ items: [], page: 1, pageSize: 1, totalCount: 0 })
    vi.mocked(getSplit).mockResolvedValue(splitWith({}))
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: null,
      startedAt: null,
      durationSeconds: null,
      exercises: [],
    })
    vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)
    renderHome()

    expect(await screen.findByRole('link', { name: 'Settings' })).toHaveAttribute('href', '/settings')
  })
})
