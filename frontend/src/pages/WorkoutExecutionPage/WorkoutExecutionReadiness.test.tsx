import { act, cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { WeightUnit } from '../../api/auth'
import {
  finishSession,
  getActiveSession,
  getLastSession,
  getTargets,
  saveExerciseSets,
  saveReadiness,
  startSession,
  type ActiveSession,
  type ExerciseTarget,
  getPendingRating,
} from '../../api/sessions'
import { acceptDeload } from '../../api/deloads'
import { noPendingRating } from '../../test/pendingRating'
import { getSplit } from '../../api/split'
import { getWorkout, getWorkoutSummaries, type Workout, type WorkoutSummary } from '../../api/workouts'
import { AuthContext, type AuthApi } from '../../auth/AuthContext'
import { ToastProvider } from '../../components/ui/Toast'
import { expectNoA11yViolations } from '../../test/a11y'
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
      targetSets: 2,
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

const auth: AuthApi = {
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

const noSession: ActiveSession = { sessionId: null, workoutId: null, startedAt: null, readiness: null, exercises: [] }

function openSession(patch: Partial<ActiveSession> = {}): ActiveSession {
  return {
    sessionId: 's1',
    workoutId: 'w1',
    startedAt: new Date().toISOString(),
    readiness: null,
    exercises: [],
    ...patch,
  }
}

function renderPage() {
  return render(
    <MemoryRouter initialEntries={['/workout']}>
      <AuthContext.Provider value={auth}>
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
  await screen.findByText('Exercise 1 of 1')
}

async function logFirstSet(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByLabelText('Set 1 weight'), '60')
  await user.type(screen.getByLabelText('Set 1 reps'), '8')
  await user.click(setButton(1))
}

function prompt() {
  return screen.queryByRole('group', { name: 'How ready do you feel?' })
}

function option(name: string) {
  return screen.getByRole('button', { name })
}

describe('WorkoutExecutionPage readiness', () => {
  beforeAll(() => {
    MotionGlobalConfig.skipAnimations = true
  })

  beforeEach(() => {
    vi.mocked(getPendingRating).mockResolvedValue(noPendingRating)
    const jsDay = new Date().getDay()
    const today = jsDay === 0 ? 7 : jsDay
    vi.mocked(getSplit).mockResolvedValue(
      [1, 2, 3, 4, 5, 6, 7].map((day) => ({ day, workout: day === today ? push : null })),
    )
    vi.mocked(getActiveSession).mockResolvedValue(noSession)
    vi.mocked(getTargets).mockResolvedValue([])
    vi.mocked(getWorkoutSummaries).mockResolvedValue({ items: [push], page: 1, pageSize: 100, totalCount: 1 })
    vi.mocked(getWorkout).mockResolvedValue(workout)
    vi.mocked(getLastSession).mockResolvedValue({
      sessionId: null,
      startedAt: null,
      durationSeconds: null,
      exercises: [],
    })
    vi.mocked(startSession).mockResolvedValue({ id: 's1' })
    vi.mocked(saveReadiness).mockResolvedValue(undefined)
    vi.mocked(saveExerciseSets).mockResolvedValue(undefined)
    vi.mocked(finishSession).mockResolvedValue(undefined)
  })

  afterEach(async () => {
    cleanup()
    vi.useRealTimers()
    localStorage.clear()
    await new Promise((resolve) => setTimeout(resolve, 10))
    vi.resetAllMocks()
  })

  it('asks for readiness with five choices when a session starts', async () => {
    const user = userEvent.setup()
    renderPage()

    await startToday(user)

    expect(
      within(prompt()!)
        .getAllByRole('button')
        .map((button) => button.getAttribute('aria-label') ?? button.textContent),
    ).toEqual(['Skip', '1 of 5, Drained', '2 of 5, Tired', '3 of 5, Okay', '4 of 5, Good', '5 of 5, Great'])
    await expectNoA11yViolations()
  })

  it('saves the answer with one tap and shows it on one line', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await user.click(option('4 of 5, Good'))

    expect(prompt()).not.toBeInTheDocument()
    expect(screen.getByText('4 · Good')).toBeInTheDocument()
    await waitFor(() => expect(saveReadiness).toHaveBeenCalledWith('s1', 4))
    expect(screen.getByRole('button', { name: 'Change readiness' })).toHaveFocus()
  })

  const target: ExerciseTarget = {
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

  const heldTarget: ExerciseTarget = {
    ...target,
    weightKg: 60,
    reps: 12,
    reason: 'Hold',
    modifiers: ['ReadinessHeldWeight'],
  }

  it('refreshes the targets once readiness is saved', async () => {
    vi.mocked(getTargets).mockResolvedValueOnce([target]).mockResolvedValue([heldTarget])
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    expect(screen.getByText('62.5 kg × 8')).toBeInTheDocument()

    await user.click(option('2 of 5, Tired'))

    expect(await screen.findByText('The weight does not go up today.')).toBeInTheDocument()
    expect(screen.getByText('60 kg × 12')).toBeInTheDocument()
    expect(vi.mocked(saveReadiness).mock.invocationCallOrder[0]).toBeLessThan(
      vi.mocked(getTargets).mock.invocationCallOrder[1],
    )
  })

  it('keeps the shown targets when they cannot be refreshed', async () => {
    vi.mocked(getTargets).mockResolvedValueOnce([target]).mockRejectedValue(new Error('offline'))
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await user.click(option('2 of 5, Tired'))

    expect(await screen.findByText('Readiness saved, but your targets could not be refreshed.')).toBeInTheDocument()
    expect(screen.getByText('62.5 kg × 8')).toBeInTheDocument()
  })

  it('ignores an older refresh that answers after a newer one', async () => {
    let answerFirst: (targets: ExerciseTarget[]) => void = () => undefined
    vi.mocked(getTargets)
      .mockResolvedValueOnce([target])
      .mockReturnValueOnce(
        new Promise((resolve) => {
          answerFirst = resolve
        }),
      )
      .mockResolvedValue([target])
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.click(option('2 of 5, Tired'))
    await waitFor(() => expect(getTargets).toHaveBeenCalledTimes(2))
    await user.click(screen.getByRole('button', { name: 'Change readiness' }))
    await user.click(option('5 of 5, Great'))
    await waitFor(() => expect(getTargets).toHaveBeenCalledTimes(3))

    await act(async () => answerFirst([heldTarget]))

    expect(screen.getByText('62.5 kg × 8')).toBeInTheDocument()
    expect(screen.queryByText('The weight does not go up today.')).not.toBeInTheDocument()
  })

  it('keeps a readiness answer given while a deload action reloads the targets', async () => {
    const offered: ExerciseTarget = {
      ...target,
      deloadOffer: { trigger: 'RepeatedDeclines', sets: 1, weightKg: 55, reps: 6, rirMin: 2, rirMax: 3 },
    }
    let answerDeload: (targets: ExerciseTarget[]) => void = () => undefined
    vi.mocked(acceptDeload).mockResolvedValue({ id: 'd1' })
    vi.mocked(getTargets)
      .mockResolvedValueOnce([offered])
      .mockReturnValueOnce(
        new Promise((resolve) => {
          answerDeload = resolve
        }),
      )
      .mockResolvedValue([heldTarget])
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.click(screen.getByRole('button', { name: 'Start deload' }))
    await waitFor(() => expect(getTargets).toHaveBeenCalledTimes(2))

    await user.click(option('2 of 5, Tired'))
    await waitFor(() => expect(saveReadiness).toHaveBeenCalled())
    await act(async () => answerDeload([target]))

    expect(await screen.findByText('The weight does not go up today.')).toBeInTheDocument()
    expect(screen.getByText('60 kg × 12')).toBeInTheDocument()
  })

  it('changes a saved answer', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.click(option('4 of 5, Good'))

    await user.click(screen.getByRole('button', { name: 'Change readiness' }))
    expect(option('4 of 5, Good')).toHaveAttribute('aria-pressed', 'true')
    expect(option('4 of 5, Good')).toHaveFocus()
    await user.click(option('2 of 5, Tired'))

    expect(screen.getByText('2 · Tired')).toBeInTheDocument()
    await waitFor(() => expect(saveReadiness).toHaveBeenLastCalledWith('s1', 2))
  })

  it('keeps the saved answer without saving again', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.click(option('4 of 5, Good'))
    await user.click(screen.getByRole('button', { name: 'Change readiness' }))

    await user.click(screen.getByRole('button', { name: 'Keep' }))

    expect(screen.getByText('4 · Good')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Change readiness' })).toHaveFocus()
    expect(saveReadiness).toHaveBeenCalledTimes(1)
  })

  it('can be skipped, and stays skipped when the workout is resumed', async () => {
    const user = userEvent.setup()
    const first = renderPage()
    await startToday(user)

    await user.click(screen.getByRole('button', { name: 'Skip' }))
    expect(prompt()).not.toBeInTheDocument()

    first.unmount()
    vi.mocked(getActiveSession).mockResolvedValue(openSession())
    renderPage()
    await screen.findByText('Exercise 1 of 1')

    expect(prompt()).not.toBeInTheDocument()
    expect(saveReadiness).not.toHaveBeenCalled()
  })

  it('asks again for another session after one was skipped', async () => {
    localStorage.setItem('gymrat_readiness_dismissed', 'older-session')
    vi.mocked(getActiveSession).mockResolvedValue(openSession())
    renderPage()
    await screen.findByText('Exercise 1 of 1')

    expect(prompt()).toBeInTheDocument()
  })

  it('shows the stored answer when the workout is resumed', async () => {
    vi.mocked(getActiveSession).mockResolvedValue(openSession({ readiness: 5 }))
    renderPage()
    await screen.findByText('Exercise 1 of 1')

    expect(prompt()).not.toBeInTheDocument()
    expect(screen.getByText('5 · Great')).toBeInTheDocument()
  })

  it('does not ask when the resumed workout already has a logged set', async () => {
    vi.mocked(getActiveSession).mockResolvedValue(
      openSession({ exercises: [{ exerciseId: 'e1', sets: [{ setNumber: 1, reps: 8, weightKg: 60 }] }] }),
    )
    renderPage()
    await screen.findByText('Exercise 1 of 1')

    expect(prompt()).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Change readiness' })).not.toBeInTheDocument()
  })

  it('goes away once the first set is logged, without ever blocking it', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await logFirstSet(user)

    expect(prompt()).not.toBeInTheDocument()
    await waitFor(() => expect(saveExerciseSets).toHaveBeenCalled())
    expect(saveReadiness).not.toHaveBeenCalled()
  })

  it('asks again when the answer could not be saved', async () => {
    vi.mocked(saveReadiness).mockRejectedValue(new Error('offline'))
    const user = userEvent.setup()
    renderPage()
    await startToday(user)

    await user.click(option('3 of 5, Okay'))

    expect(await screen.findByText('Could not save your readiness.')).toBeInTheDocument()
    expect(prompt()).toBeInTheDocument()
    expect(option('1 of 5, Drained')).toHaveFocus()
    expect(screen.queryByText('3 · Okay')).not.toBeInTheDocument()
  })

  it('leaves focus alone when a save fails after the user moved on', async () => {
    let fail: (reason: Error) => void = () => undefined
    vi.mocked(saveReadiness).mockReturnValue(
      new Promise((_, reject) => {
        fail = reject
      }),
    )
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.click(option('3 of 5, Okay'))
    await user.click(screen.getByLabelText('Set 1 weight'))

    await act(async () => fail(new Error('offline')))

    expect(prompt()).toBeInTheDocument()
    expect(screen.getByLabelText('Set 1 weight')).toHaveFocus()
  })

  it('keeps the newer answer when an older save fails after it was replaced', async () => {
    let fail: (reason: Error) => void = () => undefined
    vi.mocked(saveReadiness)
      .mockReturnValueOnce(
        new Promise((_, reject) => {
          fail = reject
        }),
      )
      .mockResolvedValue(undefined)
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.click(option('2 of 5, Tired'))
    await user.click(screen.getByRole('button', { name: 'Change readiness' }))
    await user.click(option('5 of 5, Great'))

    await act(async () => fail(new Error('offline')))

    await waitFor(() => expect(saveReadiness).toHaveBeenLastCalledWith('s1', 5))
    expect(screen.getByText('5 · Great')).toBeInTheDocument()
    expect(screen.queryByText('Could not save your readiness.')).not.toBeInTheDocument()
  })

  it('does not hold back set saves while the readiness save hangs', async () => {
    let release: () => void = () => undefined
    vi.mocked(saveReadiness).mockReturnValue(
      new Promise((resolve) => {
        release = resolve
      }),
    )
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.click(option('4 of 5, Good'))

    await logFirstSet(user)

    await waitFor(() => expect(saveExerciseSets).toHaveBeenCalled())
    await act(async () => release())
  })

  it('sends the readiness answer before finishing', async () => {
    let succeed: () => void = () => undefined
    vi.mocked(saveReadiness).mockReturnValue(
      new Promise((resolve) => {
        succeed = resolve
      }),
    )
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.click(option('4 of 5, Good'))
    await user.click(screen.getByRole('button', { name: 'Finish' }))
    await user.click(await screen.findByRole('button', { name: 'Finish anyway' }))
    await new Promise((resolve) => setTimeout(resolve, 50))
    expect(finishSession).not.toHaveBeenCalled()

    await act(async () => succeed())

    await waitFor(() => expect(finishSession).toHaveBeenCalledWith('s1'))
  })

  it('finishes after a short wait when the readiness save never answers', async () => {
    let release: () => void = () => undefined
    vi.mocked(saveReadiness).mockReturnValue(
      new Promise((resolve) => {
        release = resolve
      }),
    )
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.click(option('4 of 5, Good'))
    vi.useFakeTimers({ shouldAdvanceTime: true })

    await user.click(screen.getByRole('button', { name: 'Finish' }))
    await user.click(await screen.findByRole('button', { name: 'Finish anyway' }))
    await act(async () => vi.advanceTimersByTimeAsync(4_000))

    await waitFor(() => expect(finishSession).toHaveBeenCalledWith('s1'))
    await act(async () => release())
  })

  it('does not come back when the only logged set is undone', async () => {
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await logFirstSet(user)

    await user.click(screen.getByRole('button', { name: 'Undo set 1' }))

    expect(prompt()).not.toBeInTheDocument()
  })

  it('goes back to the last saved answer when a change could not be saved', async () => {
    vi.mocked(saveReadiness).mockResolvedValueOnce(undefined).mockRejectedValueOnce(new Error('offline'))
    const user = userEvent.setup()
    renderPage()
    await startToday(user)
    await user.click(option('4 of 5, Good'))
    await user.click(screen.getByRole('button', { name: 'Change readiness' }))

    await user.click(option('1 of 5, Drained'))

    expect(await screen.findByText('Could not save your readiness.')).toBeInTheDocument()
    expect(screen.getByText('4 · Good')).toBeInTheDocument()
  })
})
